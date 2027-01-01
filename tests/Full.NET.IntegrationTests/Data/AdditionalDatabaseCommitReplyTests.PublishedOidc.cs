using System.Net;
using System.Net.Sockets;
using DotNet.Testcontainers.Builders;
using DotNet.Testcontainers.Configurations;
using DotNet.Testcontainers.Containers;
using Npgsql;

namespace Full.NET.IntegrationTests.Data;

public sealed partial class AdditionalDatabaseCommitReplyTests
{
    private sealed partial class PostgreSqlHosts
    {
        private IContainer? _publishedOidc;
        private IContainer? _publishedRedis;
        private int _publishedHttpsPort;
        private (Guid Redeemed, Guid Valid) _publishedRefresh;

        private Uri PublishedOidcAddress => new($"https://localhost:{_publishedOidc!.GetMappedPublicPort(_publishedHttpsPort)}/");

        private async Task StartPublishedOidcAsync(string origin, CancellationToken token)
        {
            var publish = Environment.GetEnvironmentVariable("FULLNET_TEST_POSTGRES_HA_API_PUBLISH");
            Assert.IsFalse(string.IsNullOrWhiteSpace(publish), "请提供 JIT 发布目录 FULLNET_TEST_POSTGRES_HA_API_PUBLISH。");
            Assert.IsTrue(File.Exists(Path.Combine(publish, "Full.NET.Host.Api.runtimeconfig.json")));
            var root = _oidcRoot!.FullName;
            _publishedHttpsPort = new Uri(origin).Port;
            using var listener = new TcpListener(IPAddress.Loopback, 0);
            listener.Start();
            var proxyPort = ((IPEndPoint)listener.LocalEndpoint).Port;
            listener.Stop();
            var runtime = Environment.GetEnvironmentVariable("FULLNET_TEST_POSTGRES_HA_API_IMAGE")
                ?? "mcr.microsoft.com/dotnet/aspnet:11.0.0";
            _publishedRedis = new ContainerBuilder("redis:8.6").WithNetwork(network)
                .WithNetworkAliases("oidc-redis")
                .WithWaitStrategy(Wait.ForUnixContainer().UntilInternalTcpPortIsAvailable(6379))
                .Build();
            await _publishedRedis.StartAsync(token);

            // 容器内部通过同一 HTTPS origin 访问发现和令牌端点。Vite 从宿主机映射端口代理浏览器请求。
            // 仅容器进程信任本次根证书，数据库和 Redis 均通过独立测试网络访问。
            var settings = _publishedOidcSettings!;
            settings["Database:Provider"] = "PostgreSql";
            var database = new NpgsqlConnectionStringBuilder(networkConnection)
                { ApplicationName = "ha-published-oidc" };
            if (PublishedRotation && LoseTicketReply)
            {
                await StartPublishedReplyProxyAsync(token);
                database.Host = "oidc-pg1-proxy:5432,pg2:5432,pg3:5432";
            }
            settings["Database:ConnectionString"] = database.ConnectionString;
            settings["Tenancy:HostDomains:0"] = "localhost";
            settings["Identity:AllowDevelopmentEphemeralSigningKey"] = "true";
            settings["Identity:Oidc:SigningPrepublicationSeconds"] = "0";
            settings["Cache:RedisConnectionString"] = "oidc-redis:6379";
            settings["ConnectionStrings:redis"] = "oidc-redis:6379";
            settings["Realtime:RedisBackplaneConnectionString"] = "oidc-redis:6379";
            settings["Realtime:AllowSharedRedisInDevelopment"] = "true";
            settings["TrustedProxy:Enabled"] = "false";
            settings["DataProtection:KeyRingPath"] = "/oidc/keys";
            settings["Files:Local:RootPath"] = "/tmp/fullnet-files";
            settings["Kestrel:Certificates:Default:Path"] = "/oidc/tls.pem";
            settings["Kestrel:Certificates:Default:KeyPath"] = "/oidc/tls.key";
            settings["Logging:LogLevel:OpenIddict"] = "Warning";
            var builder = new ContainerBuilder(runtime).WithNetwork(network)
                .WithEntrypoint("dotnet").WithCommand("Full.NET.Host.Api.dll").WithWorkingDirectory("/app")
                .WithBindMount(Path.GetFullPath(publish), "/app", AccessMode.ReadOnly)
                .WithBindMount(root, "/oidc", AccessMode.ReadWrite)
                .WithEnvironment("ASPNETCORE_URLS", $"https://0.0.0.0:{_publishedHttpsPort}")
                .WithEnvironment("DOTNET_ENVIRONMENT", "Testing")
                .WithEnvironment("ASPNETCORE_ENVIRONMENT", "Testing")
                .WithEnvironment("SSL_CERT_FILE", "/oidc/tls.pem")
                .WithPortBinding(proxyPort, _publishedHttpsPort)
                .WithCreateParameterModifier(p => p.HostConfig!.PortBindings[$"{_publishedHttpsPort}/tcp"][0].HostIP = "127.0.0.1")
                .WithWaitStrategy(Wait.ForUnixContainer().UntilInternalTcpPortIsAvailable(_publishedHttpsPort));
            foreach (var (key, value) in settings)
                if (value is not null) builder = builder.WithEnvironment(key.Replace(":", "__", StringComparison.Ordinal), value);
            _publishedOidc = builder.Build();
            await _publishedOidc.StartAsync(token);
            await WaitForPublishedOidcAsync(token);
        }

        private async Task RestartPublishedOidcAsync(CancellationToken token)
        {
            var address = PublishedOidcAddress;
            await _publishedOidc!.StopAsync(token);
            _ = await _publishedOidc.GetExitCodeAsync(token);
            await _publishedOidc.StartAsync(token);
            Assert.AreEqual(address, PublishedOidcAddress, "进程重启后浏览器代理必须仍能使用原端口。");
            await WaitForPublishedOidcAsync(token);
            Console.WriteLine("已发布 OIDC API 在新主库接管后完成停止和重新启动。");
        }

        private async Task WaitForPublishedOidcAsync(CancellationToken token)
        {
            using var client = new HttpClient(new HttpClientHandler
            {
                ServerCertificateCustomValidationCallback = (_, remote, _, _) => remote?.Thumbprint == _oidcThumbprint
            }) { BaseAddress = PublishedOidcAddress, Timeout = TimeSpan.FromSeconds(10) };
            HttpStatusCode? status = null;
            try
            {
                await AwaitPostgreSqlAsync("已发布 OIDC API 就绪", async ct =>
                {
                    try
                    {
                        using var response = await client.GetAsync("/health/ready", ct);
                        status = response.StatusCode;
                        return status == HttpStatusCode.OK;
                    }
                    catch (HttpRequestException) { return false; }
                    // 单次 HTTP 超时仍在就绪检查的总预算内，尤其是进程重启后的首次数据库连接。
                    catch (OperationCanceledException) when (!ct.IsCancellationRequested) { return false; }
                }, token);
            }
            catch (TimeoutException error)
            {
                throw new TimeoutException($"已发布 OIDC API 的最后就绪状态为 {status?.ToString() ?? "未收到应答"}。", error);
            }
        }

        private async ValueTask DisposePublishedOidcAsync()
        {
            try { if (_publishedOidc is not null) await _publishedOidc.DisposeAsync(); }
            finally
            {
                try { if (_publishedRedis is not null) await _publishedRedis.DisposeAsync(); }
                finally
                {
                    try { if (_publishedReplyProxy is not null) await _publishedReplyProxy.DisposeAsync(); }
                    finally { if (_publishedRotationLock is not null) await _publishedRotationLock.DisposeAsync(); }
                }
            }
        }
    }
}
