using Dapper;
using Full.NET.Abstractions.Time;
using Full.NET.Data.Abstractions;
using Full.NET.IntegrationTests.Api;
using Full.NET.IntegrationTests.Notifications;
using Full.NET.Migrations.DbUp;
using Full.NET.Modules.Notifications.Contracts;
using Full.NET.Modules.Notifications.Execution;
using Full.NET.Modules.Notifications.Persistence;
using Full.NET.Modules.Notifications.Providers;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using MySqlConnector;

namespace Full.NET.IntegrationTests.Migrations;

public sealed partial class MySqlProtocolEngineBoundaryTests
{
    [TestMethod]
    [DataRow(false, DisplayName = "TiDB 通知后台续扫、外发栅栏与结果落库")]
    [DataRow(true, DisplayName = "OceanBase 通知后台续扫、外发栅栏与结果落库")]
    public Task Distributed_notification_hosted_delivery(bool oceanBase) =>
        WithDatabaseAsync(oceanBase, VerifyHostedNotificationDeliveryAsync);

    private static async Task VerifyHostedNotificationDeliveryAsync(
        MySqlConnectionStringBuilder settings, bool oceanBase, CancellationToken token)
    {
        settings.GuidFormat = MySqlGuidFormat.Binary16;
        await using var admin = new MySqlConnection(settings.ConnectionString);
        await admin.OpenAsync(token);
        Task<int> ExecuteAsync(string sql, object? args = null) =>
            admin.ExecuteAsync(new CommandDefinition(sql, args, cancellationToken: token));

        if (!oceanBase) await ExecuteAsync("SET GLOBAL tidb_enable_check_constraint = ON");
        await ExecuteAsync("CREATE DATABASE fullnet_notify");
        settings.Database = "fullnet_notify";
        await admin.ChangeDatabaseAsync(settings.Database, token);
        var provider = oceanBase ? DatabaseProvider.OceanBase : DatabaseProvider.TiDb;
        var runner = new DbUpMigrationRunner(Options.Create(new DatabaseOptions
        {
            Provider = provider,
            ConnectionString = settings.ConnectionString,
            MySqlGuidStorageMode = MySqlGuidStorageMode.Binary16,
            OceanBaseTenant = oceanBase ? "test" : null,
        }), NullLoggerFactory.Instance);
        Assert.IsTrue((await runner.MigrateAsync(token)).ExecutedScriptCount > 0);

        var intent = Guid.CreateVersion7();
        var profileVersion = Guid.CreateVersion7();
        var harness = new TestNotificationProviderHarness();
        var testAdapter = new TestNotificationProvider(harness);
        await SeedNotificationRouteAsync(admin, intent, profileVersion, testAdapter.Descriptor, token);
        var created = DateTime.UtcNow.AddHours(-1);
        var queued = new Guid[65];
        for (var index = 0; index < queued.Length; index++)
        {
            queued[index] = await AddDeliveryAsync(index);
        }

        Task<long> CountAsync(string sql, Guid id) =>
            admin.QuerySingleAsync<long>(new CommandDefinition(sql, new { Id = id }, cancellationToken: token));

        await CreateNotificationWorkerAsync(admin, settings, oceanBase, token);
        if (oceanBase) await VerifyOceanBaseNotificationLocksAsync(admin, settings.ConnectionString, intent, token);

        var clock = new NotificationOffsetClock { Offset = TimeSpan.FromMinutes(10) };
        Task<IHost> BuildWorkerAsync(string name, IClock? clockOverride = null) =>
            BuildNotificationWorkerAsync(provider, settings.ConnectionString, name, services =>
            {
                if (clockOverride is not null) services.Replace(ServiceDescriptor.Singleton(clockOverride));
                services.AddSingleton<IDataProtectionProvider>(new EphemeralDataProtectionProvider());
                services.AddSingleton<INotificationProviderAdapter>(testAdapter);
            });
        using var worker = await BuildWorkerAsync("Full.NET.IntegrationTests.DistributedNotificationDelivery", clock);
        var hosted = worker.Services.GetServices<IHostedService>().OfType<NotificationDeliveryHostedProcessor>().Single();
        await using (var backlog = worker.Services.CreateAsyncScope())
        {
            await backlog.ServiceProvider.GetRequiredService<NotificationDeliveryBatchProcessor>().SampleBacklogAsync(token);
        }
        var lockedIds = queued[..64];
        await using (var locks = await admin.BeginTransactionAsync(System.Data.IsolationLevel.ReadCommitted, token))
        {
            foreach (var id in lockedIds)
            {
                Assert.AreEqual(id, await admin.QuerySingleAsync<Guid>(new CommandDefinition(
                    "SELECT Id FROM fn_notifications_delivery WHERE Id=@Id FOR UPDATE",
                    new { Id = id }, locks, cancellationToken: token)));
            }

            Assert.AreEqual(0, await hosted.ProcessOnceAsync(token));
            Assert.AreEqual(0, harness.SendCount);
            Assert.AreEqual(1, await hosted.ProcessOnceAsync(token));
            Assert.HasCount(1, harness.IdempotencyKeysFor(queued[^1]));
            await locks.RollbackAsync(token);
        }

        Assert.AreEqual(1, await hosted.ProcessOnceAsync(token));
        Assert.AreEqual(2, harness.SendCount);
        Assert.HasCount(1, harness.IdempotencyKeysFor(queued[0]));
        Assert.AreEqual(2, harness.IdempotencyKeys.Distinct(StringComparer.Ordinal).Count());
        await AssertSentAsync(queued[^1]);
        await AssertSentAsync(queued[0]);
        await ExecuteAsync("""
            UPDATE fn_notifications_delivery SET NextAttemptAtUtc=TIMESTAMPADD(HOUR,1,UTC_TIMESTAMP(6))
            WHERE Id IN @Ids AND StatusKey='accepted'
            """, new { Ids = lockedIds });

        // 在传输替身已接受请求后使数据库租约到期；落后的 Worker 时钟不能让旧世代写入成功。
        clock.Offset = TimeSpan.FromMinutes(-10);
        var expired = await AddDeliveryAsync(65);
        harness.OnSendAsync = async (request, _) =>
        {
            Assert.AreEqual(expired, request.DeliveryId);
            Assert.AreEqual(1, await ExecuteAsync("""
                UPDATE fn_notifications_delivery SET LeaseExpiresAtUtc=TIMESTAMPADD(SECOND,-1,UTC_TIMESTAMP(6)) WHERE Id=@Id
                """, new { Id = expired }));
        };
        Assert.AreEqual(1, await hosted.ProcessOnceAsync(token));
        Assert.AreEqual(1, harness.IdempotencyKeysFor(expired).Count);
        Assert.AreEqual(0L, await CountAsync(
            "SELECT COUNT(*) FROM fn_notifications_delivery_attempt WHERE DeliveryId=@Id", expired));
        Assert.AreEqual(1L, await CountAsync("""
            SELECT COUNT(*) FROM fn_notifications_delivery
            WHERE Id=@Id AND StatusKey='accepted' AND DispatchLeaseGeneration=LeaseGeneration
              AND LeaseExpiresAtUtc <= UTC_TIMESTAMP(6)
            """, expired));

        // 由另一个实际轮询循环重领，旧世代配额保留待对账，传输不会再次调用。
        harness.OnSendAsync = null;
        using var takeover = await BuildWorkerAsync("Full.NET.IntegrationTests.DistributedNotificationTakeover");
        await takeover.StartAsync(token);
        try
        {
            using var deadline = CancellationTokenSource.CreateLinkedTokenSource(token);
            deadline.CancelAfter(TimeSpan.FromSeconds(25));
            using var timer = new PeriodicTimer(TimeSpan.FromMilliseconds(100));
            while (await timer.WaitForNextTickAsync(deadline.Token))
            {
                if (await admin.QuerySingleAsync<long>(new CommandDefinition("""
                    SELECT COUNT(*) FROM fn_notifications_delivery
                    WHERE Id=@Id AND StatusKey='unknown' AND LeaseGeneration=3
                        AND LeaseOwnerKey IS NULL AND NextAttemptAtUtc IS NULL
                    """, new { Id = expired }, cancellationToken: deadline.Token)) == 1)
                    break;
            }
        }
        finally
        {
            await takeover.StopAsync(CancellationToken.None);
        }
        Assert.AreEqual(3, harness.SendCount);
        Assert.AreEqual(1, harness.IdempotencyKeysFor(expired).Count);
        Assert.AreEqual(4L, await CountAsync("""
            SELECT COUNT(*) FROM fn_notifications_quota_reservation
            WHERE DeliveryId=@Id AND LeaseGeneration=2 AND StateKey='pending_reconciliation'
            """, expired));

        await VerifySmtpNotificationDeliveryAsync(admin, provider, settings.ConnectionString, token);

        var sending = await AddDeliveryAsync(66);
        await VerifyNotificationRevocationAsync(admin, provider, settings.ConnectionString, worker.Services,
            hosted, harness, intent, queued[1], sending, expired, token);
        await AssertSentAsync(sending);

        async Task<Guid> AddDeliveryAsync(int ordinal)
        {
            var id = Guid.CreateVersion7();
            var recipient = Guid.CreateVersion7();
            await ExecuteAsync("""
                INSERT INTO fn_notifications_recipient
                    (Id,IntentId,RecipientTypeKey,RecipientKey,UserId,ResolutionStatusKey,CreatedAtUtc)
                    VALUES (@Recipient,@Intent,'user',@RecipientKey,@Recipient,'resolved',@Created);
                INSERT INTO fn_notifications_delivery
                    (Id,IntentId,RecipientId,ChannelKey,ProviderProfileVersionId,StatusKey,CreatedAtUtc,NextAttemptAtUtc,ContentSnapshotJson)
                    VALUES (@Id,@Intent,@Recipient,@Channel,@ProfileVersion,'accepted',@Created,@Retry,
                            '{"subject":"Worker delivery","body":"Controlled transport"}');
                """, new { Id = id, Intent = intent, Recipient = recipient, RecipientKey = recipient.ToString("N"),
                    ProfileVersion = profileVersion, Channel = TestNotificationProvider.ChannelKey,
                    Created = created.AddTicks(ordinal * 10), Retry = ordinal < 32 ? (DateTime?)null : created });
            return id;
        }

        async Task AssertSentAsync(Guid id)
        {
            Assert.AreEqual(1L, await CountAsync("""
                SELECT COUNT(*) FROM fn_notifications_delivery AS delivery
                JOIN fn_notifications_delivery_attempt AS attempt ON attempt.DeliveryId=delivery.Id
                WHERE delivery.Id=@Id AND delivery.StatusKey='sent' AND delivery.LeaseOwnerKey IS NULL
                    AND delivery.LeaseGeneration=2 AND attempt.LeaseGeneration=2 AND attempt.ResultCategoryKey='succeeded'
                    AND attempt.ProviderMessageId IS NOT NULL AND attempt.FinishedAtUtc >= attempt.StartedAtUtc
                """, id));
            Assert.AreEqual(4L, await CountAsync("""
                SELECT COUNT(*) FROM fn_notifications_quota_reservation
                WHERE DeliveryId=@Id AND LeaseGeneration=2 AND StateKey='consumed'
                """, id));
        }
    }

    private static async Task CreateNotificationWorkerAsync(MySqlConnection admin, MySqlConnectionStringBuilder settings,
        bool oceanBase, CancellationToken token)
    {
        Task<int> ExecuteAsync(string sql) => admin.ExecuteAsync(new CommandDefinition(sql, cancellationToken: token));

        // 运行账号只能写队列与治理结果，发布的模板与渠道版本只有读权限。
        settings.UserID = oceanBase ? "notification_worker@test" : "notification_worker";
        settings.Password = Guid.NewGuid().ToString("N");
        await ExecuteAsync($"CREATE USER 'notification_worker'@'%' IDENTIFIED BY '{settings.Password}'");
        await ExecuteAsync("GRANT SELECT ON fullnet_notify.* TO 'notification_worker'@'%'");
        await ExecuteAsync("GRANT UPDATE ON fullnet_notify.fn_notifications_delivery TO 'notification_worker'@'%'");
        await ExecuteAsync("GRANT INSERT ON fullnet_notify.fn_notifications_delivery_attempt TO 'notification_worker'@'%'");
        await ExecuteAsync("GRANT INSERT, UPDATE ON fullnet_notify.fn_notifications_quota_counter TO 'notification_worker'@'%'");
        await ExecuteAsync("GRANT INSERT, UPDATE ON fullnet_notify.fn_notifications_quota_reservation TO 'notification_worker'@'%'");
        await ExecuteAsync("GRANT UPDATE ON fullnet_notify.fn_notifications_subscription_grant TO 'notification_worker'@'%'");
        if (oceanBase)
        {
            await ExecuteAsync("GRANT SELECT ON oceanbase.DBA_OB_TENANTS TO 'notification_worker'@'%'");
        }
    }

    private static async Task GrantNotificationLocksAsync(MySqlConnection admin, CancellationToken token)
    {
        await admin.ExecuteAsync(new CommandDefinition("""
            GRANT EXECUTE ON PROCEDURE fullnet_notify.fn_notifications_lock_quota_policy TO 'notification_worker'@'%';
            GRANT EXECUTE ON PROCEDURE fullnet_notify.fn_notifications_lock_send_intent TO 'notification_worker'@'%';
            """, cancellationToken: token));
    }

    private static Task<IHost> BuildNotificationWorkerAsync(DatabaseProvider provider, string connectionString,
        string name, Action<IServiceCollection> configureTargetServices, bool smtpEnabled = false) =>
        IntegrationWorkerHostFactory.BuildAsync(provider, connectionString,
            new Dictionary<string, string?>
            {
                ["Database:OceanBaseTenant"] = provider == DatabaseProvider.OceanBase ? "test" : null,
                ["Notifications:Worker:Enabled"] = "true",
                ["Notifications:Worker:BatchSize"] = "1",
                ["Notifications:Worker:MaxConcurrency"] = "1",
                ["Notifications:Worker:PollMilliseconds"] = "100",
                ["Notifications:Providers:Smtp:Enabled"] = smtpEnabled ? "true" : "false",
            },
            name, nameof(NotificationDeliveryHostedProcessor),
            configureTargetServices: configureTargetServices, migrationValidation: true);

    private static async Task VerifyOceanBaseNotificationLocksAsync(
        MySqlConnection admin, string runtimeConnectionString, Guid intentId, CancellationToken token)
    {
        var policyId = await admin.QuerySingleAsync<Guid>(new CommandDefinition(
            "SELECT Id FROM fn_notifications_quota_policy WHERE DimensionKey='provider'", cancellationToken: token));
        await using var worker = new MySqlConnection(runtimeConnectionString);
        await worker.OpenAsync(token);
        var policy = new { Id = policyId, TenantScopeKey = "host" };
        var intent = new { Id = intentId, TenantScopeKey = "host" };
        var policyCall = NotificationPlatformSql.LockQuotaPolicyOceanBase.Text;
        var intentCall = NotificationLifecycleSql.LockIntentOceanBase.Text;

        var noExecute = await Assert.ThrowsExactlyAsync<MySqlException>(() => worker.QuerySingleOrDefaultAsync<Guid?>(
            new CommandDefinition(policyCall, policy, cancellationToken: token)));
        Assert.IsTrue(noExecute.Number is 1370 or 1142 or 1044, $"意外的过程授权错误 {noExecute.Number}。");
        await worker.CloseAsync();

        await GrantNotificationLocksAsync(admin, token);
        await worker.OpenAsync(token);

        await AssertUpdateDeniedAsync("UPDATE fn_notifications_quota_policy SET MaxCount=MaxCount WHERE Id=@Id", policyId);
        await AssertUpdateDeniedAsync("UPDATE fn_notifications_intent SET Revision=Revision WHERE Id=@Id", intentId);
        await using (var held = await worker.BeginTransactionAsync(System.Data.IsolationLevel.ReadCommitted, token))
        {
            var directLock = await Assert.ThrowsExactlyAsync<MySqlException>(() => worker.QuerySingleAsync<Guid>(
                new CommandDefinition("SELECT Id FROM fn_notifications_quota_policy WHERE Id=@Id FOR UPDATE",
                    policy, held, cancellationToken: token)));
            Assert.AreEqual(1142, directLock.Number);
            Assert.IsNull(await worker.QuerySingleOrDefaultAsync<Guid?>(new CommandDefinition(intentCall,
                new { Id = intentId, TenantScopeKey = "HOST" }, held, cancellationToken: token)));
            Assert.AreEqual<Guid?>(intentId, await worker.QuerySingleOrDefaultAsync<Guid?>(
                new CommandDefinition(intentCall, intent, held, cancellationToken: token)));
            Assert.AreEqual<Guid?>(policyId, await worker.QuerySingleOrDefaultAsync<Guid?>(
                new CommandDefinition(policyCall, policy, held, cancellationToken: token)));
            await AssertLocksAsync(held: true);
            await held.RollbackAsync(token);
        }
        await AssertLocksAsync(held: false);

        async Task AssertUpdateDeniedAsync(string sql, Guid id)
        {
            var denied = await Assert.ThrowsExactlyAsync<MySqlException>(() => worker.ExecuteAsync(
                new CommandDefinition(sql, new { Id = id }, cancellationToken: token)));
            Assert.AreEqual(1142, denied.Number);
        }

        async Task AssertLocksAsync(bool held)
        {
            await using var probe = await admin.BeginTransactionAsync(System.Data.IsolationLevel.ReadCommitted, token);
            var rows = new[]
            {
                (Sql: "SELECT Id FROM fn_notifications_intent WHERE Id=@Id FOR UPDATE NOWAIT", Id: intentId),
                (Sql: "SELECT Id FROM fn_notifications_quota_policy WHERE Id=@Id FOR UPDATE NOWAIT", Id: policyId),
            };
            foreach (var (sql, id) in rows)
            {
                var command = new CommandDefinition(sql, new { Id = id }, probe, cancellationToken: token);
                if (held)
                {
                    var conflict = await Assert.ThrowsExactlyAsync<MySqlException>(() => admin.QuerySingleAsync<Guid>(command));
                    Assert.AreEqual(1205, conflict.Number);
                }
                else
                {
                    Assert.AreEqual(id, await admin.QuerySingleAsync<Guid>(command));
                }
            }
            await probe.RollbackAsync(token);
        }
    }

    private static async Task SeedNotificationRouteAsync(
        MySqlConnection admin, Guid intent, Guid profileVersion, NotificationProviderTypeDescriptor descriptor, CancellationToken token,
        string configuration = "{}", string? secretReference = null, bool seedHostQuota = true)
    {
        var created = DateTime.UtcNow;
        var producer = $"tests.distributed.{descriptor.ProviderTypeKey}";
        var scene = $"delivery.{descriptor.ProviderTypeKey}";
        var actor = Guid.CreateVersion7();
        await admin.ExecuteAsync(new CommandDefinition("""
            INSERT INTO fn_notifications_provider_profile
                (Id,ScopeKey,TenantScopeKey,ProfileKey,ProviderTypeKey,NonSecretConfigJson,SecretReference,IsEnabled,DraftRevision,CreatedById,CreatedAtUtc,UpdatedAtUtc)
                VALUES (@Profile,'host','host',@ProfileKey,@Provider,@Configuration,@SecretReference,1,1,@Actor,@Created,@Created);
            INSERT INTO fn_notifications_provider_profile_version
                (Id,ProfileId,VersionNumber,ProviderTypeKey,AdapterVersion,NonSecretConfigJson,SecretReference,ContentHash,PublishedById,PublishedAtUtc)
                VALUES (@ProfileVersion,@Profile,1,@Provider,@Adapter,@Configuration,@SecretReference,REPEAT('0',64),@Actor,@Created);
            INSERT INTO fn_notifications_template
                (Id,ScopeKey,TenantScopeKey,TemplateKey,ChannelKey,ContentCategoryKey,DraftSubject,DraftBodyJson,
                 DraftParameterSchemaJson,DraftRevision,CreatedById,CreatedAtUtc,UpdatedAtUtc)
                VALUES (@Template,'host','host',@TemplateKey,@Channel,'transactional','Delivery','{}','{}',1,@Actor,@Created,@Created);
            INSERT INTO fn_notifications_template_version
                (Id,TemplateId,VersionNumber,SchemaVersion,Subject,BodyJson,ParameterSchemaJson,
                 ContentClassificationKey,ContentHash,PublishedById,PublishedAtUtc)
                VALUES (@TemplateVersion,@Template,1,1,'Delivery','{}','{}','public',REPEAT('1',64),@Actor,@Created);
            INSERT INTO fn_notifications_producer_scene
                (Id,ScopeKey,TenantScopeKey,ProducerKey,SceneKey,PolicyCategoryKey,AllowedChannelKeysJson,CreatedById,CreatedAtUtc,UpdatedAtUtc)
                VALUES (@Catalog,'host','host',@Producer,@Scene,'transactional',JSON_ARRAY(@Channel),@Actor,@Created,@Created);
            INSERT INTO fn_notifications_intent
                (Id,ScopeKey,TenantScopeKey,ProducerKey,SceneKey,IdempotencyKey,TemplateVersionId,PolicyCategoryKey,DispatchModeKey,
                 RouteSnapshotJson,ParameterSnapshotJson,StatusKey,CreatedById,CreatedAtUtc)
                VALUES (@Intent,'host','host',@Producer,@Scene,'hosted-delivery',@TemplateVersion,'transactional','single',
                        '{}','{}','accepted',@Actor,@Created);
            """, new { Profile = Guid.CreateVersion7(), ProfileVersion = profileVersion, Provider = descriptor.ProviderTypeKey,
                Adapter = descriptor.AdapterVersion, Channel = descriptor.SupportedChannelKeys.Single(), Configuration = configuration,
                SecretReference = secretReference, ProfileKey = $"worker-{descriptor.ProviderTypeKey}",
                TemplateKey = $"delivery-{descriptor.ProviderTypeKey}",
                Template = Guid.CreateVersion7(), TemplateVersion = Guid.CreateVersion7(), Catalog = Guid.CreateVersion7(),
                Producer = producer, Scene = scene, Intent = intent, Actor = actor, Created = created }, cancellationToken: token));

        foreach (var (dimension, value) in new[]
        {
            (NotificationQuotaDimensions.Provider, descriptor.ProviderTypeKey),
            (NotificationQuotaDimensions.Tenant, "host"),
            (NotificationQuotaDimensions.Producer, producer),
            (NotificationQuotaDimensions.Scene, scene),
        })
        {
            if (!seedHostQuota && dimension == NotificationQuotaDimensions.Tenant) continue;
            await admin.ExecuteAsync(new CommandDefinition("""
                INSERT INTO fn_notifications_quota_policy
                    (Id,ScopeKey,TenantScopeKey,DimensionKey,DimensionValue,WindowSeconds,MaxCount,CreatedById,CreatedAtUtc,UpdatedAtUtc)
                    VALUES (@Id,'host','host',@Dimension,@Value,3600,10,@Actor,@Created,@Created)
                """, new { Id = Guid.CreateVersion7(), Dimension = dimension, Value = value, Actor = actor, Created = created },
                cancellationToken: token));
        }
    }

    private sealed class NotificationOffsetClock : IClock
    {
        private long _offsetTicks;
        public TimeSpan Offset { set => Interlocked.Exchange(ref _offsetTicks, value.Ticks); }
        public DateTimeOffset UtcNow => DateTimeOffset.UtcNow.AddTicks(Interlocked.Read(ref _offsetTicks));
    }
}
