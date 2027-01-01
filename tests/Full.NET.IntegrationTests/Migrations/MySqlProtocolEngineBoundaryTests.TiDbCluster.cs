using DotNet.Testcontainers.Builders;
using DotNet.Testcontainers.Networks;
using Full.NET.Data.Abstractions;
using Full.NET.Migrations.DbUp;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using MySqlConnector;

namespace Full.NET.IntegrationTests.Migrations;

public sealed partial class MySqlProtocolEngineBoundaryTests
{
    /// <summary>两个独立 SQL 节点共用一个存储实例，验证 SQL 节点退出后已提交的租约不会提前失效。</summary>
    [TestMethod]
    public async Task TiDb_outbox_recovers_after_sql_node_stop()
    {
        using var deadline = new CancellationTokenSource(TimeSpan.FromMinutes(5));
        var token = deadline.Token;
        await using var network = new NetworkBuilder().Build();
        await network.CreateAsync(token);
        await using var pd = TiDbPlacementDriver(network).Build();
        await pd.StartAsync(token);
        await using var kv = TiDbStorageNode(network).Build();
        await kv.StartAsync(token);

        await using var first = TiDbSqlNode(network, "sql1").Build();
        await using var second = TiDbSqlNode(network, "sql2").Build();
        await first.StartAsync(token);
        var settings = new MySqlConnectionStringBuilder
        {
            Server = first.Hostname, Port = first.GetMappedPublicPort(4000),
            UserID = "root", SslMode = MySqlSslMode.None, Pooling = false,
        };
        var root = Directory.CreateTempSubdirectory("fullnet-tidb-");
        try
        {
            await PrepareClusterOutboxAsync(settings, root.FullName, false, token);
            await second.StartAsync(token);
            await using var left = OutboxServices(settings, false, root.FullName);
            settings.Port = second.GetMappedPublicPort(4000);
            await using var right = OutboxServices(settings, false, root.FullName);
            await using var leftScope = left.CreateAsyncScope();
            await using var rightScope = right.CreateAsyncScope();
            var a = HostStore(leftScope.ServiceProvider);
            var b = HostStore(rightScope.ServiceProvider);
            var lease = TimeSpan.FromSeconds(30);
            var results = await Task.WhenAll(a.AcquireAsync(1, lease, token), b.AcquireAsync(1, lease, token));
            var old = results.SelectMany(batch => batch).Single();
            Assert.AreEqual(1, old.Attempts);
            var leftWon = results[0].Count == 1;
            var survivor = leftWon ? b : a;
            await (leftWon ? first : second).StopAsync(token);
            Assert.AreEqual(0, (await survivor.AcquireAsync(1, lease, token)).Count);

            // 等待真实数据库时钟推进，不修改 LockedUntilUtc 或伪造应用时钟。
            using var recovery = CancellationTokenSource.CreateLinkedTokenSource(token);
            recovery.CancelAfter(TimeSpan.FromSeconds(75));
            OutboxEnvelope? current;
            do
            {
                await Task.Delay(TimeSpan.FromSeconds(1), recovery.Token);
                current = (await survivor.AcquireAsync(1, lease, recovery.Token)).SingleOrDefault();
            } while (current is null);
            Assert.AreEqual(old.Id, current.Id);
            Assert.AreEqual(2, current.Attempts);
            Assert.AreNotEqual(old.LockId, current.LockId);

            // 旧 Worker 经存活节点重新连接，携带旧令牌也不得更新接管者的消息。
            await using var reconnect = (leftWon ? right : left).CreateAsyncScope();
            var stale = HostStore(reconnect.ServiceProvider);
            await Assert.ThrowsExactlyAsync<OutboxLeaseLostException>(() =>
                stale.RenewLeaseAsync([old.Id], old.LockId, lease, token));
            await Assert.ThrowsExactlyAsync<OutboxConcurrencyException>(() =>
                stale.MarkProcessedAsync(old.Id, old.LockId, token));
            await survivor.MarkProcessedAsync(current.Id, current.LockId, token);
            Assert.AreEqual(0, (await stale.AcquireAsync(1, lease, token)).Count);
        }
        finally
        {
            root.Delete(true);
        }
    }

    private static ContainerBuilder TiDbPlacementDriver(INetwork network) =>
        new ContainerBuilder("registry-1.docker.io/pingcap/pd@sha256:a043b91dc9a0ad8d1c2a2aa8b84ea3f28c2399f9245683cc83d1603b5ee1df9c")
            .WithNetwork(network).WithNetworkAliases("pd")
            .WithCommand("--name=pd", "--data-dir=/tmp/pd", "--client-urls=http://0.0.0.0:2379",
                "--peer-urls=http://0.0.0.0:2380", "--advertise-client-urls=http://pd:2379",
                "--advertise-peer-urls=http://pd:2380", "--initial-cluster=pd=http://pd:2380");

    private static ContainerBuilder TiDbStorageNode(INetwork network) =>
        new ContainerBuilder("registry-1.docker.io/pingcap/tikv@sha256:32addab3aadf4a094e566ee91e642931684974e49ea4bb79f293d7e01b933f4e")
            .WithNetwork(network).WithNetworkAliases("kv")
            .WithCommand("--addr=0.0.0.0:20160", "--advertise-addr=kv:20160", "--pd=pd:2379", "--data-dir=/tmp/kv");

    // 控制面与存储不对宿主机开放，SQL 节点仅映射回环端口。
    private static ContainerBuilder TiDbSqlNode(INetwork network, string alias) =>
        new ContainerBuilder(TiDbImage)
            .WithNetwork(network).WithNetworkAliases(alias)
            .WithCommand("--store=tikv", "--path=pd:2379", "--host=0.0.0.0", $"--advertise-address={alias}")
            .WithPortBinding(4000, true)
            .WithCreateParameterModifier(p => p.HostConfig!.PortBindings["4000/tcp"][0].HostIP = "127.0.0.1")
            .WithWaitStrategy(Wait.ForUnixContainer().UntilMessageIsLogged("server is running MySQL protocol"));

    private static async Task PrepareClusterOutboxAsync(MySqlConnectionStringBuilder settings, string root,
        bool oceanBase, CancellationToken token)
    {
        await using var admin = new MySqlConnection(settings.ConnectionString);
        await admin.OpenAsync(token);
        await using var command = admin.CreateCommand();
        async Task ExecuteAsync(string sql)
        {
            command.CommandText = sql;
            await command.ExecuteNonQueryAsync(token);
        }
        if (!oceanBase) await ExecuteAsync("SET GLOBAL tidb_enable_check_constraint = ON");
        await ExecuteAsync("CREATE DATABASE fullnet_cluster");
        settings.Database = "fullnet_cluster";
        var manifest = new FrameworkManifestMigrationOptions { ContentRoot = root };
        await File.WriteAllTextAsync(Path.Combine(root, manifest.RelativePath), """
            {"migrationInventory":{"selectionStatus":"preset-test","scripts":[
                {"name":"001_Foundation.sql"},{"name":"009_UuidBinaryContract.sql"}]}}
            """, token);
        var runner = new DbUpMigrationRunner(Options.Create(new DatabaseOptions
        {
            Provider = oceanBase ? DatabaseProvider.OceanBase : DatabaseProvider.TiDb,
            OceanBaseTenant = oceanBase ? "test" : null, ConnectionString = settings.ConnectionString,
            MySqlGuidStorageMode = MySqlGuidStorageMode.Binary16,
        }), NullLoggerFactory.Instance, Options.Create(new UuidBinaryContractOptions()),
            Options.Create(new PreV1NamingContractOptions()), Options.Create(manifest));
        Assert.AreEqual(1, (await runner.MigrateAsync(token)).ExecutedScriptCount);
        await ExecuteAsync("""
            INSERT INTO fullnet_cluster.fn_outbox_message
                (Id, MessageType, SchemaVersion, ContentType, Payload, OccurredAtUtc)
            VALUES (UNHEX('01989ABCDEF070008000000000000005'), 'test.node.stop', 1, 'test', X'01', UTC_TIMESTAMP(6))
            """);
        settings.UserID = oceanBase ? "cluster_worker@test" : "cluster_worker";
        settings.Password = Guid.NewGuid().ToString("N");
        await ExecuteAsync($"CREATE USER 'cluster_worker'@'%' IDENTIFIED BY '{settings.Password}'");
        await ExecuteAsync("GRANT SELECT ON fullnet_cluster.SchemaVersions TO 'cluster_worker'@'%'");
        await ExecuteAsync("GRANT SELECT ON fullnet_cluster.fn_uuid_contract_state TO 'cluster_worker'@'%'");
        await ExecuteAsync("GRANT SELECT,UPDATE ON fullnet_cluster.fn_outbox_message TO 'cluster_worker'@'%'");
        if (oceanBase) await ExecuteAsync("GRANT SELECT ON oceanbase.DBA_OB_TENANTS TO 'cluster_worker'@'%'");
    }
}
