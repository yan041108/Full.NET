using System.Text.Json;
using Dapper;
using Full.NET.Abstractions.Tenancy;
using Full.NET.Data.Abstractions;
using Full.NET.IntegrationTests.Notifications;
using Full.NET.Modules.Notifications.Contracts;
using Full.NET.Modules.Notifications.Domain;
using Full.NET.Modules.Notifications.Execution;
using Full.NET.Modules.Notifications.Features.ManageDeliveries;
using Full.NET.Modules.Notifications.Providers;
using Full.NET.Modules.Notifications.Providers.Smtp;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Hosting;
using MySqlConnector;

namespace Full.NET.IntegrationTests.Migrations;

public sealed partial class MySqlProtocolEngineBoundaryTests
{
    private static async Task VerifySmtpNotificationDeliveryAsync(
        MySqlConnection admin, DatabaseProvider provider, string runtimeConnectionString, CancellationToken token)
    {
        using var deadline = CancellationTokenSource.CreateLinkedTokenSource(token);
        deadline.CancelAfter(TimeSpan.FromSeconds(45));
        token = deadline.Token;

        await using var inbox = new ControlledSmtpInbox(startTls: true);
        var route = new SmtpTestRoute(provider, inbox);
        using var sender = await route.BuildWorkerAsync("Full.NET.IntegrationTests.DistributedSmtpSender", runtimeConnectionString);
        await route.SeedAsync(admin, sender, seedHostQuota: false, token);

        var sending = sender.Services.GetServices<IHostedService>().OfType<NotificationDeliveryHostedProcessor>().Single();
        var (accepted, acceptedRecipient) = await route.AddDeliveryAsync(admin, token);
        var acceptedMail = inbox.ReceiveAsync("accepted", token);
        Assert.AreEqual(1, await sending.ProcessOnceAsync(token));
        var acceptedMessageId = route.VerifyMail(await acceptedMail, acceptedRecipient);

        Assert.AreEqual(1L, await CountAsync("""
            SELECT COUNT(*) FROM fn_notifications_delivery AS delivery
            JOIN fn_notifications_delivery_attempt AS attempt ON attempt.DeliveryId=delivery.Id
            WHERE delivery.Id=@Id AND delivery.StatusKey='sent' AND delivery.LeaseOwnerKey IS NULL
                AND delivery.LeaseGeneration=2 AND attempt.LeaseGeneration=2 AND attempt.ResultCategoryKey='succeeded'
                AND attempt.ProviderMessageId=@MessageId
            """, new { Id = accepted, MessageId = acceptedMessageId }));
        Assert.AreEqual(4L, await CountAsync("""
            SELECT COUNT(*) FROM fn_notifications_quota_reservation
            WHERE DeliveryId=@Id AND LeaseGeneration=2 AND StateKey='consumed'
            """, new { Id = accepted }));

        var (uncertain, uncertainRecipient) = await route.AddDeliveryAsync(admin, token);
        // 收齐 MIME 后使数据库租约到期，再断开连接模拟服务端的 DATA 确认丢失。
        var unacknowledgedMail = inbox.ReceiveAsync("ack_lost", token, beforeDataResponse: async smtpToken =>
        {
            Assert.AreEqual(1, await admin.ExecuteAsync(new CommandDefinition("""
                UPDATE fn_notifications_delivery SET LeaseExpiresAtUtc=TIMESTAMPADD(SECOND,-1,UTC_TIMESTAMP(6))
                WHERE Id=@Id AND LeaseGeneration=2 AND DispatchLeaseGeneration=2
                """, new { Id = uncertain }, cancellationToken: smtpToken)));
        });
        Assert.AreEqual(1, await sending.ProcessOnceAsync(token));
        var uncertainMessageId = route.VerifyMail(await unacknowledgedMail, uncertainRecipient);
        Assert.AreNotEqual(acceptedMessageId, uncertainMessageId);
        Assert.AreEqual(1L, await CountAsync("""
            SELECT COUNT(*) FROM fn_notifications_delivery
            WHERE Id=@Id AND StatusKey='accepted' AND LeaseGeneration=2 AND DispatchLeaseGeneration=2
                AND LeaseExpiresAtUtc <= UTC_TIMESTAMP(6)
            """, new { Id = uncertain }));
        Assert.AreEqual(0L, await CountAsync("""
            SELECT COUNT(*) FROM fn_notifications_delivery_attempt WHERE DeliveryId=@Id
            """, new { Id = uncertain }));

        using var recovery = await route.BuildWorkerAsync("Full.NET.IntegrationTests.DistributedSmtpRecovery", runtimeConnectionString);
        var recovering = recovery.Services.GetServices<IHostedService>().OfType<NotificationDeliveryHostedProcessor>().Single();
        Assert.AreEqual(1, await recovering.ProcessOnceAsync(token));
        Assert.AreEqual(0, await recovering.ProcessOnceAsync(token));
        Assert.IsFalse(inbox.HasPendingConnection, "接管后重复建立了 SMTP 会话。");
        Assert.AreEqual(1L, await CountAsync("""
            SELECT COUNT(*) FROM fn_notifications_delivery
            WHERE Id=@Id AND StatusKey='unknown' AND LeaseGeneration=3
                AND LeaseOwnerKey IS NULL AND NextAttemptAtUtc IS NULL
            """, new { Id = uncertain }));
        Assert.AreEqual(1L, await CountAsync("""
            SELECT COUNT(*) FROM fn_notifications_delivery_attempt
            WHERE DeliveryId=@Id AND LeaseGeneration=3 AND ResultCategoryKey='unknown' AND ProviderMessageId IS NULL
            """, new { Id = uncertain }));
        Assert.AreEqual(4L, await CountAsync("""
            SELECT COUNT(*) FROM fn_notifications_quota_reservation
            WHERE DeliveryId=@Id AND LeaseGeneration=2 AND StateKey='pending_reconciliation'
            """, new { Id = uncertain }));
        await VerifySmtpReconciliationAsync(admin, provider, runtimeConnectionString, accepted, uncertain, uncertainMessageId, token);
        Assert.AreEqual(0, await recovering.ProcessOnceAsync(token));
        Assert.IsFalse(inbox.HasPendingConnection, "对账后重复建立了 SMTP 会话。");

        Task<long> CountAsync(string sql, object parameters) =>
            admin.QuerySingleAsync<long>(new CommandDefinition(sql, parameters, cancellationToken: token));

    }

    private sealed class SmtpTestRoute(DatabaseProvider provider, ControlledSmtpInbox inbox)
    {
        private const string Mailbox = "distributed-worker@example.test";
        private readonly EphemeralDataProtectionProvider _dataProtection = new();
        private readonly Guid _intent = Guid.CreateVersion7();
        private readonly Guid _profileVersion = Guid.CreateVersion7();
        // 相同创建时间使分页必须通过二进制主键稳定区分两条记录。
        private readonly DateTime _created = DateTime.UtcNow;

        public Task SeedAsync(MySqlConnection admin, IHost sender, bool seedHostQuota, CancellationToken token)
        {
            var descriptor = sender.Services.GetServices<INotificationProviderAdapter>()
                .OfType<SmtpNotificationProviderAdapter>().Single().Descriptor;
            return SeedNotificationRouteAsync(admin, _intent, _profileVersion, descriptor, token,
                JsonSerializer.Serialize(inbox.Configuration), "test://distributed-smtp", seedHostQuota);
        }

        public Task<IHost> BuildWorkerAsync(string name, string runtimeConnectionString, string? manifestRoot = null) =>
            BuildNotificationWorkerAsync(provider, runtimeConnectionString, name, services =>
            {
                services.AddSingleton<IDataProtectionProvider>(_dataProtection);
                services.Replace(ServiceDescriptor.Singleton<ISmtpMailTransport>(inbox.CreateTransport()));
                services.Replace(ServiceDescriptor.Singleton<INotificationSecretResolver>(new ControlledSmtpInbox.ProtocolSecretResolver()));
                if (manifestRoot is not null)
                {
                    services.PostConfigure<FrameworkManifestMigrationOptions>(options => options.ContentRoot = manifestRoot);
                    services.PostConfigure<NotificationDeliveryWorkerOptions>(options => options.LeaseSeconds = 60);
                }
            }, smtpEnabled: true);

        public string VerifyMail(ControlledSmtpInbox.Observation observation, Guid recipient)
        {
            Assert.IsTrue(observation.Authenticated);
            var message = observation.Message;
            Assert.IsNotNull(message);
            Assert.AreEqual(Mailbox, message.To.Mailboxes.Single().Address);
            Assert.AreEqual("sender@example.test", message.From.Mailboxes.Single().Address);
            Assert.AreEqual("Distributed SMTP", message.Subject);
            StringAssert.Contains(message.TextBody, "Controlled TLS delivery");
            var messageId = MailKitSmtpTransport.CreateMessageId(
                NotificationProviderRequest.BuildDeliveryIdempotencyKey(_intent, recipient, _profileVersion));
            Assert.AreEqual(messageId, message.MessageId);
            return messageId;
        }

        public async Task<(Guid Id, Guid Recipient)> AddDeliveryAsync(MySqlConnection admin, CancellationToken token)
        {
            var id = Guid.CreateVersion7();
            var recipient = Guid.CreateVersion7();
            await admin.ExecuteAsync(new CommandDefinition("""
                INSERT INTO fn_notifications_recipient
                    (Id,IntentId,RecipientTypeKey,RecipientKey,UserId,ResolutionStatusKey,CreatedAtUtc)
                    VALUES (@Recipient,@Intent,'user',@RecipientKey,@Recipient,'resolved',UTC_TIMESTAMP(6));
                INSERT INTO fn_notifications_recipient_endpoint
                    (Id,ScopeKey,TenantScopeKey,UserId,ProviderProfileVersionId,EndpointKindKey,ProtectedValue,MaskedValue,
                     VerificationStatusKey,CreatedAtUtc)
                    VALUES (@Endpoint,'host','host',@Recipient,@ProfileVersion,'email',@ProtectedValue,'d***@example.test',
                            'verified',UTC_TIMESTAMP(6));
                INSERT INTO fn_notifications_delivery
                    (Id,IntentId,RecipientId,ChannelKey,ProviderProfileVersionId,StatusKey,CreatedAtUtc,NextAttemptAtUtc,ContentSnapshotJson)
                    VALUES (@Id,@Intent,@Recipient,'email',@ProfileVersion,'accepted',@Created,UTC_TIMESTAMP(6),
                            '{"subject":"Distributed SMTP","body":"Controlled TLS delivery"}');
                """, new { Id = id, Intent = _intent, Recipient = recipient, RecipientKey = recipient.ToString("N"),
                    Endpoint = Guid.CreateVersion7(), ProfileVersion = _profileVersion, ProtectedValue = new NotificationRecipientEndpointProtector(_dataProtection).Protect(Mailbox),
                    Created = _created },
                cancellationToken: token));
            return (id, recipient);
        }
    }

    private static async Task VerifySmtpReconciliationAsync(MySqlConnection admin, DatabaseProvider provider,
        string runtimeConnectionString, Guid acceptedId, Guid deliveryId, string messageId, CancellationToken token)
    {
        // 对账服务需要写业务审计，单独授予该账号，避免把人工操作权限带给轮询进程。
        var settings = new MySqlConnectionStringBuilder(runtimeConnectionString)
        {
            UserID = provider == DatabaseProvider.OceanBase ? "notify_reconcile@test" : "notify_reconcile",
            Password = Guid.NewGuid().ToString("N"),
        };
        await admin.ExecuteAsync(new CommandDefinition($"""
            CREATE USER 'notify_reconcile'@'%' IDENTIFIED BY '{settings.Password}';
            GRANT SELECT ON fullnet_notify.* TO 'notify_reconcile'@'%';
            GRANT UPDATE ON fullnet_notify.fn_notifications_delivery TO 'notify_reconcile'@'%';
            GRANT UPDATE ON fullnet_notify.fn_notifications_quota_counter TO 'notify_reconcile'@'%';
            GRANT UPDATE ON fullnet_notify.fn_notifications_quota_reservation TO 'notify_reconcile'@'%';
            GRANT UPDATE ON fullnet_notify.fn_notifications_subscription_grant TO 'notify_reconcile'@'%';
            GRANT INSERT ON fullnet_notify.fn_notifications_domain_audit TO 'notify_reconcile'@'%';
            """, cancellationToken: token));
        if (provider == DatabaseProvider.OceanBase)
        {
            await admin.ExecuteAsync(new CommandDefinition(
                "GRANT SELECT ON oceanbase.DBA_OB_TENANTS TO 'notify_reconcile'@'%'", cancellationToken: token));
        }

        using var host = await BuildNotificationWorkerAsync(provider, settings.ConnectionString,
            "Full.NET.IntegrationTests.DistributedSmtpReconciliation",
            services =>
            {
                services.AddSingleton<IDataProtectionProvider>(new EphemeralDataProtectionProvider());
                AddNotificationManagementQueries(services);
            });
        await using var scope = host.Services.CreateAsyncScope();
        var context = scope.ServiceProvider.GetRequiredService<ICurrentTenantContextWriter>();
        var service = scope.ServiceProvider.GetRequiredService<NotificationDeliveryService>();
        var governor = scope.ServiceProvider.GetRequiredService<NotificationQuotaGovernor>();
        var catalog = scope.ServiceProvider.GetRequiredService<INotificationProviderTypeCatalog>();
        context.SetTenant(new TenantContext(Guid.CreateVersion7(), "other", "隔离测试租户"));
        var foreign = (await service.ListAsync(1, 1, token)).Value!;
        Assert.AreEqual(0L, foreign.Total);
        Assert.HasCount(0, foreign.Items);
        Assert.HasCount(0, (await service.SummaryAsync(catalog, token)).Value!);
        Assert.IsFalse((await service.GetByIdAsync(deliveryId, token)).IsSuccess);

        await VerifyNotificationManagementAsync(admin, scope.ServiceProvider, token);
        context.SetHost();
        await VerifyQuotaLedgerAsync(scope.ServiceProvider, consumed: 3, pending: 2, token);
        var first = (await service.ListAsync(1, 1, token)).Value!;
        var second = (await service.ListAsync(2, 1, token)).Value!;
        var beyondEnd = (await service.ListAsync(int.MaxValue, 100, token)).Value!;
        Assert.AreEqual(first.Total, second.Total);
        Assert.AreEqual(first.Total, beyondEnd.Total);
        Assert.HasCount(0, beyondEnd.Items);
        var ordered = new[] { acceptedId, deliveryId }.Order().ToArray();
        Assert.AreEqual(ordered[0], first.Items.Single().Id);
        Assert.AreEqual(ordered[1], second.Items.Single().Id);
        Assert.HasCount(0, first.Items.Single().Attempts);
        Assert.HasCount(0, second.Items.Single().Attempts);
        var summary = (await service.SummaryAsync(catalog, token)).Value!;
        Assert.AreEqual(first.Total, summary.Sum(row => row.Count));
        Assert.AreEqual(1L, summary.Single(row => row.ChannelKey == "email" && row.StatusKey == "unknown").Count);
        var actor = Guid.CreateVersion7();
        var pending = await service.GetByIdAsync(deliveryId, token);
        Assert.IsTrue(pending.IsSuccess);
        var original = pending.Value!;
        var attempt = original.Attempts.Single();
        Assert.AreEqual("unknown", attempt.ResultCategoryKey);
        var retry = await service.RetryAsync(actor, deliveryId,
            new RetryNotificationDeliveryRequest(original.Revision, "pending-verification"), token);
        Assert.AreEqual(NotificationsErrorCodes.DeliveryRetryConflict, retry.Error?.Code);

        var evidence = $"smtp-receipt:{messageId}";
        var request = new ReconcileNotificationDeliveryRequest(original.Revision, "confirmed_accepted", evidence);
        var consumed = await ReadConsumedCountAsync();
        var confirmed = await service.ReconcileAsync(actor, deliveryId, request, governor, token);
        Assert.IsTrue(confirmed.IsSuccess);
        Assert.AreEqual("sent", confirmed.Value!.StatusKey);
        Assert.AreEqual(attempt.Id, confirmed.Value.Attempts.Single().Id);
        Assert.IsNull(confirmed.Value.Attempts.Single().ProviderMessageId);
        Assert.AreEqual(consumed + 4, await ReadConsumedCountAsync());
        var replay = await service.ReconcileAsync(actor, deliveryId, request, governor, token);
        Assert.AreEqual(NotificationsErrorCodes.DeliveryRetryConflict, replay.Error?.Code);
        Assert.AreEqual(consumed + 4, await ReadConsumedCountAsync());
        await VerifyQuotaLedgerAsync(scope.ServiceProvider, consumed: 4, pending: 1, token);
        var reconciled = (await service.SummaryAsync(catalog, token)).Value!.Single(row => row.ChannelKey == "email");
        Assert.AreEqual("sent", reconciled.StatusKey);
        Assert.AreEqual(2L, reconciled.Count);
        Assert.AreEqual(4L, await admin.QuerySingleAsync<long>(new CommandDefinition("""
            SELECT COUNT(*) FROM fn_notifications_quota_reservation
            WHERE DeliveryId=@Id AND LeaseGeneration=2 AND StateKey='consumed'
            """, new { Id = deliveryId }, cancellationToken: token)));
        var audit = await admin.QuerySingleAsync<string>(new CommandDefinition("""
            SELECT DetailJson FROM fn_notifications_domain_audit
            WHERE ResourceId=@Id AND ActorUserId=@Actor AND OperationKey='delivery.reconcile'
                AND ScopeKey='host' AND OutcomeKey='confirmed_accepted'
            """, new { Id = deliveryId, Actor = actor }, cancellationToken: token));
        using var detail = JsonDocument.Parse(audit);
        Assert.AreEqual(evidence, detail.RootElement.GetProperty("evidenceReference").GetString());

        Task<long> ReadConsumedCountAsync() => admin.QuerySingleAsync<long>(new CommandDefinition("""
            SELECT SUM(c.ConsumedCount) FROM fn_notifications_quota_counter c
            JOIN fn_notifications_quota_reservation r ON r.PolicyId=c.PolicyId AND r.WindowStartUtc=c.WindowStartUtc
            WHERE r.DeliveryId=@Id AND r.LeaseGeneration=2
            """, new { Id = deliveryId }, cancellationToken: token));
    }
}
