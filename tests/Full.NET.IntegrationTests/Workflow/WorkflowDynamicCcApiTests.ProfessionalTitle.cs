using System.Net;
using Full.NET.Modules.Tenancy.Contracts;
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
    /// <summary>通过任职维护职称，按发布序列判断，次要岗位、未设置、清除及未列出的职称不命中。</summary>
    [TestMethod]
    [DataRow(DatabaseProvider.SqlServer)]
    [DataRow(DatabaseProvider.MySql)]
    [DataRow(DatabaseProvider.PostgreSql)]
    [DataRow(DatabaseProvider.Oracle)]
    public async Task Professional_title_routes_by_primary_assignment(DatabaseProvider provider)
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
        client.DefaultRequestHeaders.Authorization = new("Bearer", access);
        var tenants = await client.GetFromJsonAsync<TenantContextSummary[]>("/api/v1/tenancy/available", token);
        var tenant = tenants!.Single(item => item.Identifier == "acme");
        client.DefaultRequestHeaders.Authorization = new("Bearer", await IntegrationTestTenantContextHelper.SwitchToTenantAsync(client, access, tenant.Id));
        var form = await FormAsync(client, "requester", [actor]);
        const string assignments = "/api/v1/organization/user-positions";
        async Task<JsonElement> AssignAsync(string code, bool primary, string? title)
        {
            var position = await PostAsync(client, "/api/v1/organization/positions", new { code, name = code, displayOrder = 1 }, HttpStatusCode.Created);
            return await PostAsync(client, assignments, new { userId = actor, positionId = position.GetProperty("id").GetGuid(),
                isPrimary = primary, professionalTitle = title }, HttpStatusCode.Created);
        }
        var version = await PublishAsync(client, form, [
            Node("start", "start", new { nextNodeKeys = new[] { "gate" } }),
            Node("gate", "gateway.exclusive", new { nextNodeKeys = new[] { "inside", "outside" }, defaultNextNodeKey = "outside",
                branches = new[] { new { branchKey = "title", nextNodeKey = "inside", condition = new { @operator = "between",
                    initiatorTitle = new { titles = new[] { "助理工程师", "工程师", "高级工程师" }, boundary = "助理工程师",
                        upper = "高级工程师", includeLower = false, includeUpper = false } } } } }),
            Cc("inside", "end", new { resolverKindKey = "initiator" }),
            Cc("outside", "end", new { resolverKindKey = "initiator" }), Node("end", "end", new { })]);
        async Task CheckAsync(string key, string expected)
        {
            var id = (await StartResponseAsync(client, version, key, new { requester = actor.ToString("D") })).GetProperty("id").GetGuid();
            await DrainAsync(factory);
            var list = await client.GetFromJsonAsync<JsonElement>($"/api/v1/workflow/cc/mine?instanceId={id:D}", token);
            Assert.AreEqual(expected, list.EnumerateArray().Single().GetProperty("nodeKey").GetString());
        }
        var extraPosition = await AssignAsync("title-extra", false, "工程师");
        Assert.AreEqual("工程师", extraPosition.GetProperty("professionalTitle").GetString());
        await CheckAsync("title-no-primary", "outside");
        var primary = await AssignAsync("title-primary", true, null);
        var assignmentId = primary.GetProperty("id").GetGuid();
        var initial = primary.GetProperty("version").GetInt32();
        var revision = initial;
        async Task ChangeAsync(string? title, string? expected)
        {
            using var response = await client.PutAsJsonAsync($"{assignments}/{assignmentId:D}",
                new { isPrimary = true, version = revision, professionalTitle = title }, token);
            Assert.AreEqual(HttpStatusCode.OK, response.StatusCode, await response.Content.ReadAsStringAsync(token));
            var updated = await response.Content.ReadFromJsonAsync<JsonElement>(token);
            if (expected is null) Assert.IsTrue(!updated.TryGetProperty("professionalTitle", out var item) || item.ValueKind == JsonValueKind.Null);
            else Assert.AreEqual(expected, updated.GetProperty("professionalTitle").GetString());
            revision = updated.GetProperty("version").GetInt32();
        }
        await CheckAsync("title-blank", "outside");
        using (var invalid = await client.PutAsJsonAsync($"{assignments}/{assignmentId:D}",
            new { isPrimary = true, version = revision, professionalTitle = new string('a', 33) }, token))
            Assert.AreEqual(HttpStatusCode.BadRequest, invalid.StatusCode);
        await ChangeAsync("工程师", "工程师");
        using (var stale = await client.PutAsJsonAsync($"{assignments}/{assignmentId:D}",
            new { isPrimary = false, version = initial, professionalTitle = "高级工程师" }, token))
            Assert.AreEqual(HttpStatusCode.Conflict, stale.StatusCode);
        await ChangeAsync(null, "工程师");
        var list = await client.GetFromJsonAsync<JsonElement>($"{assignments}?userId={actor:D}", token);
        Assert.AreEqual("工程师", list.GetProperty("items").EnumerateArray().Single(row =>
            row.GetProperty("id").GetGuid() == assignmentId).GetProperty("professionalTitle").GetString());
        await CheckAsync("title-matched", "inside");
        await ChangeAsync("高级工程师", "高级工程师");
        await CheckAsync("title-open-bound", "outside");
        await ChangeAsync("讲师", "讲师");
        await CheckAsync("title-unlisted", "outside");
        await ChangeAsync("", null);
        await CheckAsync("title-cleared", "outside");
    }
}
