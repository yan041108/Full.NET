extern alias workerhost;

using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text;
using System.Text.Json;
using Full.NET.Data.Abstractions;
using Full.NET.IntegrationTests.Api;
using Full.NET.IntegrationTests.Data;
using Full.NET.IntegrationTests.Notifications;
using Full.NET.Modules.Notifications.Contracts;
using Full.NET.Modules.Notifications.Execution;
using Full.NET.Modules.Notifications.Providers.Smtp;
using Full.NET.Modules.Notifications.Providers.AliyunSms;
using Full.NET.Modules.Workflow.Contracts;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.AspNetCore.WebUtilities;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using static Full.NET.IntegrationTests.Notifications.NotificationProfileBindingAssertions;
using RealOutboxProcessor = workerhost::Full.NET.Host.Worker.OutboxProcessor;
using RealOutboxOptions = workerhost::Full.NET.Host.Worker.OutboxWorkerOptions;

namespace Full.NET.IntegrationTests.Workflow;

public sealed partial class WorkflowDynamicCcApiTests
{
    /// <summary>验收工作流抄送、短信收件验证和送达回执。</summary>
    [TestMethod]
    [DataRow(DatabaseProvider.SqlServer)]
    [DataRow(DatabaseProvider.MySql)]
    [DataRow(DatabaseProvider.PostgreSql)]
    [DataRow(DatabaseProvider.Oracle)]
    public async Task Cc_delivers_verified_sms_and_applies_explicit_receipts(DatabaseProvider provider)
    {
        var receiptVariable = "FULLNET_WORKFLOW_SMS_RECEIPT_" + Guid.CreateVersion7().ToString("N");
        const string receiptSecret = "fixture-receipt-key";
        Environment.SetEnvironmentVariable(receiptVariable, receiptSecret);
        try
        {
            await VerifyAliyunSmsAsync(provider, receiptVariable, receiptSecret);
        }
        finally
        {
            Environment.SetEnvironmentVariable(receiptVariable, null);
        }
    }

    private static async Task VerifyAliyunSmsAsync(DatabaseProvider provider, string receiptVariable, string receiptSecret)
    {
        using var budget = new CancellationTokenSource(TimeSpan.FromMinutes(4));
        var token = budget.Token;
        await using var extra = provider is DatabaseProvider.PostgreSql or DatabaseProvider.Oracle
            ? await AdditionalDatabaseFixture.StartAsync(provider, token) : null;
        var connection = extra?.ConnectionString ?? (provider == DatabaseProvider.SqlServer
            ? await SharedDatabaseFixture.CreateSqlServerDatabaseAsync()
            : await SharedDatabaseFixture.CreateMySqlDatabaseAsync());
        const string phone = "13800138000";
        const string verificationCode = "SMS_VERIFY_TEST";
        const string workflowCode = "SMS_WORKFLOW_TEST";
        using var protocol = new SmsProtocol(phone, verificationCode, workflowCode);
        const string scene = "workflow.cc.assigned";
        const string providerType = "sms.aliyun";
        const string channel = "sms";
        var protection = new EphemeralDataProtectionProvider();
        var settings = new Dictionary<string, string?>
        {
            ["Notifications:Providers:AliyunSms:Enabled"] = "true",
            ["Notifications:SecretReferences:sms.aliyun:0"] = "test://sms",
            ["Notifications:Providers:AliyunSms:ReceiptSecretReference"] = "env://" + receiptVariable
        };

        void Configure(IServiceCollection services)
        {
            services.AddSingleton<IDataProtectionProvider>(protection);
            services.RemoveAll<INotificationSecretResolver>();
            services.AddSingleton<INotificationSecretResolver>(new ControlledSmtpInbox.ProtocolSecretResolver());
            services.AddHttpClient(HttpAliyunSmsTransport.HttpClientName).ConfigurePrimaryHttpMessageHandler(() => protocol);
        }

        await using var factory = new FullNetApiFactory(provider, connection, settings, configureTestServices: Configure);
        await factory.InitializeAsync(token, useSchemaTemplate: false);
        using var client = factory.CreateClientForHost("localhost");
        var access = await LoginAsHostAdminAsync(client, token);
        var owner = (await GetCurrentUserAsync(client, access, token)).Id;
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", access);
        var other = await factory.CreateHostIdentityAsync($"sms-other.{Guid.CreateVersion7():N}",
            [NotificationPlatformPermissions.PreferencesUpdate]);
        using var otherClient = Client(factory, other);
        var draft = await CreateProfileAsync(client, access, "workflow-sms", providerType,
            new { regionId = "cn-hangzhou", signName = "fixture", accessKeyId = "access-test", verificationTemplateCode = verificationCode },
            "test://sms", token);
        var profile = await PublishAndEnableAsync(client, access, draft, token);
        const string endpoints = "/api/v1/notifications/my-recipient-endpoints";
        var pending = await PostAsync(client, endpoints, new CreateMyRecipientEndpointRequest(profile.LatestPublishedVersionId!.Value, channel, phone),
            HttpStatusCode.Created);
        Assert.AreEqual("pending", pending.GetProperty("verificationStatusKey").GetString());
        var endpoint = $"{endpoints}/{pending.GetProperty("id").GetGuid():D}";
        await CreateProducerSceneAsync(client, access, "workflow", scene, "transactional", ["inbox", channel], token);
        await CreateAndPublishBindingAsync(client, access, "workflow-cc-sms", "workflow", scene, profile.ProfileKey, channel, token);
        await PublishWorkflowChannelAsync(client, scene, channel, workflowCode, """{"instance":"{instanceId}"}""");

        var form = await FormAsync(client, "members", [owner]);
        var version = await PublishAsync(client, form, [
            Node("start", "start", new { nextNodeKeys = new[] { "cc" } }),
            Cc("cc", "end", new { resolverKindKey = "initiator" }),
            Node("end", "end", new { })]);

        using var receiptClient = factory.CreateClientForHost("localhost");
        async Task<NotificationReceiptAcceptedResponse?> ReceiveAsync(object result, HttpStatusCode expectedStatus)
        {
            var body = JsonSerializer.SerializeToUtf8Bytes(new[] { result });
            using var request = new HttpRequestMessage(HttpMethod.Post, "/api/v1/notifications/provider-receipts/sms.aliyun");
            request.Content = new StringContent(Encoding.UTF8.GetString(body), Encoding.UTF8, "application/json");
            request.Headers.Add(AliyunSmsReceiptVerifier.SignatureHeaderName, AliyunSmsReceiptVerifier.Sign(body, receiptSecret));
            using var response = await receiptClient.SendAsync(request, token);
            Assert.AreEqual(expectedStatus, response.StatusCode, await response.Content.ReadAsStringAsync(token));
            return response.IsSuccessStatusCode ? await response.Content.ReadFromJsonAsync<NotificationReceiptAcceptedResponse>(token) : null;
        }

        using var worker = await IntegrationWorkerHostFactory.BuildAsync(provider, connection, settings,
            "Workflow.CcSms", nameof(RealOutboxProcessor), configureServices: services =>
            {
                services.AddOptions<RealOutboxOptions>();
                services.AddSingleton<RealOutboxProcessor>();
            }, configureTargetServices: Configure);
        var pump = worker.Services.GetRequiredService<RealOutboxProcessor>();
        var seen = new HashSet<Guid>();
        foreach (var (key, state, category, response) in new[]
        {
            ("pending-endpoint", "failed", "permanent", ""),
            ("accepted", "sent", "succeeded", """{"Code":"OK","BizId":"workflow-biz-id"}"""),
            ("number-rejected", "failed", "permanent", """{"Code":"isv.MOBILE_NUMBER_ILLEGAL"}"""),
            ("missing-status", "unknown", "unknown", """{"BizId":"unconfirmed"}"""),
            ("missing-biz-id", "unknown", "unknown", """{"Code":"OK"}"""),
            ("deleted-endpoint", "failed", "permanent", "")
        })
        {
            var start = await StartResponseAsync(client, version, $"sms-{key}", new { });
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
            if (key == "deleted-endpoint")
            {
                using var denied = await otherClient.DeleteAsync(endpoint, token);
                Assert.AreEqual(HttpStatusCode.NotFound, denied.StatusCode);
                using var removed = await client.DeleteAsync(endpoint, token);
                Assert.AreEqual(HttpStatusCode.NoContent, removed.StatusCode, await removed.Content.ReadAsStringAsync(token));
                using var repeated = await client.DeleteAsync(endpoint, token);
                Assert.AreEqual(HttpStatusCode.NotFound, repeated.StatusCode);
                await PostAsync(client, endpoint + "/verification/verify", new VerifyRecipientEndpointCodeRequest(protocol.Code!),
                    HttpStatusCode.NotFound);
            }

            var count = protocol.WorkflowSendCount;
            protocol.Expect(instance, response);
            await using var scope = worker.Services.CreateAsyncScope();
            var batch = scope.ServiceProvider.GetRequiredService<NotificationDeliveryBatchProcessor>();
            Assert.AreEqual(1, await batch.ProcessPendingAsync(token));
            var result = await NotificationDeliveryWorkerAssertions.GetDeliveryAsync(client, access, id, token);
            Assert.AreEqual(state, result.StatusKey, key);
            Assert.IsNull(result.NextAttemptAtUtc, key);
            var attempt = result.Attempts.Single();
            Assert.AreEqual(category, attempt.ResultCategoryKey, key);
            Assert.AreEqual(category == "succeeded" ? "workflow-biz-id" : null, attempt.ProviderMessageId, key);
            Assert.AreEqual(count + (response.Length == 0 ? 0 : 1), protocol.WorkflowSendCount, key);
            Assert.AreEqual(0, await batch.ProcessPendingAsync(token));

            if (key == "pending-endpoint")
            {
                await PostAsync(client, endpoint + "/verification/send", new { });
                Assert.IsFalse(string.IsNullOrWhiteSpace(protocol.Code));
                var verified = await PostAsync(client, endpoint + "/verification/verify", new VerifyRecipientEndpointCodeRequest(protocol.Code));
                Assert.AreEqual("verified", verified.GetProperty("verificationStatusKey").GetString());
            }
            else if (key == "accepted")
            {
                var report = new { biz_id = attempt.ProviderMessageId, phone_number = phone, report_time = "2026-12-28 08:00:00", err_code = "DELIVRD" };
                await ReceiveAsync(report, HttpStatusCode.BadRequest);
                Assert.AreEqual("sent", (await NotificationDeliveryWorkerAssertions.GetDeliveryAsync(client, access, id, token)).StatusKey);
                var success = new { report.biz_id, report.phone_number, report.report_time, report.err_code, success = true };
                var applied = await ReceiveAsync(success, HttpStatusCode.OK);
                var duplicate = await ReceiveAsync(success, HttpStatusCode.OK);
                Assert.AreEqual("completed", applied!.ProcessStatusKey);
                Assert.AreEqual("duplicate", duplicate!.ProcessStatusKey);
                Assert.AreEqual(applied.Id, duplicate.Id);
                var delivered = await NotificationDeliveryWorkerAssertions.GetDeliveryAsync(client, access, id, token);
                Assert.AreEqual("delivered", delivered.StatusKey);
                Assert.HasCount(1, delivered.Receipts);
            }
        }

        var registered = await PostAsync(client, endpoints, new CreateMyRecipientEndpointRequest(profile.LatestPublishedVersionId!.Value, channel, phone),
            HttpStatusCode.Created);
        Assert.AreEqual("pending", registered.GetProperty("verificationStatusKey").GetString());
        Assert.AreNotEqual(pending.GetProperty("id").GetGuid(), registered.GetProperty("id").GetGuid());
    }

    /// <summary>在 HTTP 边界捕获验证码和厂商模板参数，保留真实验证与业务投递流程。</summary>
    private sealed class SmsProtocol(string phone, string verificationTemplate, string workflowTemplate) : HttpMessageHandler
    {
        private Guid expectedInstance;
        private string reply = "";
        public string? Code { get; private set; }
        public int WorkflowSendCount { get; private set; }

        public void Expect(Guid instance, string response)
        {
            expectedInstance = instance;
            reply = response;
        }

        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            Assert.AreEqual("dysmsapi.aliyuncs.com", request.RequestUri!.Host);
            Assert.AreEqual(HttpMethod.Post, request.Method);
            var form = QueryHelpers.ParseQuery(await request.Content!.ReadAsStringAsync(cancellationToken));
            Assert.AreEqual("SendSms", form["Action"].ToString());
            Assert.AreEqual(phone, form["PhoneNumbers"].ToString());
            Assert.AreEqual("fixture", form["SignName"].ToString());
            using var parameters = JsonDocument.Parse(form["TemplateParam"].ToString());
            if (form["TemplateCode"] == verificationTemplate)
            {
                Code = parameters.RootElement.GetProperty("code").GetString();
                return new(HttpStatusCode.OK) { Content = new StringContent("""{"Code":"OK","BizId":"verification-id"}""") };
            }

            Assert.AreEqual(workflowTemplate, form["TemplateCode"].ToString());
            Assert.AreEqual(expectedInstance.ToString("D"), parameters.RootElement.GetProperty("instance").GetString());
            WorkflowSendCount++;
            return new(HttpStatusCode.OK) { Content = new StringContent(reply) };
        }
    }
}
