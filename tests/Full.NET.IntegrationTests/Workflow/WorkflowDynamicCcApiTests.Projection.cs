using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using Full.NET.Abstractions.Tenancy;
using Full.NET.Data.Abstractions;
using Full.NET.IntegrationTests.Api;
using Full.NET.IntegrationTests.Data;
using Full.NET.IntegrationTests.Notifications;
using Full.NET.Modules.Notifications.Contracts;
using Full.NET.Modules.Notifications.Domain;
using Full.NET.Modules.Notifications.Features.ManageRecipientEndpoints;
using Full.NET.Modules.Notifications.Features.ProjectWorkflowNotifications;
using Full.NET.Modules.Workflow.Contracts;
using Microsoft.Extensions.DependencyInjection;
using static Full.NET.IntegrationTests.Notifications.NotificationProfileBindingAssertions;

namespace Full.NET.IntegrationTests.Workflow;

public sealed partial class WorkflowDynamicCcApiTests
{
    /// <summary>跨库验证已发布渠道、抄送定位和受信事件重投。只创建投递记录，不调用外部邮件服务。</summary>
    [TestMethod]
    [DataRow(DatabaseProvider.SqlServer)]
    [DataRow(DatabaseProvider.MySql)]
    [DataRow(DatabaseProvider.PostgreSql)]
    [DataRow(DatabaseProvider.Oracle)]
    public async Task Cc_projection_uses_authorized_channels_once(DatabaseProvider provider)
    {
        using var timeout = new CancellationTokenSource(TimeSpan.FromMinutes(6));
        var token = timeout.Token;
        await using var extra = provider is DatabaseProvider.PostgreSql or DatabaseProvider.Oracle
            ? await AdditionalDatabaseFixture.StartAsync(provider, token) : null;
        var connection = extra?.ConnectionString ?? (provider == DatabaseProvider.SqlServer
            ? await SharedDatabaseFixture.CreateSqlServerDatabaseAsync() : await SharedDatabaseFixture.CreateMySqlDatabaseAsync());
        await using var factory = new FullNetApiFactory(provider, connection, settingsOverrides: new Dictionary<string, string?>
        {
            ["Notifications:Providers:Smtp:Enabled"] = "true",
            ["Notifications:SecretReferences:email.smtp:0"] = "test://smtp"
        }, configureTestServices: ConfigureTestServices);
        await factory.InitializeAsync(token, useSchemaTemplate: false);
        using var client = factory.CreateClientForHost("localhost");
        var access = await LoginAsHostAdminAsync(client, token);
        var actor = (await GetCurrentUserAsync(client, access, token)).Id;
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", access);
        await using var inbox = new ControlledSmtpInbox(false);
        var draft = await CreateProfileAsync(client, access, "workflow-mail", "email.smtp", inbox.Configuration, "test://smtp", token);
        var profile = await PublishAndEnableAsync(client, access, draft, token);
        var version = profile.LatestPublishedVersionId!.Value;
        var directory = await client.GetFromJsonAsync<JsonElement>("/api/v1/notifications/my/registration-profiles", token);
        var entry = directory.GetProperty("items").EnumerateArray().Single(row => row.GetProperty("id").GetGuid() == draft.Id);
        Assert.AreEqual(version, entry.GetProperty("latestPublishedVersionId").GetGuid());
        Assert.IsFalse(entry.TryGetProperty("nonSecretConfigJson", out _));
        const string scene = "workflow.cc.assigned";
        await CreateProducerSceneAsync(client, access, "workflow", scene, "transactional", ["inbox", "email"], token);
        await CreateAndPublishBindingAsync(client, access, "workflow-cc-mail", "workflow", scene, profile.ProfileKey, "email", token);
        await PublishWorkflowChannelAsync(client, scene, "email", "流程抄送");
        var form = await FormAsync(client, "users", [actor]);
        var definition = await PublishAsync(client, form, [
            Node("start", "start", new { nextNodeKeys = new[] { "cc" } }),
            Cc("cc", "end", new { resolverKindKey = "initiator" }), Node("end", "end", new { })]);
        var instance = (await StartResponseAsync(client, definition, "cc-projection", new { })).GetProperty("id").GetGuid();
        var url = $"/api/v1/workflow/cc/mine?instanceId={instance:D}&page=";
        var cc = (await client.GetFromJsonAsync<JsonElement>(url + "1", token)).EnumerateArray().Single();
        Assert.AreEqual(0, (await client.GetFromJsonAsync<JsonElement>(url + "2", token)).GetArrayLength());
        await using var scope = factory.Services.CreateAsyncScope();
        var services = scope.ServiceProvider;
        services.GetRequiredService<ICurrentTenantContextWriter>().SetHost();
        var endpoints = services.GetRequiredService<RecipientEndpointStore>();
        foreach (var kind in new[] { "wechat_miniprogram", "wecom", "dingtalk" })
            Assert.IsFalse((await endpoints.CreateMineAsync(actor, new(version, kind, "untrusted"), token)).IsSuccess);
        Assert.IsTrue((await endpoints.UpsertAsync(actor, version, "email", "reader@example.test",
            NotificationRecipientEndpointStatuses.Verified, token)).IsSuccess);
        var projection = services.GetRequiredService<WorkflowNotificationProjectionService>();
        var value = new WorkflowActivityListenerRequestedIntegrationEvent(instance, Guid.CreateVersion7(), "cc",
            cc.GetProperty("id").GetGuid().ToString("N"), "assigned", "notify.cc", 1, actor, "workflow", instance.ToString("D"), DateTimeOffset.UtcNow);
        for (var attempt = 0; attempt < 2; attempt++)
            await projection.ProjectAsync(null, actor, WorkflowNotificationRequestFactory.Create(Guid.CreateVersion7(), value), token);
        var deliveries = await client.GetFromJsonAsync<JsonElement>("/api/v1/notifications/deliveries", token);
        Assert.AreEqual(1, deliveries.GetProperty("items").EnumerateArray().Count(row => row.GetProperty("channelKey").GetString() == "email"));
        Assert.IsFalse(inbox.HasPendingConnection);
    }

    private static async Task PublishWorkflowChannelAsync(HttpClient client, string scene, string channel, string subject, string text = "流程 {instanceId}")
    {
        var template = await PostAsync(client, "/api/v1/notifications/templates", new
        {
            templateKey = scene + "." + channel, channelKey = channel, contentCategoryKey = "transactional",
            draftSubject = subject, draftBody = new { text },
            parameterSchema = new { schemaVersion = 1, parameters = new[]
            {
                new { name = "instanceId", typeKey = "string", required = true, maxLength = 36 },
                new { name = "businessType", typeKey = "string", required = true, maxLength = 128 },
                new { name = "businessId", typeKey = "string", required = true, maxLength = 256 }
            } }
        }, HttpStatusCode.Created);
        await PostAsync(client, $"/api/v1/notifications/templates/{template.GetProperty("id").GetGuid():D}/publish",
            new PublishNotificationTemplateRequest(template.GetProperty("version").GetInt64(), "c1"));
    }
}
