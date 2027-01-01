using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using Full.NET.Data.Abstractions;
using Full.NET.IntegrationTests.Api;
using Full.NET.IntegrationTests.Data;
using Full.NET.IntegrationTests.Migrations;
using static Full.NET.IntegrationTests.Notifications.NotificationProfileBindingAssertions;

namespace Full.NET.IntegrationTests.Workflow;

public sealed partial class WorkflowDynamicCcApiTests
{
    /// <summary>后续改值和第二次抄送不能改写第一次可见范围，读取详情不隐式标记已读。</summary>
    [TestMethod]
    [DataRow(DatabaseProvider.SqlServer)]
    [DataRow(DatabaseProvider.MySql)]
    [DataRow(DatabaseProvider.PostgreSql)]
    [DataRow(DatabaseProvider.Oracle)]
    public async Task Cc_visibility_is_frozen_at_first_delivery(DatabaseProvider provider)
    {
        using var timeout = new CancellationTokenSource(TimeSpan.FromMinutes(6));
        var token = timeout.Token;
        await using var extra = provider is DatabaseProvider.PostgreSql or DatabaseProvider.Oracle
            ? await AdditionalDatabaseFixture.StartAsync(provider, token) : null;
        var connection = extra?.ConnectionString ?? (provider == DatabaseProvider.SqlServer
            ? await SharedDatabaseFixture.CreateSqlServerDatabaseAsync() : await SharedDatabaseFixture.CreateMySqlDatabaseAsync());
        await using var factory = new FullNetApiFactory(provider, connection);
        await factory.InitializeAsync(token, useSchemaTemplate: false);
        using var client = factory.CreateClientForHost("localhost");
        var access = await LoginAsHostAdminAsync(client, token);
        var actor = (await GetCurrentUserAsync(client, access, token)).Id;
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", access);
        var created = await PostAsync(client, "/api/v1/workflow/forms", new {
            formKey = "cc.visible." + Guid.NewGuid().ToString("N"), draft = new { schemaVersion = 1, adapterVersion = 1,
                sections = new[] { new { sectionKey = "main", fields = new[] {
                    new { fieldKey = "subject", fieldTypeKey = "text", required = false, constraints = new { } },
                    new { fieldKey = "privateNote", fieldTypeKey = "text", required = true, constraints = new { } }
                } } } } }, HttpStatusCode.Created);
        var form = (await PostAsync(client, $"/api/v1/workflow/forms/{created.GetProperty("id").GetGuid():D}/publish", new { expectedRevision = 1 })).GetProperty("id").GetGuid();
        var definition = await PublishAsync(client, form, [
            Node("start", "start", new { nextNodeKeys = new[] { "first" } }),
            Node("first", "notify.cc", new { nextNodeKeys = new[] { "change" }, recipientUserIds = new[] { actor },
                fieldPolicies = new { subject = "readOnly" } }),
            Node("change", "data.modify", new { nextNodeKeys = new[] { "second" }, fieldPolicies = new { subject = "editable" },
                mutationPolicy = new { assignments = new[] { new { fieldKey = "subject", value = "after" } } } }),
            Node("second", "notify.cc", new { nextNodeKeys = new[] { "end" }, fieldPolicies = new { privateNote = "readOnly" },
                recipientPolicy = new { sources = new[] { new { resolverKindKey = "initiator" } } } }),
            Node("end", "end", new { })]);
        var instance = (await StartResponseAsync(client, definition, "cc-visibility", new { subject = "before", privateNote = "confidential" })).GetProperty("id").GetGuid();
        await DrainAsync(factory);
        var finished = await client.GetFromJsonAsync<JsonElement>($"/api/v1/workflow/instances/{instance:D}", token);
        Assert.AreEqual("completed", finished.GetProperty("statusKey").GetString());
        var logs = await client.GetFromJsonAsync<JsonElement>($"/api/v1/workflow/instances/{instance:D}/execution-logs", token);
        Assert.AreEqual(2, logs.EnumerateArray().Count(log => log.GetProperty("transitionKey").GetString() == "node.notify.cc"));
        var list = $"/api/v1/workflow/cc/mine?instanceId={instance:D}";
        var cc = (await client.GetFromJsonAsync<JsonElement>(list, token)).EnumerateArray().Single();
        Assert.AreEqual("first", cc.GetProperty("nodeKey").GetString());
        Assert.IsFalse(cc.TryGetProperty("fields", out _));
        var id = cc.GetProperty("id").GetGuid();
        using var response = await client.GetAsync($"/api/v1/workflow/cc/{id:D}", token);
        Assert.AreEqual(HttpStatusCode.OK, response.StatusCode, await response.Content.ReadAsStringAsync(token));
        Assert.IsTrue(response.Headers.CacheControl?.NoStore);
        var detail = await response.Content.ReadFromJsonAsync<JsonElement>(token);
        Assert.AreEqual(id, detail.GetProperty("id").GetGuid());
        Assert.AreEqual(instance, detail.GetProperty("instanceId").GetGuid());
        Assert.AreEqual(cc.GetProperty("stepId").GetGuid(), detail.GetProperty("stepId").GetGuid());
        var field = detail.GetProperty("fields").EnumerateArray().Single();
        Assert.AreEqual("subject", field.GetProperty("fieldKey").GetString());
        Assert.AreEqual("before", field.GetProperty("value").GetString());
        Assert.IsFalse(detail.GetRawText().Contains("confidential", StringComparison.Ordinal));
        Assert.AreEqual(JsonValueKind.Null, (await client.GetFromJsonAsync<JsonElement>(list, token))[0].GetProperty("readAtUtc").ValueKind);
    }
}
