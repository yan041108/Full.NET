extern alias workerhost;

using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using Full.NET.Data.Abstractions;
using Full.NET.IntegrationTests.Api;
using Full.NET.IntegrationTests.Notifications;
using Full.NET.Modules.Notifications.Contracts;
using Full.NET.Modules.Notifications.Execution;
using Full.NET.Modules.Notifications.Providers.Smtp;
using Full.NET.Modules.Notifications.Providers.WeCom;
using Full.NET.Modules.Workflow.Contracts;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using static Full.NET.IntegrationTests.Notifications.NotificationProfileBindingAssertions;
using RealOutboxProcessor = workerhost::Full.NET.Host.Worker.OutboxProcessor;
using RealOutboxOptions = workerhost::Full.NET.Host.Worker.OutboxWorkerOptions;

namespace Full.NET.IntegrationTests.Workflow;

public sealed partial class WorkflowDynamicCcApiTests
{
    /// <summary>真实审批驳回到企微 Worker，替换 HTTP 网络边界以复现拒绝、未知和主动撤销。</summary>
    [TestMethod]
    [DataRow(DatabaseProvider.SqlServer)]
    [DataRow(DatabaseProvider.MySql)]
    public async Task Rejected_approval_delivers_wecom_only_for_an_authorized_recipient(DatabaseProvider provider)
    {
        using var budget = new CancellationTokenSource(TimeSpan.FromMinutes(4));
        var token = budget.Token;
        var connection = provider == DatabaseProvider.SqlServer
            ? await SharedDatabaseFixture.CreateSqlServerDatabaseAsync()
            : await SharedDatabaseFixture.CreateMySqlDatabaseAsync();
        const string account = "ReviewOwner";
        const string scene = "workflow.activity.rejected";
        const string providerType = "im.wecom";
        const string channel = "wecom";
        const int agentId = 1000042;
        var protection = new EphemeralDataProtectionProvider();
        var settings = new Dictionary<string, string?>
        {
            ["Notifications:Providers:WeCom:Enabled"] = "true",
            ["Notifications:SecretReferences:im.wecom:0"] = "test://wecom"
        };

        void Configure(IServiceCollection services)
        {
            services.AddSingleton<IDataProtectionProvider>(protection);
            services.RemoveAll<INotificationSecretResolver>();
            services.AddSingleton<INotificationSecretResolver>(new ControlledSmtpInbox.ProtocolSecretResolver());
        }

        await using var factory = new FullNetApiFactory(provider, connection, settings, configureTestServices: Configure);
        await factory.InitializeAsync(token, useSchemaTemplate: false);
        using var client = factory.CreateClientForHost("localhost");
        var access = await LoginAsHostAdminAsync(client, token);
        var owner = (await GetCurrentUserAsync(client, access, token)).Id;
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", access);
        var reviewer = await factory.CreateHostIdentityAsync($"wecom.reviewer.{Guid.CreateVersion7():N}",
            [WorkflowPermissions.TodosRead, WorkflowPermissions.TodosReject]);
        using var handler = Client(factory, reviewer);

        var draft = await CreateProfileAsync(client, access, "workflow-wecom", providerType,
            new { corpId = "corp-test", agentId = agentId.ToString(System.Globalization.CultureInfo.InvariantCulture) }, "test://wecom", token);
        var profile = await PublishAndEnableAsync(client, access, draft, token);
        var profileVersion = profile.LatestPublishedVersionId!.Value;
        var verifiedKey = $"Notifications:VerifiedAccounts:host:{profileVersion:N}:{owner:N}";
        const string endpoints = "/api/v1/notifications/my-recipient-endpoints";
        await PostAsync(client, endpoints, new CreateMyRecipientEndpointRequest(profileVersion, channel, account), HttpStatusCode.BadRequest);
        factory.Services.GetRequiredService<IConfiguration>()[verifiedKey] = account;
        await PostAsync(client, endpoints, new CreateMyRecipientEndpointRequest(profileVersion, channel, "OtherAccount"), HttpStatusCode.BadRequest);
        var endpoint = await PostAsync(client, endpoints, new CreateMyRecipientEndpointRequest(profileVersion, channel, account), HttpStatusCode.Created);
        Assert.AreEqual("verified", endpoint.GetProperty("verificationStatusKey").GetString());
        await CreateProducerSceneAsync(client, access, "workflow", scene, "transactional", ["inbox", channel], token);
        await CreateAndPublishBindingAsync(client, access, "workflow-wecom", "workflow", scene, profile.ProfileKey, channel, token);
        await PublishWorkflowChannelAsync(client, scene, channel, "流程已驳回");

        var form = await FormAsync(client, "members", [owner, reviewer.UserId]);
        var version = await PublishAsync(client, form, [
            Node("start", "start", new { nextNodeKeys = new[] { "review" } }),
            Node("review", "human.approval", new
            {
                nextNodeKeys = new[] { "end" },
                assigneePolicy = new { sources = new[] { new { resolverKindKey = "specified_users", userIds = new[] { reviewer.UserId } } } },
                listeners = new[] { new { listenerKey = "denied", eventKey = "rejected", actionKey = "notify.initiator.wecom", actionVersion = 1 } }
            }),
            Node("end", "end", new { })]);

        using var protocol = new WeComProtocol(account, agentId);
        settings[verifiedKey] = account;
        using var worker = await IntegrationWorkerHostFactory.BuildAsync(provider, connection, settings,
            "Workflow.RejectionWeCom", nameof(RealOutboxProcessor), configureServices: services =>
            {
                // 测试宿主保留正式宿主的默认 HTTP 重试，只移除退避等待以复现额外发送。
                services.ConfigureHttpClientDefaults(http => http.AddStandardResilienceHandler(options =>
                {
                    options.Retry.Delay = TimeSpan.Zero;
                    options.Retry.UseJitter = false;
                }));
                services.AddOptions<RealOutboxOptions>();
                services.AddSingleton<RealOutboxProcessor>();
            }, configureTargetServices: services =>
            {
                Configure(services);
                services.AddHttpClient(HttpWeComTransport.HttpClientName).ConfigurePrimaryHttpMessageHandler(() => protocol);
                services.AddHttpClient(HttpWeComTransport.LookupHttpClientName).ConfigurePrimaryHttpMessageHandler(() => protocol);
            });
        var pump = worker.Services.GetRequiredService<RealOutboxProcessor>();
        var observed = new HashSet<Guid>();
        foreach (var (key, body, state, category) in new[]
        {
            ("ok", """{"errcode":0,"invaliduser":"","msgid":"wecom-ack"}""", "sent", "succeeded"),
            ("not-visible", """{"errcode":81013}""", "failed", "permanent"),
            ("unlicensed", """{"errcode":0,"unlicenseduser":"reviewowner","msgid":"irrelevant"}""", "failed", "permanent"),
            ("invalid-recipient", """{"errcode":0,"invaliduser":"reviewowner"}""", "failed", "permanent"),
            ("malformed", """{"errcode":"0","msgid":"irrelevant"}""", "unknown", "unknown"),
            ("http-503", "{}", "unknown", "unknown"),
            ("revoked", "", "failed", "permanent")
        })
        {
            var start = await StartResponseAsync(client, version, $"wecom-{key}", new { });
            var instance = start.GetProperty("id").GetGuid();
            var todo = start.GetProperty("activeTodoId").GetGuid();
            var runtime = await handler.GetFromJsonAsync<JsonElement>($"/api/v1/workflow/todos/{todo:D}/runtime", token);
            var rejection = await PostAsync(handler, $"/api/v1/workflow/todos/{todo:D}/reject", new
            {
                expectedRevision = runtime.GetProperty("revision").GetInt64(),
                expectedFormRevision = runtime.GetProperty("submissionRevision").GetInt64(),
                idempotencyKey = $"wecom-reject-{key}",
                fieldPatch = new { }
            });
            Assert.AreEqual("rejected", rejection.GetProperty("statusKey").GetString());
            for (var i = 0; i < 8 && await pump.ProcessOnceAsync(token) != 0; i++) { }

            var messages = await client.GetFromJsonAsync<JsonElement>("/api/v1/notifications/my-inbox-messages?page=1&pageSize=50", token);
            Assert.AreEqual(1, messages.GetProperty("items").EnumerateArray().Count(row =>
                row.GetProperty("sceneKey").GetString() == scene &&
                row.GetProperty("deepLink").GetProperty("resourceId").GetGuid() == instance));
            var deliveries = await client.GetFromJsonAsync<JsonElement>("/api/v1/notifications/deliveries?page=1&pageSize=50", token);
            var id = deliveries.GetProperty("items").EnumerateArray().Where(row => row.GetProperty("channelKey").GetString() == channel)
                .Select(row => row.GetProperty("id").GetGuid()).Single(id => !observed.Contains(id));
            observed.Add(id);

            // 在投递已经建立后撤销归属，Worker 应重新读取部署侧映射并阻止调用。
            if (key == "revoked") worker.Services.GetRequiredService<IConfiguration>()[verifiedKey] = null;
            var before = protocol.SendCount;
            protocol.Expect(instance, body, key == "http-503" ? HttpStatusCode.ServiceUnavailable : HttpStatusCode.OK);
            await using var scope = worker.Services.CreateAsyncScope();
            var batch = scope.ServiceProvider.GetRequiredService<NotificationDeliveryBatchProcessor>();
            Assert.AreEqual(1, await batch.ProcessPendingAsync(token));
            var result = await NotificationDeliveryWorkerAssertions.GetDeliveryAsync(client, access, id, token);
            Assert.AreEqual(state, result.StatusKey, key);
            Assert.IsNull(result.NextAttemptAtUtc, key);
            var attempt = result.Attempts.Single();
            Assert.AreEqual(category, attempt.ResultCategoryKey, key);
            if (key == "ok") Assert.AreEqual("wecom-ack", attempt.ProviderMessageId);
            else Assert.IsNull(attempt.ProviderMessageId);
            Assert.AreEqual(before + (key == "revoked" ? 0 : 1), protocol.SendCount, key);
            Assert.AreEqual(0, await batch.ProcessPendingAsync(token));
        }
        Assert.AreEqual(1, protocol.TokenCount);
    }

    /// <summary>只接收测试配置下的企业微信协议消息，生产适配器与序列化保持启用。</summary>
    private sealed class WeComProtocol(string account, int agentId) : HttpMessageHandler
    {
        private Guid expectedInstance;
        private string sendResponse = string.Empty;
        private HttpStatusCode sendStatus;
        public int TokenCount { get; private set; }
        public int SendCount { get; private set; }

        public void Expect(Guid instance, string body, HttpStatusCode status)
        {
            expectedInstance = instance;
            sendResponse = body;
            sendStatus = status;
        }

        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            Assert.AreEqual("qyapi.weixin.qq.com", request.RequestUri!.Host);
            if (request.RequestUri.AbsolutePath == "/cgi-bin/gettoken")
            {
                TokenCount++;
                Assert.AreEqual(HttpMethod.Get, request.Method);
                StringAssert.Contains(request.RequestUri.Query, "corpid=corp-test");
                return new(HttpStatusCode.OK) { Content = new StringContent("""{"errcode":0,"access_token":"fixture-token","expires_in":7200}""") };
            }
            Assert.AreEqual("/cgi-bin/message/send", request.RequestUri.AbsolutePath);
            Assert.AreEqual("?access_token=fixture-token", request.RequestUri.Query);
            Assert.AreEqual(HttpMethod.Post, request.Method);
            var content = await request.Content!.ReadFromJsonAsync<JsonElement>(cancellationToken);
            Assert.AreEqual(account, content.GetProperty("touser").GetString());
            Assert.AreEqual(agentId, content.GetProperty("agentid").GetInt32());
            Assert.AreEqual("text", content.GetProperty("msgtype").GetString());
            StringAssert.Contains(content.GetProperty("text").GetProperty("content").GetString(), expectedInstance.ToString("D"));
            SendCount++;
            return new(sendStatus) { Content = new StringContent(sendResponse) };
        }
    }
}
