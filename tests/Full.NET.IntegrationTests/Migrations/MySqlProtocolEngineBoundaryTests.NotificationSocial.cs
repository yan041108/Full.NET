using Dapper;
using Full.NET.Abstractions.Tenancy;
using Full.NET.Abstractions.Time;
using Full.NET.Data.Abstractions;
using Full.NET.Migrations.DbUp;
using Full.NET.Modules.Notifications.Configuration;
using Full.NET.Modules.Notifications.Contracts;
using Full.NET.Modules.Notifications.Execution;
using Full.NET.Modules.Notifications.Features.ManageDingTalkApprovalSync;
using Full.NET.Modules.Notifications.Features.ManageRecipientEndpoints;
using Full.NET.Modules.Notifications.Features.ManageWeChatMiniProgramBindings;
using Full.NET.Modules.Notifications.Persistence;
using Full.NET.Modules.Notifications.Providers;
using Full.NET.Modules.Notifications.Providers.DingTalk;
using Full.NET.Modules.Notifications.Providers.Smtp;
using Full.NET.Modules.Notifications.Providers.WeChatMiniProgram;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using MySqlConnector;

namespace Full.NET.IntegrationTests.Migrations;

public sealed partial class MySqlProtocolEngineBoundaryTests
{
    [TestMethod]
    [DataRow(false, DisplayName = "TiDB 审批续扫与微信订阅许可")]
    [DataRow(true, DisplayName = "OceanBase 审批续扫与微信订阅许可")]
    public Task Distributed_approval_poll_and_subscription(bool oceanBase) =>
        WithDatabaseAsync(oceanBase, VerifySocialNotificationsAsync);

    private static async Task VerifySocialNotificationsAsync(MySqlConnectionStringBuilder settings,
        bool oceanBase, CancellationToken token)
    {
        settings.GuidFormat = MySqlGuidFormat.Binary16;
        await using var admin = new MySqlConnection(settings.ConnectionString);
        await admin.OpenAsync(token);
        Task<int> ExecuteAsync(string sql) => admin.ExecuteAsync(new CommandDefinition(sql, cancellationToken: token));
        if (!oceanBase) await ExecuteAsync("SET GLOBAL tidb_enable_check_constraint = ON");
        await ExecuteAsync("CREATE DATABASE fullnet_notify");
        settings.Database = "fullnet_notify";
        await admin.ChangeDatabaseAsync(settings.Database, token);
        var provider = oceanBase ? DatabaseProvider.OceanBase : DatabaseProvider.TiDb;
        var runner = new DbUpMigrationRunner(Options.Create(new DatabaseOptions
        {
            Provider = provider, ConnectionString = settings.ConnectionString,
            MySqlGuidStorageMode = MySqlGuidStorageMode.Binary16, OceanBaseTenant = oceanBase ? "test" : null,
        }), NullLoggerFactory.Instance);
        Assert.IsTrue((await runner.MigrateAsync(token)).ExecutedScriptCount > 0);
        Assert.AreEqual(0, (await runner.MigrateAsync(token)).ExecutedScriptCount);

        await CreateNotificationWorkerAsync(admin, settings, oceanBase, token);
        var app = new MySqlConnectionStringBuilder(settings.ConnectionString)
        {
            UserID = oceanBase ? "social_app@test" : "social_app",
            Password = Guid.NewGuid().ToString("N")
        };
        await ExecuteAsync($"""
            CREATE USER 'social_app'@'%' IDENTIFIED BY '{app.Password}';
            GRANT SELECT ON fullnet_notify.* TO 'social_app'@'%';
            GRANT UPDATE ON fullnet_notify.fn_notifications_dingtalk_approval_sync TO 'social_app'@'%';
            GRANT INSERT,UPDATE ON fullnet_notify.fn_notifications_recipient_endpoint TO 'social_app'@'%';
            GRANT INSERT,UPDATE ON fullnet_notify.fn_notifications_wechat_miniprogram_binding TO 'social_app'@'%';
            GRANT INSERT,UPDATE ON fullnet_notify.fn_notifications_wechat_miniprogram_subscription TO 'social_app'@'%';
            GRANT INSERT,UPDATE ON fullnet_notify.fn_notifications_subscription_grant TO 'social_app'@'%';
            """);
        if (oceanBase)
        {
            await ExecuteAsync("GRANT SELECT ON oceanbase.DBA_OB_TENANTS TO 'social_app'@'%'");
            await GrantNotificationLocksAsync(admin, token);
            await ExecuteAsync("GRANT EXECUTE ON PROCEDURE fullnet_notify.fn_notifications_lock_wechat_binding TO 'notification_worker'@'%'");
        }

        var protection = new EphemeralDataProtectionProvider();
        var transport = new SocialTransport();
        void Configure(IServiceCollection services)
        {
            services.AddSingleton<IDataProtectionProvider>(protection);
            services.AddSingleton<INotificationSecretResolver>(transport);
            services.AddSingleton<IWeChatMiniProgramTransport>(transport);
            services.AddSingleton<WeChatMiniProgramAccessTokenCache>();
            services.AddSingleton<INotificationProviderAdapter, WeChatMiniProgramNotificationProviderAdapter>();
        }
        using var client = await BuildNotificationWorkerAsync(provider, app.ConnectionString,
            "Full.NET.IntegrationTests.SocialManagement", services =>
            {
                Configure(services);
                services.AddScoped<RecipientEndpointStore>();
                services.AddScoped<WeChatMiniProgramBindingService>();
                services.AddSingleton<IDingTalkTransport>(transport);
                services.AddSingleton<DingTalkAccessTokenCache>();
                services.AddSingleton<IOptions<DingTalkApprovalSyncOptions>>(Options.Create(new DingTalkApprovalSyncOptions
                    { Enabled = true, AppKey = "test-app", AppSecretReference = "test://social" }));
                services.AddScoped<DingTalkApprovalSyncService>();
            });
        using var worker = await BuildNotificationWorkerAsync(provider, settings.ConnectionString,
            "Full.NET.IntegrationTests.SocialWorker", services =>
            {
                Configure(services);
                services.AddSingleton<IClock>(new NotificationOffsetClock { Offset = TimeSpan.FromMinutes(10) });
            });
        await using var first = client.Services.CreateAsyncScope();
        await using var second = client.Services.CreateAsyncScope();
        first.ServiceProvider.GetRequiredService<ICurrentTenantContextWriter>().SetHost();
        second.ServiceProvider.GetRequiredService<ICurrentTenantContextWriter>().SetHost();
        await VerifyApprovalPagesAsync(admin, first.ServiceProvider, transport, token);
        await VerifyWeChatDeliveryAsync(admin, first.ServiceProvider, second.ServiceProvider,
            worker.Services, settings.ConnectionString, provider, transport, token);
    }

    private static async Task VerifyApprovalPagesAsync(MySqlConnection admin, IServiceProvider services,
        SocialTransport transport, CancellationToken token)
    {
        var ids = Enumerable.Range(0, 21).Select(_ => Guid.CreateVersion7()).Order().ToArray();
        var created = DateTime.UtcNow;
        await admin.ExecuteAsync(new CommandDefinition("""
            INSERT INTO fn_notifications_dingtalk_approval_sync
                (Id,TenantScopeKey,WorkflowInstanceId,IdempotencyKey,DingTalkProcessInstanceId,ProcessCode,
                 OriginatorUserId,DeptId,Title,StatusKey,CreatedAtUtc,CreatedByUserId)
            VALUES (@Id,'host',@Id,@Key,@Key,'test','test-user',1,'poll','running',@Created,@Id)
            """, ids.Select(id => new { Id = id, Key = id.ToString("N"), Created = created }), cancellationToken: token));

        var context = services.GetRequiredService<ICurrentTenantContextWriter>();
        var service = services.GetRequiredService<DingTalkApprovalSyncService>();
        context.SetTenant(new TenantContext(Guid.CreateVersion7(), "other", "其他租户"));
        Assert.AreEqual(0L, (await service.ListAsync(1, 20, token)).Value!.Total);
        context.SetHost();
        Assert.AreEqual(ids[^1], (await service.ListAsync(1, 1, token)).Value!.Items.Single().Id);
        Assert.AreEqual(ids[0], (await service.ListAsync(2, 20, token)).Value!.Items.Single().Id);
        Assert.HasCount(0, (await service.ListAsync(int.MaxValue, 100, token)).Value!.Items);
        // 前 20 项一直处于 running，续扫必须抵达第 21 项，之后回卷不能重查已完成项。
        transport.Terminal = ids[^1].ToString("N");
        Assert.AreEqual(0, await service.ProcessPendingAsync(token));
        Assert.HasCount(20, transport.Polled);
        Assert.AreEqual(1, await service.ProcessPendingAsync(token));
        CollectionAssert.AreEqual(ids.Select(id => id.ToString("N")).ToArray(), transport.Polled);
        Assert.AreEqual(0, await service.ProcessPendingAsync(token));
        Assert.HasCount(41, transport.Polled);
        Assert.AreEqual(1, transport.Polled.Count(id => id == transport.Terminal));
        Assert.AreEqual("completed", (await service.GetByIdAsync(ids[^1], token)).Value!.StatusKey);
    }

    private static async Task VerifyWeChatDeliveryAsync(MySqlConnection admin, IServiceProvider first, IServiceProvider second,
        IServiceProvider worker, string workerConnection, DatabaseProvider provider, SocialTransport transport, CancellationToken token)
    {
        const string appId = "wx-demo";
        const string template = "tpl-demo";
        var profile = Guid.CreateVersion7();
        var intent = Guid.CreateVersion7();
        var user = Guid.CreateVersion7();
        var adapter = worker.GetServices<INotificationProviderAdapter>().OfType<WeChatMiniProgramNotificationProviderAdapter>().Single();
        await SeedNotificationRouteAsync(admin, intent, profile, adapter.Descriptor, token,
            """{"appId":"wx-demo","defaultTemplateId":"tpl-demo"}""", "test://social");
        await admin.ExecuteAsync(new CommandDefinition("""
            UPDATE fn_notifications_provider_profile SET LatestPublishedVersionId=@Profile
            WHERE ProviderTypeKey='im.wechat_miniprogram'
            """, new { Profile = profile }, cancellationToken: token));
        var service = first.GetRequiredService<WeChatMiniProgramBindingService>();
        var peer = second.GetRequiredService<WeChatMiniProgramBindingService>();
        var context = second.GetRequiredService<ICurrentTenantContextWriter>();
        var binding = (await service.ExchangeCodeAsync(user, new(profile, "openid-one"), token)).Value!;
        Assert.IsNotNull(binding);
        Assert.IsTrue((await peer.ExchangeCodeAsync(Guid.CreateVersion7(), new(profile, "openid-two"), token)).IsSuccess);
        var page = (await service.ListAsync(1, 1, token)).Value!;
        Assert.AreEqual(2L, page.Total);
        Assert.AreNotEqual(page.Items.Single().Id, (await service.ListAsync(2, 1, token)).Value!.Items.Single().Id);
        Assert.HasCount(0, (await service.ListAsync(int.MaxValue, 100, token)).Value!.Items);

        var accepted = new RecordWeChatMiniProgramSubscriptionRequest(template, "accepted", Guid.CreateVersion7());
        context.SetTenant(new TenantContext(Guid.CreateVersion7(), "other", "隔离测试租户"));
        Assert.AreEqual(0L, (await peer.ListAsync(1, 10, token)).Value!.Total);
        Assert.AreEqual(NotificationsErrorCodes.WeChatMiniProgramBindingNotFound,
            (await peer.RecordSubscriptionAsync(user, appId, accepted, token)).Error?.Code);
        context.SetHost();
        var reports = await Task.WhenAll(service.RecordSubscriptionAsync(user, appId, accepted, token),
            peer.RecordSubscriptionAsync(user, appId, accepted, token));
        Assert.IsTrue(reports.All(report => report.IsSuccess));
        Assert.IsFalse((await service.RecordSubscriptionAsync(user, appId, accepted with { StatusKey = "rejected" }, token)).IsSuccess);

        if (provider == DatabaseProvider.OceanBase)
        {
            await using var limited = new MySqlConnection(workerConnection);
            await limited.OpenAsync(token);
            var denied = await Assert.ThrowsExactlyAsync<MySqlException>(() => limited.ExecuteAsync(new CommandDefinition(
                "UPDATE fn_notifications_wechat_miniprogram_binding SET UpdatedAtUtc=NULL WHERE Id=@Id",
                new { Id = binding.Id }, cancellationToken: token)));
            Assert.AreEqual(1142, denied.Number);
            Assert.IsNull(await limited.QuerySingleOrDefaultAsync<Guid?>(new CommandDefinition(
                NotificationSubscriptionGrantSql.LockBindingOceanBase.Text,
                new { TenantScopeKey = "other", UserId = user, AppId = appId }, cancellationToken: token)));
        }

        await using var left = worker.CreateAsyncScope();
        await using var right = worker.CreateAsyncScope();
        var a = Guid.CreateVersion7();
        var b = Guid.CreateVersion7();
        Task<int> ReserveAsync(IServiceProvider sp, Guid delivery, long generation) =>
            ActivatorUtilities.CreateInstance<NotificationSubscriptionGovernor>(sp)
                .ReserveAsync(delivery, generation, "host", user, appId, template, profile, token);
        var race = await Task.WhenAll(ReserveAsync(left.ServiceProvider, a, 1), ReserveAsync(right.ServiceProvider, b, 1));
        CollectionAssert.AreEquivalent(new[] { 0, 1 }, race);
        var winner = race[0] == 1 ? a : b;
        Assert.AreEqual(-1, await ReserveAsync(left.ServiceProvider, winner, 2));
        Assert.AreEqual("pending_reconciliation", await StateAsync(accepted.AuthorizationId));

        var reject = new RecordWeChatMiniProgramSubscriptionRequest(template, "rejected", Guid.CreateVersion7());
        Assert.IsTrue((await service.RecordSubscriptionAsync(user, appId, reject, token)).IsSuccess);
        var replay = await peer.RecordSubscriptionAsync(user, appId, accepted, token);
        Assert.AreEqual("rejected", replay.Value!.Subscriptions.Single().StatusKey);
        var consent = await AcceptAsync();

        // 尝试换到其他用户已占用的身份。唯一冲突必须回滚已更新的端点密文以及绑定上的订阅状态。
        var before = await ProtectedValueAsync();
        var failed = await service.ExchangeCodeAsync(user, new(profile, "openid-two"), token);
        Assert.AreEqual(NotificationsErrorCodes.WeChatMiniProgramBindingValidationFailed, failed.Error?.Code);
        Assert.IsTrue(before == await ProtectedValueAsync());
        Assert.AreEqual("available", await StateAsync(consent));

        // 在预留已提交、外发最终复检尚未取得意图锁时，另一个请求换绑并重新授权。
        var stale = await AddDeliveryAsync();
        var scope = left.ServiceProvider;
        scope.GetRequiredService<ICurrentTenantContextWriter>().SetHost();
        var gate = new BeforeSendQueries(scope.GetRequiredService<IQueryExecutor>(),
            NotificationLifecycleSql.SelectWorkerIntentLock(provider), async () =>
            {
                Assert.AreEqual("reserved", await StateAsync(consent));
                var rebound = await peer.ExchangeCodeAsync(user, new(profile, "openid-new"), token);
                Assert.AreEqual(binding.Id, rebound.Value!.Id);
                Assert.AreEqual("rejected", rebound.Value.Subscriptions.Single().StatusKey);
                await AcceptAsync();
            });
        var processor = ActivatorUtilities.CreateInstance<NotificationDeliveryBatchProcessor>(scope, gate);
        Assert.AreEqual(1, await processor.ProcessPendingAsync(token));
        Assert.AreEqual("suppressed", await DeliveryStatusAsync(stale));
        Assert.AreEqual("revoked", await StateAsync(consent));
        Assert.HasCount(0, transport.Sent);
        var sent = await AddDeliveryAsync();
        Assert.AreEqual(1, await processor.ProcessPendingAsync(token));
        Assert.AreEqual("sent", await DeliveryStatusAsync(sent));
        Assert.AreEqual("openid-new", transport.Sent.Single());
        var exhausted = await AddDeliveryAsync();
        Assert.AreEqual(1, await processor.ProcessPendingAsync(token));
        Assert.AreEqual("suppressed", await DeliveryStatusAsync(exhausted));
        Assert.HasCount(1, transport.Sent);
        Assert.AreEqual("pending_reconciliation", await StateAsync(accepted.AuthorizationId));

        Task<string> ProtectedValueAsync() => admin.QuerySingleAsync<string>(new CommandDefinition(
            "SELECT ProtectedValue FROM fn_notifications_recipient_endpoint WHERE Id=@Id",
            new { Id = binding.RecipientEndpointId }, cancellationToken: token));
        Task<string> StateAsync(Guid id) => admin.QuerySingleAsync<string>(new CommandDefinition(
            "SELECT StateKey FROM fn_notifications_subscription_grant WHERE AuthorizationId=@Id",
            new { Id = id }, cancellationToken: token));
        Task<string> DeliveryStatusAsync(Guid id) => admin.QuerySingleAsync<string>(new CommandDefinition(
            "SELECT StatusKey FROM fn_notifications_delivery WHERE Id=@Id", new { Id = id }, cancellationToken: token));

        async Task<Guid> AcceptAsync()
        {
            var id = Guid.CreateVersion7();
            Assert.IsTrue((await service.RecordSubscriptionAsync(user, appId, accepted with { AuthorizationId = id }, token)).IsSuccess);
            return id;
        }

        async Task<Guid> AddDeliveryAsync()
        {
            var id = Guid.CreateVersion7();
            await admin.ExecuteAsync(new CommandDefinition("""
                INSERT INTO fn_notifications_recipient
                    (Id,IntentId,RecipientTypeKey,RecipientKey,UserId,ResolutionStatusKey,CreatedAtUtc)
                    VALUES (@Recipient,@Intent,'user',@Key,@User,'resolved',UTC_TIMESTAMP(6));
                INSERT INTO fn_notifications_delivery
                    (Id,IntentId,RecipientId,ChannelKey,ProviderProfileVersionId,StatusKey,CreatedAtUtc,ContentSnapshotJson)
                    VALUES (@Id,@Intent,@Recipient,'wechat_miniprogram',@Profile,'accepted',UTC_TIMESTAMP(6),
                            '{"subject":"tpl-demo","body":"{}"}');
                """, new { Id = id, Recipient = Guid.CreateVersion7(), Intent = intent, User = user,
                    Key = id.ToString("N"), Profile = profile }, cancellationToken: token));
            return id;
        }
    }

    private sealed class BeforeSendQueries(IQueryExecutor inner, SqlStatement intentLock, Func<Task> rebind) : IQueryExecutor
    {
        private int _locks;

        public async Task<T?> QuerySingleOrDefaultAsync<T>(SqlStatement statement, object? parameters = null,
            CancellationToken cancellationToken = default)
        {
            if (statement == intentLock && ++_locks == 2) await rebind();
            return await inner.QuerySingleOrDefaultAsync<T>(statement, parameters, cancellationToken);
        }

        public Task<IReadOnlyList<T>> QueryAsync<T>(SqlStatement statement, object? parameters = null,
            CancellationToken cancellationToken = default) => inner.QueryAsync<T>(statement, parameters, cancellationToken);
    }

    // 只替换外部凭据与厂商网络，审批游标、绑定加密、租约、配额和许可均走真实服务。
    private sealed class SocialTransport : INotificationSecretResolver, IDingTalkTransport, IWeChatMiniProgramTransport
    {
        public List<string> Polled { get; } = [];
        public List<string> Sent { get; } = [];
        public string? Terminal { get; set; }

        public ValueTask<string?> ResolveAsync(string providerTypeKey, string? secretReference, CancellationToken token) =>
            ValueTask.FromResult<string?>(secretReference == "test://social" ? "test-credential" : null);

        ValueTask<DingTalkAccessToken> IDingTalkTransport.GetAccessTokenAsync(string key, string secret, CancellationToken token) =>
            ValueTask.FromResult(new DingTalkAccessToken("fixture", DateTimeOffset.UtcNow.AddHours(1)));

        public ValueTask<DingTalkProcessInstanceSnapshot> GetProcessInstanceAsync(string accessToken, string processInstanceId,
            CancellationToken token, string? correlationFieldName = null)
        {
            Polled.Add(processInstanceId);
            return ValueTask.FromResult(new DingTalkProcessInstanceSnapshot(processInstanceId,
                processInstanceId == Terminal ? "COMPLETED" : "RUNNING", null, null));
        }

        public ValueTask<string> CreateProcessInstanceAsync(string accessToken,
            DingTalkCreateProcessInstanceCommand command, CancellationToken token) => throw new NotSupportedException();

        public ValueTask<string> CreateAndDeliverAsync(string accessToken,
            DingTalkCreateAndDeliverCommand command, CancellationToken token) => throw new NotSupportedException();

        ValueTask<WeChatMiniProgramAccessToken> IWeChatMiniProgramTransport.GetAccessTokenAsync(
            string appId, string secret, CancellationToken token) =>
            ValueTask.FromResult(new WeChatMiniProgramAccessToken("fixture", DateTimeOffset.UtcNow.AddHours(1)));

        public ValueTask<WeChatMiniProgramSession> ExchangeJsCodeAsync(string appId, string secret, string jsCode,
            CancellationToken token) => ValueTask.FromResult(new WeChatMiniProgramSession(jsCode, null));

        public ValueTask<string> SendSubscribeMessageAsync(string accessToken,
            WeChatMiniProgramSubscribeSendCommand command, CancellationToken token)
        {
            Sent.Add(command.ToUserOpenId);
            return ValueTask.FromResult("fixture-message");
        }
    }
}
