using System.Diagnostics;
using System.Net;
using Full.NET.Data.Abstractions;
using Full.NET.IntegrationTests.Api;
using Full.NET.IntegrationTests.Identity;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Hosting.Server;
using Microsoft.AspNetCore.Hosting.Server.Features;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Http;
using Npgsql;

namespace Full.NET.IntegrationTests.Data;

public sealed partial class AdditionalDatabaseCommitReplyTests
{
    private sealed partial class PostgreSqlHosts
    {
        private DirectoryInfo? _oidcRoot;
        private (Guid Id, long Version) _initialTicket;
        private Dictionary<string, string?>? _publishedOidcSettings;
        private string? _oidcThumbprint;

        // 隔离 OIDC 配置和密钥。仅本轮 Kestrel 回环客户端信任临时证书，使用真实发现、授权码和令牌端点。
        private async Task<FullNetApiFactory> CreateOidcHostAsync(string origin, Dictionary<string, string?> shared)
        {
            _oidcRoot = Directory.CreateTempSubdirectory("fullnet-ha-oidc-");
            var root = _oidcRoot.FullName;
            var thumbprint = await IdentityBrowserUiTests.WriteLoopbackCertificateAsync(root);
            _oidcThumbprint = thumbprint;
            var settings = IdentityBrowserTestSupport.Settings();
            foreach (var pair in shared) settings[pair.Key] = pair.Value;
            settings["Identity:Oidc:Issuer"] = origin + "/identity";
            settings["Identity:Browser:PublicOrigin"] = origin;
            settings["Identity:AllowedOrigins:0"] = origin;
            settings["DataProtection:KeyRingPath"] = Path.Combine(root, "keys");
            if (UsePublishedOidc)
            {
                _publishedOidcSettings = settings;
                // 用 API 夹具迁移并播种发布进程所需的 OIDC 客户端。两者共用签发配置。
                return new FullNetApiFactory(DatabaseProvider.PostgreSql, connection, settings);
            }
            settings["TrustedProxy:Enabled"] = "true";
            settings["TrustedProxy:KnownProxies:0"] = "127.0.0.1";
            var diagnostics = new IdentityBrowserUiTests.ProtocolDiagnostics(Path.Combine(root, "protocol.log"), thumbprint);
            if (VueMode == "oidc-rotation" || LoseTicketReply) _rotation = new RotationGate(diagnostics, original);
            var host = new FullNetApiFactory(DatabaseProvider.PostgreSql, connection + ";Application Name=ha-oidc",
                settings, configureTestServices: services =>
                {
                    services.AddSingleton<IHttpMessageHandlerBuilderFilter>(diagnostics);
                    _rotation?.Register(services);
                });
            host.UseKestrel(options => options.Listen(IPAddress.Loopback, 0));
            return host;
        }

        private Uri ConfigureOidcBrowser(ProcessStartInfo start)
        {
            var pem = Path.Combine(_oidcRoot!.FullName, "tls.pem");
            start.Environment["VITE_HTTPS_CERT"] = pem;
            start.Environment["VITE_HTTPS_KEY"] = Path.Combine(_oidcRoot.FullName, "tls.key");
            start.Environment["NODE_EXTRA_CA_CERTS"] = pem;
            if (UsePublishedOidc) return PublishedOidcAddress;
            var addresses = _api!.Services.GetRequiredService<IServer>().Features.Get<IServerAddressesFeature>();
            return new Uri(addresses!.Addresses.Single());
        }

        // 专用空库只应存在一张未过期票据。核对主键、版本和租约，不读取票据载荷或 Cookie。
        private static async Task<(Guid Id, long Version)> ReadBrowserTicketAsync(string node, CancellationToken token)
        {
            await using var db = new NpgsqlConnection(node);
            await db.OpenAsync(token);
            await using var command = new NpgsqlCommand("""
                SELECT id, version, expiresatutc > CURRENT_TIMESTAMP, refreshleaseid IS NULL AND refreshleaseuntilutc IS NULL
                FROM fn_identity_browser_session
                """, db);
            await using var reader = await command.ExecuteReaderAsync(token);
            Assert.IsTrue(await reader.ReadAsync(token));
            var ticket = (reader.GetGuid(0), reader.GetInt64(1));
            Assert.IsTrue(reader.GetBoolean(2));
            Assert.IsTrue(reader.GetBoolean(3));
            Assert.IsFalse(await reader.ReadAsync(token));
            return ticket;
        }
    }
}
