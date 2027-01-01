using Dapper;
using Full.NET.Abstractions.Tenancy;
using Full.NET.Data.Abstractions;
using Full.NET.IntegrationTests.Notifications;
using Full.NET.Modules.Notifications.Contracts;
using Full.NET.Modules.Notifications.Execution;
using Full.NET.Modules.Notifications.Features.CreateNotificationIntents;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.Extensions.DependencyInjection;
using MySqlConnector;

namespace Full.NET.IntegrationTests.Migrations;

public sealed partial class MySqlProtocolEngineBoundaryTests
{
    private static async Task VerifyNotificationRevocationAsync(MySqlConnection admin, DatabaseProvider provider,
        string workerConnection, IServiceProvider worker, NotificationDeliveryHostedProcessor processor,
        TestNotificationProviderHarness harness, Guid intent, Guid reserved, Guid sending, Guid uncertain,
        CancellationToken token)
    {
        // 撤回与投递分用两个账号。Worker 仍然无权改写意图，也不为撤回账号授予发送锁过程权限。
        var settings = new MySqlConnectionStringBuilder(workerConnection)
        {
            UserID = provider == DatabaseProvider.OceanBase ? "notify_revoke@test" : "notify_revoke",
            Password = Guid.NewGuid().ToString("N")
        };
        await admin.ExecuteAsync(new CommandDefinition($"""
            CREATE USER 'notify_revoke'@'%' IDENTIFIED BY '{settings.Password}';
            GRANT SELECT ON fullnet_notify.* TO 'notify_revoke'@'%';
            GRANT UPDATE ON fullnet_notify.fn_notifications_intent TO 'notify_revoke'@'%';
            GRANT UPDATE ON fullnet_notify.fn_notifications_delivery TO 'notify_revoke'@'%';
            GRANT UPDATE ON fullnet_notify.fn_notifications_inbox_message TO 'notify_revoke'@'%';
            GRANT UPDATE ON fullnet_notify.fn_notifications_quota_counter TO 'notify_revoke'@'%';
            GRANT UPDATE ON fullnet_notify.fn_notifications_quota_reservation TO 'notify_revoke'@'%';
            GRANT UPDATE ON fullnet_notify.fn_notifications_subscription_grant TO 'notify_revoke'@'%';
            GRANT INSERT ON fullnet_notify.fn_notifications_domain_audit TO 'notify_revoke'@'%';
            """, cancellationToken: token));
        if (provider == DatabaseProvider.OceanBase)
            await admin.ExecuteAsync(new CommandDefinition(
                "GRANT SELECT ON oceanbase.DBA_OB_TENANTS TO 'notify_revoke'@'%'", cancellationToken: token));

        using var host = await BuildNotificationWorkerAsync(provider, settings.ConnectionString,
            "Full.NET.IntegrationTests.DistributedNotificationRevocation", services =>
            {
                services.AddSingleton<IDataProtectionProvider>(new EphemeralDataProtectionProvider());
                services.AddScoped<NotificationLifecycleService>();
            });
        await using var scope = host.Services.CreateAsyncScope();
        var context = scope.ServiceProvider.GetRequiredService<ICurrentTenantContextWriter>();
        var lifecycle = scope.ServiceProvider.GetRequiredService<NotificationLifecycleService>();
        var actor = Guid.CreateVersion7();
        var revision = await admin.QuerySingleAsync<long>(new CommandDefinition(
            "SELECT Revision FROM fn_notifications_intent WHERE Id=@Id", new { Id = intent }, cancellationToken: token));
        var request = new RevokeNotificationIntentRequest(revision, "cancel-during-dispatch");
        context.SetTenant(new TenantContext(Guid.CreateVersion7(), "other", "隔离测试租户"));
        Assert.AreEqual(NotificationsErrorCodes.IntentNotFound,
            (await lifecycle.RevokeAsync(actor, intent, request, token)).Error?.Code);
        context.SetHost();
        Assert.AreEqual(NotificationsErrorCodes.DeliveryRetryConflict,
            (await lifecycle.RevokeAsync(actor, intent, request with { Revision = revision + 1 }, token)).Error?.Code);

        // 一条已领租约且完成四维预留，尚未进入外发。另一条在适配器返回前发起撤回。
        Assert.AreEqual(1, await admin.ExecuteAsync(new CommandDefinition("""
            UPDATE fn_notifications_delivery
            SET LeaseGeneration=2, LeaseOwnerKey='reserved-before-revoke',
                LeaseExpiresAtUtc=TIMESTAMPADD(MINUTE,5,UTC_TIMESTAMP(6))
            WHERE Id=@Id AND LeaseOwnerKey IS NULL AND StatusKey='accepted'
            """, new { Id = reserved }, cancellationToken: token)));
        await using var lease = worker.CreateAsyncScope();
        var governor = lease.ServiceProvider.GetRequiredService<NotificationQuotaGovernor>();
        const string providerType = TestNotificationProvider.ProviderTypeKeyValue;
        var reservation = await governor.ReserveAsync(reserved, 2, "host", providerType,
            $"tests.distributed.{providerType}", $"delivery.{providerType}", token);
        Assert.IsTrue(reservation.IsReserved);

        var entered = new TaskCompletionSource<Guid>(TaskCreationOptions.RunContinuationsAsynchronously);
        var resume = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        harness.OnSendAsync = (delivery, ct) =>
        {
            entered.TrySetResult(delivery.DeliveryId);
            return resume.Task.WaitAsync(TimeSpan.FromSeconds(20), ct);
        };
        var dispatch = processor.ProcessOnceAsync(token);
        int processed;
        try
        {
            Assert.AreEqual(sending, await entered.Task.WaitAsync(TimeSpan.FromSeconds(15), token));
            var result = await lifecycle.RevokeAsync(actor, intent, request, token);
            Assert.IsTrue(result.IsSuccess, result.Error?.Code);
            // 原批次 65 条中 2 条已成功，剩下 63 条均可阻止。外发记录还包括未决和正在发送的各一条。
            Assert.AreEqual(new NotificationRevocationResponse(63, 4, 0), result.Value);
            Assert.AreEqual(NotificationsErrorCodes.IntentNotFound,
                (await lifecycle.RevokeAsync(actor, intent, request, token)).Error?.Code);
        }
        finally
        {
            resume.TrySetResult();
            harness.OnSendAsync = null;
            processed = await dispatch;
        }
        Assert.AreEqual(1, processed);
        Assert.AreEqual(0, await processor.ProcessOnceAsync(token));
        Assert.AreEqual(4, harness.SendCount);
        Assert.AreEqual(63L, await CountAsync("""
            SELECT COUNT(*) FROM fn_notifications_delivery WHERE IntentId=@Id AND StatusKey='suppressed'
              AND SuppressionReasonCode='notifications.intent_revoked' AND LeaseOwnerKey IS NULL AND NextAttemptAtUtc IS NULL
            """, intent));
        Assert.AreEqual(4L, await CountAsync("""
            SELECT COUNT(*) FROM fn_notifications_quota_reservation r
            JOIN fn_notifications_quota_counter c ON c.PolicyId=r.PolicyId AND c.WindowStartUtc=r.WindowStartUtc
            WHERE r.DeliveryId=@Id AND r.StateKey='released' AND c.ReleasedCount=1
            """, reserved));
        Assert.AreEqual(4L, await CountAsync("""
            SELECT COUNT(*) FROM fn_notifications_quota_reservation
            WHERE DeliveryId=@Id AND StateKey='pending_reconciliation'
            """, uncertain));
        Assert.AreEqual(1L, await CountAsync("""
            SELECT COUNT(*) FROM fn_notifications_domain_audit
            WHERE ResourceId=@Id AND OperationKey='intent.revoke' AND OutcomeKey='partially_stopped'
            """, intent));

        Task<long> CountAsync(string sql, Guid id) => admin.QuerySingleAsync<long>(
            new CommandDefinition(sql, new { Id = id }, cancellationToken: token));
    }
}
