extern alias workerhost;

using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text;
using System.Text.Json;
using Full.NET.Data.Abstractions;
using Full.NET.IntegrationTests.Api;
using Full.NET.IntegrationTests.Notifications;
using Full.NET.Modules.Notifications.Contracts;
using Full.NET.Modules.Notifications.Execution;
using Full.NET.Modules.Notifications.Providers.Smtp;
using Full.NET.Modules.Notifications.Providers.DingTalk;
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
    /// <summary>验收流程驳回、钉钉卡片投放及已验签回执的补关联。</summary>
    [TestMethod]
    [DataRow(DatabaseProvider.SqlServer)]
    [DataRow(DatabaseProvider.MySql)]
    public async Task Rejected_approval_tracks_dingtalk_destination_and_receipts(DatabaseProvider provider)
    {
        var receiptVariable = "FULLNET_DINGTALK_RECEIPT_" + Guid.CreateVersion7().ToString("N");
        const string receiptSecret = "fixture-receipt-key";
        Environment.SetEnvironmentVariable(receiptVariable, receiptSecret);
        try
        {
            await VerifyDingTalkAsync(provider, receiptVariable, receiptSecret);
        }
        finally
        {
            Environment.SetEnvironmentVariable(receiptVariable, null);
        }
    }

    private static async Task VerifyDingTalkAsync(DatabaseProvider provider, string receiptVariable, string receiptSecret)
    {
        using var budget = new CancellationTokenSource(TimeSpan.FromMinutes(4));
        var token = budget.Token;
        var connection = provider == DatabaseProvider.SqlServer
            ? await SharedDatabaseFixture.CreateSqlServerDatabaseAsync()
            : await SharedDatabaseFixture.CreateMySqlDatabaseAsync();
        const string account = "workflow-owner";
        const string scene = "workflow.activity.rejected";
        const string providerType = "im.dingtalk";
        const string channel = "dingtalk";
        var protection = new EphemeralDataProtectionProvider();
        var settings = new Dictionary<string, string?>
        {
            ["Notifications:Providers:DingTalk:Enabled"] = "true",
            ["Notifications:SecretReferences:im.dingtalk:0"] = "test://dingtalk",
            ["Notifications:Providers:DingTalk:ReceiptSecretReference"] = "env://" + receiptVariable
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
        var reviewer = await factory.CreateHostIdentityAsync($"dingtalk.reviewer.{Guid.CreateVersion7():N}",
            [WorkflowPermissions.TodosRead, WorkflowPermissions.TodosReject]);
        using var handler = Client(factory, reviewer);

        var draft = await CreateProfileAsync(client, access, "workflow-dingtalk", providerType,
            new { appKey = "app-test", agentId = "1000042", cardTemplateId = "template-test", robotCode = "robot-test" }, "test://dingtalk", token);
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
        await CreateAndPublishBindingAsync(client, access, "workflow-dingtalk", "workflow", scene, profile.ProfileKey, channel, token);
        await PublishWorkflowChannelAsync(client, scene, channel, "流程已驳回");

        var form = await FormAsync(client, "members", [owner, reviewer.UserId]);
        var version = await PublishAsync(client, form, [
            Node("start", "start", new { nextNodeKeys = new[] { "review" } }),
            Node("review", "human.approval", new
            {
                nextNodeKeys = new[] { "end" },
                assigneePolicy = new { sources = new[] { new { resolverKindKey = "specified_users", userIds = new[] { reviewer.UserId } } } },
                listeners = new[] { new { listenerKey = "denied", eventKey = "rejected", actionKey = "notify.initiator.dingtalk", actionVersion = 1 } }
            }),
            Node("end", "end", new { })]);

        using var receiptClient = factory.CreateClientForHost("localhost");
        async Task<NotificationReceiptAcceptedResponse> SendReceiptAsync(string trackId, string status, string eventTime)
        {
            var body = JsonSerializer.SerializeToUtf8Bytes(new { outTrackId = trackId, userId = account, eventTime, status });
            using var request = new HttpRequestMessage(HttpMethod.Post, "/api/v1/notifications/provider-receipts/im.dingtalk");
            request.Content = new StringContent(Encoding.UTF8.GetString(body), Encoding.UTF8, "application/json");
            request.Headers.Add(DingTalkReceiptVerifier.SignatureHeaderName, DingTalkReceiptVerifier.Sign(body, receiptSecret));
            using var response = await receiptClient.SendAsync(request, token);
            Assert.AreEqual(HttpStatusCode.OK, response.StatusCode, await response.Content.ReadAsStringAsync(token));
            return (await response.Content.ReadFromJsonAsync<NotificationReceiptAcceptedResponse>(token))!;
        }

        using var protocol = new DingTalkProtocol(account);
        settings[verifiedKey] = account;
        using var worker = await IntegrationWorkerHostFactory.BuildAsync(provider, connection, settings,
            "Workflow.RejectionDingTalk", nameof(RealOutboxProcessor), configureServices: services =>
            {
                services.AddOptions<RealOutboxOptions>();
                services.AddSingleton<RealOutboxProcessor>();
            }, configureTargetServices: services =>
            {
                Configure(services);
                services.AddHttpClient(HttpDingTalkTransport.HttpClientName).ConfigurePrimaryHttpMessageHandler(() => protocol);
                services.AddHttpClient(HttpDingTalkTransport.LookupHttpClientName).ConfigurePrimaryHttpMessageHandler(() => protocol);
            });
        var pump = worker.Services.GetRequiredService<RealOutboxProcessor>();
        var observed = new HashSet<Guid>();
        foreach (var (key, state, category) in new[]
        {
            ("early-receipt", "delivered", "succeeded"),
            ("late-receipt", "sent", "succeeded"),
            ("destination-rejected", "failed", "permanent"),
            ("track-mismatch", "unknown", "unknown"),
            ("destination-mismatch", "unknown", "unknown"),
            ("missing-destination", "unknown", "unknown"),
            ("revoked", "failed", "permanent")
        })
        {
            var start = await StartResponseAsync(client, version, $"dingtalk-{key}", new { });
            var instance = start.GetProperty("id").GetGuid();
            var todo = start.GetProperty("activeTodoId").GetGuid();
            var runtime = await handler.GetFromJsonAsync<JsonElement>($"/api/v1/workflow/todos/{todo:D}/runtime", token);
            var rejection = await PostAsync(handler, $"/api/v1/workflow/todos/{todo:D}/reject", new
            {
                expectedRevision = runtime.GetProperty("revision").GetInt64(),
                expectedFormRevision = runtime.GetProperty("submissionRevision").GetInt64(),
                idempotencyKey = $"dingtalk-reject-{key}",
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
            var eventTime = DateTimeOffset.UtcNow.ToUnixTimeMilliseconds().ToString(System.Globalization.CultureInfo.InvariantCulture);
            NotificationReceiptAcceptedResponse? early = null;
            protocol.Expect(instance, key, key == "early-receipt" ? async track =>
            {
                early = await SendReceiptAsync(track, "delivered", eventTime);
                Assert.AreEqual("pending_association", early.ProcessStatusKey);
            } : null);

            await using var scope = worker.Services.CreateAsyncScope();
            var batch = scope.ServiceProvider.GetRequiredService<NotificationDeliveryBatchProcessor>();
            Assert.AreEqual(1, await batch.ProcessPendingAsync(token));
            var result = await NotificationDeliveryWorkerAssertions.GetDeliveryAsync(client, access, id, token);
            Assert.AreEqual(state, result.StatusKey, key);
            Assert.IsNull(result.NextAttemptAtUtc, key);
            var attempt = result.Attempts.Single();
            Assert.AreEqual(category, attempt.ResultCategoryKey, key);
            Assert.AreEqual(category == "succeeded" ? protocol.TrackId : null, attempt.ProviderMessageId, key);
            Assert.AreEqual(before + (key == "revoked" ? 0 : 1), protocol.SendCount, key);

            if (key == "early-receipt")
            {
                Assert.IsNotNull(early);
                var duplicate = await SendReceiptAsync(protocol.TrackId!, "delivered", eventTime);
                Assert.AreEqual("duplicate", duplicate.ProcessStatusKey);
                Assert.AreEqual(early.Id, duplicate.Id);
                var lateFailure = await SendReceiptAsync(protocol.TrackId!, "failed", (long.Parse(eventTime, System.Globalization.CultureInfo.InvariantCulture) + 1).ToString(System.Globalization.CultureInfo.InvariantCulture));
                Assert.AreEqual("ignored", lateFailure.ProcessStatusKey);
                Assert.AreEqual("delivered", (await NotificationDeliveryWorkerAssertions.GetDeliveryAsync(client, access, id, token)).StatusKey);
            }
            else if (key == "late-receipt")
            {
                var failed = await SendReceiptAsync(protocol.TrackId!, "failed", eventTime);
                Assert.AreEqual("completed", failed.ProcessStatusKey);
                Assert.AreEqual("failed", (await NotificationDeliveryWorkerAssertions.GetDeliveryAsync(client, access, id, token)).StatusKey);
            }

            var readback = await client.GetFromJsonAsync<JsonElement>($"/api/v1/workflow/instances/{instance:D}", token);
            Assert.AreEqual("rejected", readback.GetProperty("statusKey").GetString());
            Assert.AreEqual(0, await batch.ProcessPendingAsync(token));
        }
        Assert.AreEqual(1, protocol.TokenCount);
    }

    /// <summary>以本地 HTTP 响应覆盖卡片单聊协议，保留真实客户端、适配器和回执处理。</summary>
    private sealed class DingTalkProtocol(string account) : HttpMessageHandler
    {
        private Guid expectedInstance;
        private string outcome = "";
        private Func<string, Task>? beforeResponse;
        public int TokenCount { get; private set; }
        public int SendCount { get; private set; }
        public string? TrackId { get; private set; }

        public void Expect(Guid instance, string response, Func<string, Task>? before = null)
        {
            expectedInstance = instance;
            outcome = response;
            beforeResponse = before;
            TrackId = null;
        }

        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            if (request.RequestUri!.AbsolutePath == "/gettoken")
            {
                Assert.AreEqual("oapi.dingtalk.com", request.RequestUri.Host);
                Assert.AreEqual(HttpMethod.Get, request.Method);
                StringAssert.Contains(request.RequestUri.Query, "appkey=app-test");
                TokenCount++;
                return new(HttpStatusCode.OK) { Content = new StringContent("""{"errcode":0,"access_token":"fixture-token","expires_in":7200}""") };
            }
            Assert.AreEqual("api.dingtalk.com", request.RequestUri.Host);
            Assert.AreEqual("/v1.0/card/instances/createAndDeliver", request.RequestUri.AbsolutePath);
            Assert.AreEqual("fixture-token", request.Headers.GetValues("x-acs-dingtalk-access-token").Single());
            Assert.AreEqual(HttpMethod.Post, request.Method);
            var content = await request.Content!.ReadFromJsonAsync<JsonElement>(cancellationToken);
            Assert.AreEqual($"dtv1.card//IM_ROBOT.{account}", content.GetProperty("openSpaceId").GetString());
            Assert.AreEqual("template-test", content.GetProperty("cardTemplateId").GetString());
            Assert.AreEqual("robot-test", content.GetProperty("imRobotOpenDeliverModel").GetProperty("robotCode").GetString());
            StringAssert.Contains(content.GetProperty("cardData").GetProperty("cardParamMap").GetProperty("content").GetString(), expectedInstance.ToString("D"));
            var track = content.GetProperty("outTrackId").GetString();
            Assert.IsFalse(string.IsNullOrWhiteSpace(track));
            TrackId = track;
            if (beforeResponse is not null) await beforeResponse(track);
            var delivery = new
            {
                spaceType = "IM_ROBOT",
                spaceId = outcome == "destination-mismatch" ? "unexpected" : account,
                success = outcome != "destination-rejected"
            };
            SendCount++;
            return new(HttpStatusCode.OK)
            {
                Content = JsonContent.Create(new
                {
                    success = true,
                    result = new
                    {
                        outTrackId = outcome == "track-mismatch" ? track + "-other" : track,
                        deliverResults = outcome == "missing-destination" ? [] : new[] { delivery }
                    }
                })
            };
        }
    }
}
