using System.Net;
using Full.NET.Modules.Notifications;
using Full.NET.Modules.Notifications.Contracts;
using Full.NET.Modules.Notifications.Domain;
using Full.NET.Modules.Notifications.Providers.AliyunSms;
using Full.NET.Modules.Notifications.Providers.DingTalk;
using Full.NET.Modules.Notifications.Providers.WeChatMiniProgram;
using Full.NET.Modules.Notifications.Providers.WeCom;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;

namespace Full.NET.UnitTests.Notifications;

/// <summary>冻结业务元数据，以及无法证明未发送的 HTTP 结果不能触发安全重试。</summary>
[TestClass]
public sealed class NotificationLifecycleTests
{
    [TestMethod]
    public void Job_failure_reference_survives_snapshot_and_rejects_empty_execution()
    {
        var link = new NotificationDeepLink("job_execution", Guid.CreateVersion7());
        var json = NotificationMessageMetadata.Freeze("[]", null, link, 1);
        Assert.AreEqual(link, NotificationMessageMetadata.Read(json).DeepLink);
        Assert.IsFalse(NotificationMessageMetadata.IsValid(link with { ResourceId = Guid.Empty }));
    }

    [TestMethod]
    public void Metadata_freezes_expiry_resource_and_preserves_route_candidates()
    {
        var expiry = DateTimeOffset.UtcNow.AddMinutes(5);
        var link = new NotificationDeepLink("workflow_todo", Guid.CreateVersion7());
        var json = NotificationMessageMetadata.Freeze("""[{"profileKey":"primary"}]""", expiry, link, 7);
        var actual = NotificationMessageMetadata.Read(json);
        Assert.AreEqual(expiry, actual.ExpiresAtUtc);
        Assert.AreEqual(link, actual.DeepLink);
        StringAssert.Contains(json, "primary");
        StringAssert.Contains(json, "\"policyVersion\":7");
        Assert.IsFalse(NotificationMessageMetadata.IsValid(new NotificationDeepLink("https://evil.test", link.ResourceId)));
        Assert.IsFalse(NotificationMessageMetadata.IsValid(link with { ResourceId = Guid.Empty }));
    }

    [TestMethod]
    [DataRow("network")]
    [DataRow("server")]
    [DataRow("malformed")]
    public async Task Ambiguous_send_response_is_unknown_for_all_http_providers(string failure)
    {
        var transport = new FailureHandler(failure);
        using var services = CreateServices(transport);
        var sms = await Assert.ThrowsExactlyAsync<AliyunSmsTransportException>(async () =>
            await services.GetRequiredService<IAliyunSmsTransport>().SendAsync(new AliyunSmsSendCommand("cn-hangzhou", "key", "secret",
                "13800138000", "sign", "SMS_TEST", "{}", "same-key"), default));
        Assert.AreEqual(AliyunSmsTransportFailureKind.Unknown, sms.FailureKind);
        var mini = await Assert.ThrowsExactlyAsync<WeChatMiniProgramTransportException>(async () =>
            await services.GetRequiredService<IWeChatMiniProgramTransport>().SendSubscribeMessageAsync("token",
                new WeChatMiniProgramSubscribeSendCommand("openid", "template", null, "{}", "same-key"), default));
        Assert.AreEqual(WeChatMiniProgramTransportFailureKind.Unknown, mini.FailureKind);
        var wecom = await Assert.ThrowsExactlyAsync<WeComTransportException>(async () =>
            await services.GetRequiredService<IWeComTransport>().SendTextAsync("token", new WeComSendTextCommand("user", 1, "body", "same-key"), default));
        Assert.AreEqual(WeComTransportFailureKind.Unknown, wecom.FailureKind);
        var ding = await Assert.ThrowsExactlyAsync<DingTalkTransportException>(async () =>
            await services.GetRequiredService<IDingTalkTransport>().CreateAndDeliverAsync("token",
                new DingTalkCreateAndDeliverCommand("template", "same-key", "space", "robot", null, new Dictionary<string, string>()), default));
        Assert.AreEqual(DingTalkTransportFailureKind.Unknown, ding.FailureKind);
        Assert.AreEqual(4, transport.Attempts, "每个提供程序只应实际发送一次。");
    }

    [TestMethod]
    public async Task WeChat_code_exchange_and_DingTalk_approval_creation_are_not_replayed()
    {
        var transport = new FailureHandler("server");
        using var services = CreateServices(transport);
        await Assert.ThrowsExactlyAsync<WeChatMiniProgramTransportException>(async () =>
            await services.GetRequiredService<IWeChatMiniProgramTransport>()
                .ExchangeJsCodeAsync("app", "secret", "single-use-code", default));
        await Assert.ThrowsExactlyAsync<DingTalkTransportException>(async () =>
            await services.GetRequiredService<IDingTalkTransport>().CreateProcessInstanceAsync("token",
                new DingTalkCreateProcessInstanceCommand("user", "process", 1, 2, "test", null, "same-key"), default));
        Assert.AreEqual(2, transport.Attempts);
    }

    [TestMethod]
    public async Task Token_and_process_lookups_keep_the_hosts_bounded_retries()
    {
        var transport = new FailureHandler("server");
        using var services = CreateServices(transport);
        await Assert.ThrowsExactlyAsync<WeChatMiniProgramTransportException>(async () =>
            await services.GetRequiredService<IWeChatMiniProgramTransport>().GetAccessTokenAsync("app", "secret", default));
        await Assert.ThrowsExactlyAsync<WeComTransportException>(async () =>
            await services.GetRequiredService<IWeComTransport>().GetAccessTokenAsync("corp", "secret", default));
        var dingTalk = services.GetRequiredService<IDingTalkTransport>();
        await Assert.ThrowsExactlyAsync<DingTalkTransportException>(async () =>
            await dingTalk.GetAccessTokenAsync("app", "secret", default));
        await Assert.ThrowsExactlyAsync<DingTalkTransportException>(async () =>
            await dingTalk.GetProcessInstanceAsync("token", "process-instance", default));
        Assert.AreEqual(12, transport.Attempts);
    }

    private static ServiceProvider CreateServices(HttpMessageHandler transport)
    {
        var services = new ServiceCollection();
        services.ConfigureHttpClientDefaults(client =>
        {
            // 对所有客户端替换网络边界，保留宿主及模块装配的韧性处理器。
            client.ConfigurePrimaryHttpMessageHandler(() => transport);
            client.AddStandardResilienceHandler(options =>
            {
                options.Retry.MaxRetryAttempts = 2;
                options.Retry.Delay = TimeSpan.Zero;
                options.Retry.UseJitter = false;
            });
        });
        var configuration = new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string, string?>
        {
            ["Notifications:Providers:AliyunSms:Enabled"] = "true",
            ["Notifications:Providers:DingTalk:Enabled"] = "true",
            ["Notifications:Providers:WeCom:Enabled"] = "true",
            ["Notifications:Providers:WeChatMiniProgram:Enabled"] = "true",
        }).Build();
        new NotificationsModule().AddBackgroundServices(services, configuration);
        return services.BuildServiceProvider();
    }

    private sealed class FailureHandler(string failure) : HttpMessageHandler
    {
        public int Attempts { get; private set; }

        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            Attempts++;
            return failure == "network" ? Task.FromException<HttpResponseMessage>(new HttpRequestException("模拟响应丢失"))
                : Task.FromResult(new HttpResponseMessage(failure == "server" ? HttpStatusCode.ServiceUnavailable : HttpStatusCode.OK)
                { Content = new StringContent("invalid-json") });
        }
    }
}
