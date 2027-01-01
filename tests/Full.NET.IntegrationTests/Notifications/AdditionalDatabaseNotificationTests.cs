using Full.NET.Data.Abstractions;
using Full.NET.IntegrationTests.Api;
using Full.NET.IntegrationTests.Data;

namespace Full.NET.IntegrationTests.Notifications;

/// <summary>使用真实投递、预留及回执数据验证控制面聚合，外部发送只到测试适配器。</summary>
[TestClass]
[DoNotParallelize]
public sealed class AdditionalDatabaseNotificationTests
{
    // 归档流程会发布公告，必须与校验唯一发布事件的投递场景隔离。
    [TestMethod]
    [DataRow(DatabaseProvider.PostgreSql)]
    [DataRow(DatabaseProvider.Oracle)]
    public async Task Host_announcement_archive_preserves_lifecycle_and_receipts(DatabaseProvider provider)
    {
        using var timeout = new CancellationTokenSource(TimeSpan.FromMinutes(6));
        var token = timeout.Token;
        await using var database = await AdditionalDatabaseFixture.StartAsync(provider, token);
        await using var factory = new FullNetApiFactory(provider, database.ConnectionString);
        await factory.InitializeAsync(token, useSchemaTemplate: false);
        await NotificationsHostAnnouncementAssertions.VerifyArchiveAsync(factory, token);
    }

    [TestMethod]
    [DataRow(DatabaseProvider.PostgreSql)]
    [DataRow(DatabaseProvider.Oracle)]
    public async Task Delivery_and_quota_governance_preserve_scope_and_counts(DatabaseProvider provider)
    {
        using var timeout = new CancellationTokenSource(TimeSpan.FromMinutes(6));
        var token = timeout.Token;
        await using var database = await AdditionalDatabaseFixture.StartAsync(provider, token);
        await using var factory = new FullNetApiFactory(provider, database.ConnectionString,
            settingsOverrides: new Dictionary<string, string?>
            {
                ["Identity:SessionLoginPolicy"] = "AllowMultiple",
                ["Notifications:Providers:Smtp:Enabled"] = "true",
                ["Notifications:Providers:AliyunSms:Enabled"] = "true",
                ["Notifications:Providers:AliyunSms:ReceiptSecretReference"] =
                    "env://FULLNET_TEST_ALIYUN_SMS_RECEIPT_SECRET",
            },
            configureTestServices: NotificationProfileBindingAssertions.ConfigureTestServices);
        await factory.InitializeAsync(token, useSchemaTemplate: false);
        await NotificationsHostAnnouncementAssertions.VerifyAsync(factory, token);
        await InboxCursorIndexRecovery.VerifyBaselineRepairAsync(provider, database.ConnectionString, token);
        await NotificationsInboxMessageAssertions.VerifyAsync(factory, token);
        await NotificationTenantInboxAssertions.VerifyAsync(factory, token);
        await NotificationTemplateIntentAssertions.VerifyAsync(factory, token);
        await NotificationProfileBindingAssertions.VerifyAsync(factory, token);
        await NotificationRecipientEndpointAssertions.VerifyAsync(factory, token);
        await NotificationDeliveryWorkerAssertions.VerifyAsync(factory, token);
        await NotificationRoutingFailoverAssertions.VerifyAsync(factory, token);
        await NotificationSendGovernanceAssertions.VerifyAsync(factory, token);
        await NotificationLifecycleAssertions.VerifySubscriptionAsync(factory, token);
        await NotificationLifecycleAssertions.VerifySendBoundaryAsync(factory, token);
    }
}
