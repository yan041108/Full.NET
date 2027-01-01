using System.Globalization;
using System.Security.Cryptography;
using System.Security.Cryptography.X509Certificates;
using System.Text;
using DotNet.Testcontainers.Builders;
using DotNet.Testcontainers.Configurations;
using DotNet.Testcontainers.Containers;
using Full.NET.Data.Abstractions;
using Full.NET.Migrations.DbUp;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using MySqlConnector;

namespace Full.NET.IntegrationTests.Migrations;

public sealed partial class MySqlProtocolEngineBoundaryTests
{
    private const UnixFileModes PrivateKeyMode = UnixFileModes.UserRead | UnixFileModes.UserWrite;

    [TestMethod]
    public async Task TiDb_migration_authenticates_tls_and_survives_ca_rotation()
    {
        using var deadline = new CancellationTokenSource(TimeSpan.FromMinutes(5));
        var token = deadline.Token;
        var root = Directory.CreateTempSubdirectory("fullnet-tidb-tls-");
        try
        {
            var now = DateTimeOffset.UtcNow;
            using var caKey = RSA.Create(2048);
            using var ca = CreateMigrationAuthority(caKey, "CN=Full.NET Migration Test CA", now);
            using var nextCaKey = RSA.Create(2048);
            using var nextCa = CreateMigrationAuthority(nextCaKey, "CN=Full.NET Migration Replacement CA", now);
            using var firstKey = RSA.Create(2048);
            using var firstCertificate = CreateMigrationServerCertificate(firstKey, ca, now);
            using var secondKey = RSA.Create(2048);
            using var secondCertificate = CreateMigrationServerCertificate(secondKey, ca, now);
            using var firstNextKey = RSA.Create(2048);
            using var firstNextCertificate = CreateMigrationServerCertificate(firstNextKey, nextCa, now);
            using var secondNextKey = RSA.Create(2048);
            using var secondNextCertificate = CreateMigrationServerCertificate(secondNextKey, nextCa, now);
            var caPath = Path.Combine(root.FullName, "ca.pem");
            var nextCaPath = Path.Combine(root.FullName, "next-ca.pem");
            var overlapCaPath = Path.Combine(root.FullName, "overlap-ca.pem");
            var caPem = ca.ExportCertificatePem();
            var nextCaPem = nextCa.ExportCertificatePem();
            await File.WriteAllTextAsync(caPath, caPem, token);
            await File.WriteAllTextAsync(nextCaPath, nextCaPem, token);
            await File.WriteAllTextAsync(overlapCaPath, $"{caPem}\n{nextCaPem}\n", token);

            await using var network = new NetworkBuilder().Build();
            await network.CreateAsync(token);
            await using var pd = TiDbPlacementDriver(network).Build();
            await pd.StartAsync(token);
            await using var kv = TiDbStorageNode(network).Build();
            await kv.StartAsync(token);
            await using var first = WithMigrationTls(TiDbSqlNode(network, "sql1"), firstCertificate, firstKey).Build();
            await using var second = WithMigrationTls(TiDbSqlNode(network, "sql2"), secondCertificate, secondKey).Build();
            await first.StartAsync(token);
            var settings = new MySqlConnectionStringBuilder
            {
                Server = "localhost", Port = first.GetMappedPublicPort(4000), UserID = "root",
                Pooling = false, SslMode = MySqlSslMode.VerifyFull, SslCa = caPath,
            };
            var firstAdmin = settings.ConnectionString;
            await using var admin = new MySqlConnection(settings.ConnectionString);
            await admin.OpenAsync(token);
            await using var command = admin.CreateCommand();
            async Task ExecuteAsync(string sql)
            {
                command.CommandText = sql;
                await command.ExecuteNonQueryAsync(token);
            }
            await ExecuteAsync("SET GLOBAL tidb_enable_check_constraint = ON");
            await ExecuteAsync("CREATE DATABASE fn_tls");
            settings.Password = Guid.NewGuid().ToString("N");
            await ExecuteAsync($"CREATE USER 'fn_tls_migrator'@'%' IDENTIFIED BY '{settings.Password}' REQUIRE SSL");
            await ExecuteAsync("GRANT ALL PRIVILEGES ON fn_tls.* TO 'fn_tls_migrator'@'%'");
            settings.UserID = "fn_tls_migrator";
            settings.Database = "fn_tls";

            var manifest = new FrameworkManifestMigrationOptions { ContentRoot = root.FullName };
            await File.WriteAllTextAsync(Path.Combine(root.FullName, manifest.RelativePath), """
                {"migrationInventory":{"selectionStatus":"preset-test","scripts":[
                    {"name":"001_Foundation.sql"},{"name":"009_UuidBinaryContract.sql"}]}}
                """, token);
            DbUpMigrationRunner Runner(MySqlConnectionStringBuilder target) => new(Options.Create(new DatabaseOptions
            {
                Provider = DatabaseProvider.TiDb, ConnectionString = target.ConnectionString,
                MySqlGuidStorageMode = MySqlGuidStorageMode.Binary16,
            }), NullLoggerFactory.Instance, Options.Create(new UuidBinaryContractOptions()),
                Options.Create(new PreV1NamingContractOptions()), Options.Create(manifest));
            foreach (var invalid in new[]
            {
                // 同一回环端点使用 IP 验证名称不符，避免将网络不通误记为握手拒绝。
                new MySqlConnectionStringBuilder(settings.ConnectionString) { Server = "127.0.0.1" },
                new MySqlConnectionStringBuilder(settings.ConnectionString) { SslCa = nextCaPath },
                new MySqlConnectionStringBuilder(settings.ConnectionString) { SslMode = MySqlSslMode.None, SslCa = "" },
            })
            {
                await Assert.ThrowsExactlyAsync<MySqlException>(() => Runner(invalid).MigrateAsync(token));
                command.CommandText = "SELECT COUNT(*) FROM information_schema.TABLES WHERE TABLE_SCHEMA='fn_tls'";
                Assert.AreEqual(0, Convert.ToInt32(await command.ExecuteScalarAsync(token), CultureInfo.InvariantCulture));
            }
            Assert.AreEqual(1, (await Runner(settings).MigrateAsync(token)).ExecutedScriptCount);
            const string journal = "SELECT UpdatedAtUtc FROM fn_tls.SchemaVersions WHERE ExecutorId IS NULL";
            command.CommandText = journal;
            var appliedAt = (DateTime?)await command.ExecuteScalarAsync(token);
            Assert.IsNotNull(appliedAt);

            await second.StartAsync(token);
            var secondSettings = new MySqlConnectionStringBuilder(settings.ConnectionString) { Port = second.GetMappedPublicPort(4000) };
            var secondAdmin = new MySqlConnectionStringBuilder(firstAdmin) { Port = secondSettings.Port };
            await using var survivorAdmin = new MySqlConnection(secondAdmin.ConnectionString);
            await survivorAdmin.OpenAsync(token);
            await using var survivorCommand = survivorAdmin.CreateCommand();
            Assert.AreEqual(0, (await Runner(secondSettings).MigrateAsync(token)).ExecutedScriptCount);

            DbUpMigrationRunner WithTrust(MySqlConnectionStringBuilder target, string trust) =>
                Runner(new MySqlConnectionStringBuilder(target.ConnectionString) { SslCa = trust });

            // 每次迁移都新建连接。混合信任窗口应同时接受已轮换和未轮换的节点。
            await ReloadMigrationTlsAsync(first, command, firstNextCertificate, firstNextKey, token);
            await Assert.ThrowsExactlyAsync<MySqlException>(() => Runner(settings).MigrateAsync(token));
            await Assert.ThrowsExactlyAsync<MySqlException>(() => WithTrust(secondSettings, nextCaPath).MigrateAsync(token));
            Assert.AreEqual(0, (await WithTrust(settings, overlapCaPath).MigrateAsync(token)).ExecutedScriptCount);
            Assert.AreEqual(0, (await WithTrust(secondSettings, overlapCaPath).MigrateAsync(token)).ExecutedScriptCount);

            await first.StopAsync(token);
            Assert.AreEqual(0, (await WithTrust(secondSettings, overlapCaPath).MigrateAsync(token)).ExecutedScriptCount);
            await ReloadMigrationTlsAsync(second, survivorCommand, secondNextCertificate, secondNextKey, token);
            await Assert.ThrowsExactlyAsync<MySqlException>(() => Runner(secondSettings).MigrateAsync(token));
            Assert.AreEqual(0, (await WithTrust(secondSettings, nextCaPath).MigrateAsync(token)).ExecutedScriptCount);
            survivorCommand.CommandText = journal;
            Assert.AreEqual(appliedAt, (DateTime?)await survivorCommand.ExecuteScalarAsync(token));
        }
        finally
        {
            root.Delete(true);
        }
    }

    // 私钥仅存在于测试进程及其容器。每个 SQL 节点使用独立证书和私钥。
    private static ContainerBuilder WithMigrationTls(ContainerBuilder node, X509Certificate2 certificate, RSA key) =>
        node.WithResourceMapping(Encoding.UTF8.GetBytes(certificate.ExportCertificatePem()), "/tls/server-cert.pem")
            .WithResourceMapping(Encoding.UTF8.GetBytes(key.ExportPkcs8PrivateKeyPem()), "/tls/server-key.pem", fileMode: PrivateKeyMode)
            .WithResourceMapping(Encoding.UTF8.GetBytes("""
                [security]
                ssl-key = "/tls/server-key.pem"
                ssl-cert = "/tls/server-cert.pem"
                """), "/tls/tidb.toml")
            .WithCommand("--config=/tls/tidb.toml");

    private static async Task ReloadMigrationTlsAsync(IContainer node, MySqlCommand command,
        X509Certificate2 certificate, RSA key, CancellationToken token)
    {
        await node.CopyAsync(Encoding.UTF8.GetBytes(certificate.ExportCertificatePem()), "/tls/server-cert.pem", ct: token);
        await node.CopyAsync(Encoding.UTF8.GetBytes(key.ExportPkcs8PrivateKeyPem()), "/tls/server-key.pem", fileMode: PrivateKeyMode, ct: token);
        command.CommandText = "ALTER INSTANCE RELOAD TLS";
        await command.ExecuteNonQueryAsync(token);
    }

    private static X509Certificate2 CreateMigrationAuthority(RSA key, string name, DateTimeOffset now)
    {
        var request = new CertificateRequest(name, key, HashAlgorithmName.SHA256, RSASignaturePadding.Pkcs1);
        request.CertificateExtensions.Add(new X509BasicConstraintsExtension(true, true, 0, true));
        request.CertificateExtensions.Add(new X509KeyUsageExtension(X509KeyUsageFlags.KeyCertSign, true));
        return request.CreateSelfSigned(now.AddMinutes(-5), now.AddHours(2));
    }

    private static X509Certificate2 CreateMigrationServerCertificate(RSA key, X509Certificate2 ca, DateTimeOffset now)
    {
        var request = new CertificateRequest("CN=localhost", key, HashAlgorithmName.SHA256, RSASignaturePadding.Pkcs1);
        var names = new SubjectAlternativeNameBuilder();
        names.AddDnsName("localhost");
        request.CertificateExtensions.Add(names.Build());
        request.CertificateExtensions.Add(new X509BasicConstraintsExtension(false, false, 0, true));
        request.CertificateExtensions.Add(new X509EnhancedKeyUsageExtension([new Oid("1.3.6.1.5.5.7.3.1")], true));
        return request.Create(ca, now.AddMinutes(-4), now.AddHours(1), RandomNumberGenerator.GetBytes(16));
    }
}
