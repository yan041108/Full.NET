extern alias workerhost;

using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using Full.NET.Data.Abstractions;
using Full.NET.IntegrationTests.Api;
using Full.NET.IntegrationTests.Data;
using Full.NET.IntegrationTests.Notifications;
using Full.NET.Modules.Notifications.Contracts;
using Full.NET.Modules.Notifications.Execution;
using Full.NET.Modules.Notifications.Providers.Smtp;
using Full.NET.Modules.Notifications.Providers.WeChatMiniProgram;
using Full.NET.Modules.Workflow.Contracts;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using static Full.NET.IntegrationTests.Notifications.NotificationProfileBindingAssertions;
using RealOutboxProcessor = workerhost::Full.NET.Host.Worker.OutboxProcessor;
using RealOutboxOptions = workerhost::Full.NET.Host.Worker.OutboxWorkerOptions;

namespace Full.NET.IntegrationTests.Workflow;

public sealed partial class WorkflowDynamicCcApiTests
{
    /// <summary>真实绑定与上报、工作流抄送以及 Worker 的一次性授权消耗。</summary>
    [TestMethod]
    [DataRow(DatabaseProvider.SqlServer)]
    [DataRow(DatabaseProvider.MySql)]
    [DataRow(DatabaseProvider.PostgreSql)]
    [DataRow(DatabaseProvider.Oracle)]
    public async Task Cc_mini_program_honors_single_use_grants_and_provider_rejection(DatabaseProvider provider)
    {
        using var budget = new CancellationTokenSource(TimeSpan.FromMinutes(4));
        var token = budget.Token;
        await using var extra = provider is DatabaseProvider.PostgreSql or DatabaseProvider.Oracle
            ? await AdditionalDatabaseFixture.StartAsync(provider, token) : null;
        var connection = extra?.ConnectionString ?? (provider == DatabaseProvider.SqlServer
            ? await SharedDatabaseFixture.CreateSqlServerDatabaseAsync()
            : await SharedDatabaseFixture.CreateMySqlDatabaseAsync());
        const string appId = "wx-workflow-test";
        const string templateId = "workflow-notification-template";
        const string openId = "workflow-openid-test";
        using var protocol = new MiniProgramProtocol(appId, templateId, openId);
        const string scene = "workflow.cc.assigned";
        const string providerType = "im.wechat_miniprogram";
        const string channel = "wechat_miniprogram";
        var protection = new EphemeralDataProtectionProvider();
        var settings = new Dictionary<string, string?>
        {
            ["Notifications:Providers:WeChatMiniProgram:Enabled"] = "true",
            ["Notifications:SecretReferences:im.wechat_miniprogram:0"] = "test://mini-program"
        };

        void Configure(IServiceCollection services)
        {
            services.AddSingleton<IDataProtectionProvider>(protection);
            services.RemoveAll<INotificationSecretResolver>();
            services.AddSingleton<INotificationSecretResolver>(new ControlledSmtpInbox.ProtocolSecretResolver());
            services.AddHttpClient(HttpWeChatMiniProgramTransport.HttpClientName).ConfigurePrimaryHttpMessageHandler(() => protocol);
            services.AddHttpClient(HttpWeChatMiniProgramTransport.LookupHttpClientName).ConfigurePrimaryHttpMessageHandler(() => protocol);
        }

        await using var factory = new FullNetApiFactory(provider, connection, settings, configureTestServices: Configure);
        await factory.InitializeAsync(token, useSchemaTemplate: false);
        using var client = factory.CreateClientForHost("localhost");
        var access = await LoginAsHostAdminAsync(client, token);
        var owner = (await GetCurrentUserAsync(client, access, token)).Id;
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", access);
        var draft = await CreateProfileAsync(client, access, "workflow-mini-program", providerType,
            new { appId, defaultTemplateId = templateId }, "test://mini-program", token);
        var profile = await PublishAndEnableAsync(client, access, draft, token);
        const string bindings = "/api/v1/notifications/wechat-miniprogram/bindings";
        var binding = await PostAsync(client, bindings + "/exchange",
            new ExchangeWeChatMiniProgramBindingRequest(profile.LatestPublishedVersionId!.Value, "fixture-login-code"));
        Assert.AreEqual(appId, binding.GetProperty("appId").GetString());
        Assert.AreEqual("verified", binding.GetProperty("verificationStatusKey").GetString());
        Assert.AreEqual(owner, binding.GetProperty("userId").GetGuid());
        Assert.IsFalse(binding.GetRawText().Contains(openId, StringComparison.Ordinal));

        Task<JsonElement> ReportAsync(string status, Guid authorization, string template = templateId) =>
            PostAsync(client, $"{bindings}/{appId}/subscriptions",
                new RecordWeChatMiniProgramSubscriptionRequest(template, status, authorization));
        await ReportAsync("accepted", Guid.CreateVersion7(), "other-template");

        await CreateProducerSceneAsync(client, access, "workflow", scene, "transactional", ["inbox", channel], token);
        await CreateAndPublishBindingAsync(client, access, "workflow-mini-program", "workflow", scene, profile.ProfileKey, channel, token);
        await PublishWorkflowChannelAsync(client, scene, channel, templateId, """{"thing1":{"value":"{businessType}"}}""");

        var form = await FormAsync(client, "members", [owner]);
        var version = await PublishAsync(client, form, [
            Node("start", "start", new { nextNodeKeys = new[] { "cc" } }),
            Cc("cc", "end", new { resolverKindKey = "initiator" }),
            Node("end", "end", new { })]);

        using var worker = await IntegrationWorkerHostFactory.BuildAsync(provider, connection, settings,
            "Workflow.CcMiniProgram", nameof(RealOutboxProcessor), configureServices: services =>
            {
                services.AddOptions<RealOutboxOptions>();
                services.AddSingleton<RealOutboxProcessor>();
            }, configureTargetServices: Configure);
        var pump = worker.Services.GetRequiredService<RealOutboxProcessor>();
        var seen = new HashSet<Guid>();
        var firstConsent = Guid.CreateVersion7();
        foreach (var (key, state, resultCategory, response) in new[]
        {
            ("other-template", "suppressed", (string?)null, (string?)null),
            ("accepted", "sent", "succeeded", """{"errcode":0,"errmsg":"ok","msgid":1234}"""),
            ("after-success", "suppressed", null, null),
            ("provider-rejected", "failed", "permanent", """{"errcode":43101}"""),
            ("after-rejection", "suppressed", null, null),
            ("no-status", "unknown", "unknown", """{"errmsg":"unknown"}"""),
            ("after-unknown", "suppressed", null, null),
            ("withdrawn", "suppressed", null, null),
            ("fresh", "sent", "succeeded", """{"errcode":0,"errmsg":"ok"}""")
        })
        {
            if (key is "accepted" or "after-success") await ReportAsync("accepted", firstConsent);
            else if (key is "provider-rejected" or "no-status" or "withdrawn" or "fresh")
                await ReportAsync("accepted", Guid.CreateVersion7());

            var start = await StartResponseAsync(client, version, $"mini-{key}", new { });
            var instance = start.GetProperty("id").GetGuid();
            Assert.AreEqual("completed", start.GetProperty("statusKey").GetString());
            for (var i = 0; i < 8 && await pump.ProcessOnceAsync(token) != 0; i++) { }

            var messages = await client.GetFromJsonAsync<JsonElement>("/api/v1/notifications/my-inbox-messages?page=1&pageSize=50", token);
            Assert.AreEqual(1, messages.GetProperty("items").EnumerateArray().Count(row =>
                row.GetProperty("sceneKey").GetString() == scene &&
                row.GetProperty("deepLink").GetProperty("resourceId").GetGuid() == instance));
            var deliveries = await client.GetFromJsonAsync<JsonElement>("/api/v1/notifications/deliveries?page=1&pageSize=50", token);
            var id = deliveries.GetProperty("items").EnumerateArray().Where(row => row.GetProperty("channelKey").GetString() == channel)
                .Select(row => row.GetProperty("id").GetGuid()).Single(id => !seen.Contains(id));
            seen.Add(id);
            if (key == "withdrawn")
                await ReportAsync("rejected", Guid.CreateVersion7());

            var count = protocol.SendCount;
            protocol.Response = response;
            await using var scope = worker.Services.CreateAsyncScope();
            var batch = scope.ServiceProvider.GetRequiredService<NotificationDeliveryBatchProcessor>();
            Assert.AreEqual(1, await batch.ProcessPendingAsync(token));
            var delivery = await NotificationDeliveryWorkerAssertions.GetDeliveryAsync(client, access, id, token);
            Assert.AreEqual(state, delivery.StatusKey, key);
            Assert.IsNull(delivery.NextAttemptAtUtc, key);
            if (resultCategory is not null) Assert.AreEqual(resultCategory, delivery.Attempts.Single().ResultCategoryKey, key);
            else Assert.AreEqual(NotificationsErrorCodes.SubscriptionNotAuthorized, delivery.SuppressionReasonCode, key);
            if (key == "accepted") Assert.AreEqual("1234", delivery.Attempts.Single().ProviderMessageId);
            Assert.AreEqual(count + (response is null ? 0 : 1), protocol.SendCount, key);
            Assert.AreEqual(0, await batch.ProcessPendingAsync(token));
        }
        Assert.AreEqual(1, protocol.ExchangeCount);
        Assert.AreEqual(1, protocol.TokenCount);
    }

    /// <summary>替换微信 HTTP 边界，保留真实绑定、授权、模板和投递逻辑。</summary>
    private sealed class MiniProgramProtocol(string appId, string templateId, string openId) : HttpMessageHandler
    {
        public int ExchangeCount { get; private set; }
        public int TokenCount { get; private set; }
        public int SendCount { get; private set; }
        public string? Response { get; set; }

        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            Assert.AreEqual("api.weixin.qq.com", request.RequestUri!.Host);
            switch (request.RequestUri.AbsolutePath)
            {
                case "/sns/jscode2session":
                    Assert.AreEqual(HttpMethod.Get, request.Method);
                    StringAssert.Contains(request.RequestUri.Query, "appid=" + appId);
                    StringAssert.Contains(request.RequestUri.Query, "js_code=fixture-login-code");
                    ExchangeCount++;
                    return new(HttpStatusCode.OK) { Content = JsonContent.Create(new { openid = openId }) };
                case "/cgi-bin/token":
                    Assert.AreEqual(HttpMethod.Get, request.Method);
                    StringAssert.Contains(request.RequestUri.Query, "appid=" + appId);
                    TokenCount++;
                    return new(HttpStatusCode.OK) { Content = new StringContent("""{"access_token":"fixture-token","expires_in":7200}""") };
                default:
                    Assert.AreEqual("/cgi-bin/message/subscribe/send", request.RequestUri.AbsolutePath);
                    Assert.AreEqual("?access_token=fixture-token", request.RequestUri.Query);
                    Assert.AreEqual(HttpMethod.Post, request.Method);
                    var payload = await request.Content!.ReadFromJsonAsync<JsonElement>(cancellationToken);
                    Assert.AreEqual(openId, payload.GetProperty("touser").GetString());
                    Assert.AreEqual(templateId, payload.GetProperty("template_id").GetString());
                    Assert.AreEqual("workflow", payload.GetProperty("data").GetProperty("thing1").GetProperty("value").GetString());
                    SendCount++;
                    Assert.IsNotNull(Response, "未授权的业务流程不能调用订阅发送接口。");
                    return new(HttpStatusCode.OK) { Content = new StringContent(Response) };
            }
        }
    }
}
