using Dapper;
using DotNet.Testcontainers.Builders;
using DotNet.Testcontainers.Containers;
using Full.NET.Data.Abstractions;
using Full.NET.IntegrationTests.Notifications;
using Full.NET.Migrations.DbUp;
using Full.NET.Modules.Notifications.Execution;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using MySqlConnector;

namespace Full.NET.IntegrationTests.Migrations;

public sealed partial class MySqlProtocolEngineBoundaryTests
{
    [TestMethod]
    public async Task TiDb_smtp_worker_recovers_after_sql_node_stop()
    {
        using var deadline = new CancellationTokenSource(TimeSpan.FromMinutes(6));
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
        var admin = new MySqlConnectionStringBuilder
        {
            Server = first.Hostname, Port = first.GetMappedPublicPort(4000),
            UserID = "root", SslMode = MySqlSslMode.None, Pooling = false,
        };
        await VerifySmtpNodeStopAsync(admin, [first, second], null, token);
    }

    [TestMethod]
    public Task OceanBase_smtp_worker_recovers_after_delivery_leader_stop() =>
        WithOceanBaseClusterAsync(VerifySmtpNodeStopAsync);

    private static async Task VerifySmtpNodeStopAsync(MySqlConnectionStringBuilder admin, IContainer[] nodes,
        string[]? addresses, CancellationToken token)
    {
        var oceanBase = addresses is not null;
        var provider = oceanBase ? DatabaseProvider.OceanBase : DatabaseProvider.TiDb;
        var root = Directory.CreateTempSubdirectory("fullnet-smtp-cluster-");
        try
        {
            var worker = await PrepareClusterNotificationsAsync(admin, provider, root.FullName, token);
            if (!oceanBase) await nodes[1].StartAsync(token);
            const string table = "fn_notifications_delivery";
            var owner = addresses is null ? 0 : await ReadTableLeaderAsync(admin, addresses, admin.Database, table, token);
            Assert.IsTrue(owner >= 0);
            var peers = Enumerable.Range(0, nodes.Length).Where(index => index != owner).ToArray();
            var port = oceanBase ? 2881 : 4000;
            worker.Port = nodes[owner].GetMappedPublicPort(port);
            await using var inbox = new ControlledSmtpInbox(startTls: true);
            var route = new SmtpTestRoute(provider, inbox);
            using var sender = await route.BuildWorkerAsync("Full.NET.IntegrationTests.ClusterSmtpSender",
                worker.ConnectionString, root.FullName);
            var sending = sender.Services.GetServices<IHostedService>().OfType<NotificationDeliveryHostedProcessor>().Single();
            admin.Port = nodes[peers[0]].GetMappedPublicPort(port);
            worker.Port = admin.Port;
            using var recovery = await route.BuildWorkerAsync("Full.NET.IntegrationTests.ClusterSmtpRecovery",
                worker.ConnectionString, root.FullName);
            var recovering = recovery.Services.GetServices<IHostedService>().OfType<NotificationDeliveryHostedProcessor>().Single();
            await using var observer = new MySqlConnection(admin.ConnectionString);
            await observer.OpenAsync(token);
            await route.SeedAsync(observer, sender, seedHostQuota: true, token);
            var (delivery, recipient) = await route.AddDeliveryAsync(observer, token);

            // 在收件箱收齐 DATA 与发出成功响应之间停机，旧 Worker 无法向原节点提交结果。
            var received = inbox.ReceiveAsync("accepted", token, beforeDataResponse: async smtpToken =>
            {
                if (addresses is not null)
                    Assert.AreEqual(owner, await ReadTableLeaderAsync(admin, addresses, admin.Database, table, smtpToken));
                await nodes[owner].StopAsync(smtpToken);
            });
            var lost = await Assert.ThrowsExactlyAsync<MySqlException>(() => sending.ProcessOnceAsync(token));
            Assert.IsTrue(lost.Number is 0 or 1042 or 2002 or 2003 or 2013, $"意外的连接错误 {lost.Number}。");
            var messageId = route.VerifyMail(await received.WaitAsync(TimeSpan.FromSeconds(10), token), recipient);
            if (addresses is not null)
                await WaitForNewLeaderAsync(admin, nodes, addresses, peers, admin.Database, table, token);

            // 读取幸存节点的数据库时钟，不能通过改写租约使竞争者提前接管。
            await observer.CloseAsync();
            await observer.OpenAsync(token);
            Task<int> LeaseExpiredAsync(CancellationToken cancellationToken) =>
                observer.QuerySingleAsync<int>(new CommandDefinition("""
                    SELECT LeaseExpiresAtUtc <= UTC_TIMESTAMP(6) FROM fn_notifications_delivery
                    WHERE Id=@Id AND StatusKey='accepted' AND LeaseGeneration=2 AND DispatchLeaseGeneration=2
                        AND LeaseOwnerKey IS NOT NULL AND LeaseExpiresAtUtc IS NOT NULL
                    """, new { Id = delivery }, cancellationToken: cancellationToken));
            Assert.AreEqual(0, await LeaseExpiredAsync(token));
            Assert.AreEqual(0, await recovering.ProcessOnceAsync(token));
            using var expiry = CancellationTokenSource.CreateLinkedTokenSource(token);
            expiry.CancelAfter(TimeSpan.FromSeconds(80));
            while (await LeaseExpiredAsync(expiry.Token) == 0)
                await Task.Delay(TimeSpan.FromSeconds(1), expiry.Token);
            Assert.AreEqual(1, await recovering.ProcessOnceAsync(token));
            Assert.AreEqual(0, await recovering.ProcessOnceAsync(token));
            Assert.IsFalse(inbox.HasPendingConnection);

            var attempt = await observer.QuerySingleAsync<long>(new CommandDefinition("""
                SELECT a.LeaseGeneration FROM fn_notifications_delivery d
                JOIN fn_notifications_delivery_attempt a ON a.DeliveryId=d.Id
                WHERE d.Id=@Id AND d.StatusKey='unknown' AND d.LeaseGeneration=3
                    AND d.LeaseOwnerKey IS NULL AND d.NextAttemptAtUtc IS NULL
                    AND a.ResultCategoryKey='unknown' AND a.ProviderMessageId IS NULL
                """, new { Id = delivery }, cancellationToken: token));
            Assert.AreEqual(3L, attempt);
            Assert.AreEqual(4L, await observer.QuerySingleAsync<long>(new CommandDefinition("""
                SELECT COUNT(*) FROM fn_notifications_quota_reservation
                WHERE DeliveryId=@Id AND LeaseGeneration=2 AND StateKey='pending_reconciliation'
                """, new { Id = delivery }, cancellationToken: token)));

            // 再投递一条新邮件，确认接管宿主仍能实际外发与提交，排除整个渠道停摆造成的假通过。
            var (next, nextRecipient) = await route.AddDeliveryAsync(observer, token);
            var nextMail = inbox.ReceiveAsync("accepted", token);
            Assert.AreEqual(1, await recovering.ProcessOnceAsync(token));
            var nextMessageId = route.VerifyMail(await nextMail.WaitAsync(TimeSpan.FromSeconds(10), token), nextRecipient);
            Assert.AreNotEqual(messageId, nextMessageId);
            Assert.AreEqual(nextMessageId, await observer.QuerySingleAsync<string>(new CommandDefinition("""
                SELECT a.ProviderMessageId FROM fn_notifications_delivery d
                JOIN fn_notifications_delivery_attempt a ON a.DeliveryId=d.Id
                WHERE d.Id=@Id AND d.StatusKey='sent' AND a.ResultCategoryKey='succeeded'
                """, new { Id = next }, cancellationToken: token)));
            Assert.IsFalse(inbox.HasPendingConnection);
        }
        finally
        {
            root.Delete(true);
        }
    }

    private static async Task<MySqlConnectionStringBuilder> PrepareClusterNotificationsAsync(
        MySqlConnectionStringBuilder settings, DatabaseProvider provider, string root, CancellationToken token)
    {
        var oceanBase = provider == DatabaseProvider.OceanBase;
        settings.GuidFormat = MySqlGuidFormat.Binary16;
        await using var admin = new MySqlConnection(settings.ConnectionString);
        await admin.OpenAsync(token);
        if (!oceanBase)
            await admin.ExecuteAsync(new CommandDefinition("SET GLOBAL tidb_enable_check_constraint = ON", cancellationToken: token));
        await admin.ExecuteAsync(new CommandDefinition("CREATE DATABASE fullnet_notify", cancellationToken: token));
        settings.Database = "fullnet_notify";
        var manifest = new FrameworkManifestMigrationOptions { ContentRoot = root };
        await File.WriteAllTextAsync(Path.Combine(root, manifest.RelativePath), """
            {"migrationInventory":{"selectionStatus":"preset-test","scripts":[
              {"name":"009_UuidBinaryContract.sql"},{"name":"104_NotificationsPlatformExtension.sql"},
              {"name":"144_NotificationsIntentAttachment.sql"},{"name":"279_NotificationsProducerSceneCatalog.sql"},
              {"name":"281_NotificationsQuotaGovernance.sql"},{"name":"284_NotificationsSubscriptionGrant.sql"}]}}
            """, token);
        var runner = new DbUpMigrationRunner(Options.Create(new DatabaseOptions
        {
            Provider = provider, OceanBaseTenant = oceanBase ? "test" : null, ConnectionString = settings.ConnectionString,
            MySqlGuidStorageMode = MySqlGuidStorageMode.Binary16,
        }), NullLoggerFactory.Instance, Options.Create(new UuidBinaryContractOptions()),
            Options.Create(new PreV1NamingContractOptions()), Options.Create(manifest));
        Assert.AreEqual(oceanBase ? 2 : 1, (await runner.MigrateAsync(token)).ExecutedScriptCount);
        var worker = new MySqlConnectionStringBuilder(settings.ConnectionString);
        await CreateNotificationWorkerAsync(admin, worker, oceanBase, token);
        if (oceanBase) await GrantNotificationLocksAsync(admin, token);
        return worker;
    }
}
