using System.Data.Common;
using System.Net;
using System.Net.Http.Json;
using System.Net.Sockets;
using System.Security.Cryptography;
using System.Security.Cryptography.X509Certificates;
using System.Text.Json;
using System.Threading.Channels;
using Dapper;
using Full.NET.Data.Abstractions;
using Full.NET.Data.MySql;
using Full.NET.IntegrationTests.Identity;
using Full.NET.Realtime;
using Microsoft.AspNetCore.Http.Connections;
using Microsoft.AspNetCore.SignalR.Client;
using Microsoft.Data.SqlClient;
using MySqlConnector;

namespace Full.NET.IntegrationTests.NativeAot;

/// <summary>Linux 真正原生 API、真实 TLS 与 RP 网络，不使用 TestServer 或令牌替身。</summary>
[TestClass]
public sealed class NativeApiBrowserSessionTests
{
    [TestMethod]
    [DataRow(DatabaseProvider.SqlServer)]
    [DataRow(DatabaseProvider.MySql)]
    public async Task Native_browser_callback_cookie_context_refresh_and_logout_preserve_authority(DatabaseProvider provider)
    {
        var artifact = NativeApiArtifactLocator.RequireArtifact();
        var connectionString = await IdentityBrowserTestSupport.DatabaseAsync(provider);
        var root = Directory.CreateTempSubdirectory("fullnet-native-browser-").FullName;
        using var rsa = RSA.Create(2048);
        var request = new CertificateRequest("CN=localhost", rsa, HashAlgorithmName.SHA256, RSASignaturePadding.Pkcs1);
        var names = new SubjectAlternativeNameBuilder(); names.AddDnsName("localhost"); names.AddIpAddress(IPAddress.Loopback);
        request.CertificateExtensions.Add(names.Build());
        request.CertificateExtensions.Add(new X509BasicConstraintsExtension(true, false, 0, true));
        request.CertificateExtensions.Add(new X509KeyUsageExtension(X509KeyUsageFlags.DigitalSignature | X509KeyUsageFlags.KeyCertSign, true));
        using var certificate = request.CreateSelfSigned(DateTimeOffset.UtcNow.AddDays(-1), DateTimeOffset.UtcNow.AddDays(1));
        var pfx = Path.Combine(root, "tls.pfx"); var pem = Path.Combine(root, "tls.pem");
        const string password = "Native-Browser-Test-Only!";
        await File.WriteAllBytesAsync(pfx, certificate.Export(X509ContentType.Pfx, password));
        await File.WriteAllTextAsync(pem, certificate.ExportCertificatePem());
        using var listener = new TcpListener(IPAddress.Loopback, 0); listener.Start();
        using var publisherListener = new TcpListener(IPAddress.Loopback, 0); publisherListener.Start();
        var port = ((IPEndPoint)listener.LocalEndpoint).Port;
        var publisherPort = ((IPEndPoint)publisherListener.LocalEndpoint).Port;
        listener.Stop(); publisherListener.Stop();
        var origin = $"https://localhost:{port}";
        var settings = IdentityBrowserTestSupport.Settings();
        settings["Identity:Oidc:Issuer"] = origin + "/identity";
        settings["Identity:Browser:PublicOrigin"] = origin;
        settings["Identity:AccessTokenMinutes"] = "1";
        settings["Identity:AllowedOrigins:0"] = origin;
        settings["Realtime:Enabled"] = "true";
        settings["Realtime:RedisBackplaneConnectionString"] = await SharedDatabaseFixture.GetRedisConnectionStringAsync();
        settings["DataProtection:KeyRingPath"] = Path.Combine(root, "keys");
        settings["Kestrel:Certificates:Default:Path"] = pfx;
        settings["Kestrel:Certificates:Default:Password"] = password;
        // Linux 原生进程只信任此测试根，不修改宿主机证书存储。
        settings["SSL_CERT_FILE"] = pem;
        try
        {
            await NativeApiMigratorRunner.MigrateAsync(provider, connectionString, default, settings);
            await using var host = await NativeApiProcessHost.StartAsync(artifact, provider, connectionString, settings,
                NativeAotTestTimeouts.ProcessStartup, listenAddress: new Uri(origin + "/"), certificateThumbprint: certificate.Thumbprint);
            // 第二个进程共享真实数据库、签名配置、密钥环和 Redis，仅改变监听端口。
            await using var publisher = await NativeApiProcessHost.StartAsync(artifact, provider, connectionString, settings,
                NativeAotTestTimeouts.ProcessStartup, listenAddress: new Uri($"https://localhost:{publisherPort}/"),
                certificateThumbprint: certificate.Thumbprint);
            Assert.AreNotEqual(host.ProcessId, publisher.ProcessId);
            using var browser = host.CreateClient("localhost:" + port, certificate.Thumbprint);
            var callback = await IdentityBrowserTestSupport.BeginBrowserLoginAsync(browser, NativeApiE2EAssertions.AdminPassword);
            var hubCookies = new CookieContainer();
            using (var completed = await browser.GetAsync(callback))
            {
                await ExpectAsync(completed, HttpStatusCode.Redirect, host);
                foreach (var cookie in completed.Headers.GetValues("Set-Cookie"))
                    hubCookies.SetCookies(host.BaseAddress, cookie);
            }
            using (var replay = await browser.GetAsync(callback)) await ExpectAsync(replay, HttpStatusCode.BadRequest, host);
            using var state = await browser.GetAsync("/api/v1/identity/browser/session"); await ExpectAsync(state, HttpStatusCode.OK, host);
            using var json = JsonDocument.Parse(await state.Content.ReadAsStringAsync()); Assert.AreEqual(2, json.RootElement.EnumerateObject().Count());
            var csrf = json.RootElement.GetProperty("csrfToken").GetString()!;
            using (var me = await browser.GetAsync("/api/v1/me")) await ExpectAsync(me, HttpStatusCode.OK, host);
            using (var change = new HttpRequestMessage(HttpMethod.Put, "/api/v1/tenancy/context"))
            {
                change.Headers.Add("Origin", origin); change.Headers.Add("X-CSRF-Token", csrf); change.Content = JsonContent.Create(new { tenantId = (Guid?)null });
                using var changed = await browser.SendAsync(change); await ExpectAsync(changed, HttpStatusCode.NoContent, host);
                Assert.AreEqual("", await changed.Content.ReadAsStringAsync());
            }
            await using DbConnection database = provider == DatabaseProvider.SqlServer ? new SqlConnection(connectionString)
                : new MySqlConnection(MySqlConnectionStringPolicy.Create(connectionString, MySqlGuidStorageMode.Binary16, allowUserVariables: false));
            var version = await database.QuerySingleAsync<long>("SELECT Version FROM fn_identity_browser_session");
            // 经同一 BFF Cookie 完成实际 Hub 续期，继续使用原连接和原分组。
            await using var hub = new HubConnectionBuilder().WithUrl(new Uri(host.BaseAddress, "/hubs/notifications"), options =>
            {
                options.Transports = HttpTransportType.LongPolling;
                options.Cookies = hubCookies;
                options.Headers["Origin"] = origin;
                options.Headers["X-CSRF-Token"] = csrf;
                options.HttpMessageHandlerFactory = handler =>
                {
                    ((HttpClientHandler)handler).ServerCertificateCustomValidationCallback = (_, remote, _, _) =>
                        remote?.Thumbprint == certificate.Thumbprint;
                    return handler;
                };
            }).WithAuthenticationRefresh(options => options.EnableAutoRefresh = false).Build();
            using var hubDeadline = new CancellationTokenSource(TimeSpan.FromSeconds(100));
            using var publisherClient = publisher.CreateClient("localhost:" + port, certificate.Thumbprint, hubCookies);
            var received = Channel.CreateUnbounded<Guid>();
            using var subscription = hub.On<RealtimeMessage>("ReceiveMessageAsync", message =>
            {
                if (message.Code == RealtimeMessageCodes.ProbeSelf && message.Data is not null
                    && message.Data.TryGetValue("probeId", out var value)
                    && Guid.TryParse(value?.ToString(), out var probeId)) received.Writer.TryWrite(probeId);
            });
            await hub.StartAsync(hubDeadline.Token);
            var originalConnection = hub.ConnectionId;
            var firstProbe = await PublishAndReceiveAsync();
            await Task.Delay(TimeSpan.FromSeconds(35), hubDeadline.Token);
            await hub.RefreshAuthenticationAsync(hubDeadline.Token);
            Assert.AreEqual(originalConnection, hub.ConnectionId);
            Assert.IsTrue(await database.QuerySingleAsync<long>("SELECT Version FROM fn_identity_browser_session") > version);
            Assert.AreNotEqual(firstProbe, await PublishAndReceiveAsync());
            await hub.StopAsync(hubDeadline.Token);

            async Task<Guid> PublishAndReceiveAsync()
            {
                using var phase = CancellationTokenSource.CreateLinkedTokenSource(hubDeadline.Token);
                phase.CancelAfter(TimeSpan.FromSeconds(15));
                using var publish = new HttpRequestMessage(HttpMethod.Post, "/api/v1/realtime/probes/self");
                publish.Headers.Add("Origin", origin); publish.Headers.Add("X-CSRF-Token", csrf);
                using var delivered = await publisherClient.SendAsync(publish, phase.Token);
                await ExpectAsync(delivered, HttpStatusCode.OK, publisher);
                return await received.Reader.ReadAsync(phase.Token);
            }

            using (var logout = new HttpRequestMessage(HttpMethod.Post, "/api/v1/identity/browser/logout"))
            {
                logout.Headers.Add("Origin", origin); logout.Headers.Add("X-CSRF-Token", csrf);
                using var loggedOut = await browser.SendAsync(logout); await ExpectAsync(loggedOut, HttpStatusCode.NoContent, host);
            }
            using (var denied = await browser.GetAsync("/api/v1/me")) await ExpectAsync(denied, HttpStatusCode.Unauthorized, host);
            Assert.AreEqual(0, await database.QuerySingleAsync<int>("SELECT COUNT(*) FROM fn_identity_browser_session"));
            using var left = host.CreateClient("localhost:" + port, certificate.Thumbprint);
            using var right = host.CreateClient("localhost:" + port, certificate.Thumbprint);
            var current = await IdentityOidcRelyingPartyFixture.RunAuthorizationCodeFlowAsync(left,
                IdentityOidcRelyingPartyFixture.PublicClientId, IdentityOidcRelyingPartyFixture.PublicRedirectUri, null,
                "admin", NativeApiE2EAssertions.AdminPassword, requestOfflineAccess: true);
            var other = await IdentityOidcRelyingPartyFixture.RunAuthorizationCodeFlowAsync(right,
                IdentityOidcRelyingPartyFixture.PublicClientId, IdentityOidcRelyingPartyFixture.PublicRedirectUri, null,
                "admin", NativeApiE2EAssertions.AdminPassword, requestOfflineAccess: true);
            using (var noBearer = IdentityOidcSessionTestSupport.CreateSessionWriteRequest(HttpMethod.Post,
                "/api/v1/identity/oidc/logout/application", new { clientId = IdentityOidcRelyingPartyFixture.PublicClientId }, origin))
            using (var denied = await left.SendAsync(noBearer)) await ExpectAsync(denied, HttpStatusCode.Unauthorized, host);
            using (var applicationLogout = IdentityOidcSessionTestSupport.CreateSessionWriteRequest(HttpMethod.Post,
                "/api/v1/identity/oidc/logout/application", new { clientId = IdentityOidcRelyingPartyFixture.PublicClientId }, origin))
            {
                applicationLogout.Headers.Authorization = new System.Net.Http.Headers.AuthenticationHeaderValue("Bearer", current.AccessToken);
                using var response = await left.SendAsync(applicationLogout); await ExpectAsync(response, HttpStatusCode.NoContent, host);
            }
            foreach (var (token, expected) in new[] { (current.AccessToken, HttpStatusCode.Unauthorized), (other.AccessToken, HttpStatusCode.OK) })
            {
                using var me = new HttpRequestMessage(HttpMethod.Get, "/api/v1/me");
                me.Headers.Authorization = new System.Net.Http.Headers.AuthenticationHeaderValue("Bearer", token);
                using var response = await right.SendAsync(me); await ExpectAsync(response, expected, host);
            }
            foreach (var (refresh, expected) in new[] { (current.RefreshToken, HttpStatusCode.BadRequest), (other.RefreshToken, HttpStatusCode.OK) })
            {
                using var response = await right.PostAsync("/connect/token", new FormUrlEncodedContent(new Dictionary<string, string>
                { ["grant_type"] = "refresh_token", ["client_id"] = IdentityOidcRelyingPartyFixture.PublicClientId, ["refresh_token"] = refresh! }));
                await ExpectAsync(response, expected, host);
            }
            await host.StopGracefullyAsync(); host.AssertNoFatalMarkersInLogs();
            await publisher.StopGracefullyAsync(); publisher.AssertNoFatalMarkersInLogs();
        }
        finally
        {
            Assert.IsTrue(Path.GetFullPath(root).StartsWith(Path.GetFullPath(Path.GetTempPath()), StringComparison.Ordinal));
            Directory.Delete(root, recursive: true);
        }
    }

    private static async Task ExpectAsync(HttpResponseMessage response, HttpStatusCode expected, NativeApiProcessHost host)
    {
        if (response.StatusCode == expected) return;
        var body = await response.Content.ReadAsStringAsync();
        var log = await File.ReadAllTextAsync(host.LogFilePath);
        Assert.Fail($"Native browser {response.RequestMessage?.RequestUri?.AbsolutePath}: expected {expected}, actual {response.StatusCode}. {body}\n{log[^Math.Min(4000, log.Length)..]}");
    }
}
