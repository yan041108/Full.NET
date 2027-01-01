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
    /// <summary>按真实主岗位判断职级，未配置不命中，展示顺序与职级高低独立。</summary>
    [TestMethod]
    [DataRow(DatabaseProvider.SqlServer)]
    [DataRow(DatabaseProvider.MySql)]
    [DataRow(DatabaseProvider.PostgreSql)]
    [DataRow(DatabaseProvider.Oracle)]
    public async Task Position_level_routes_by_primary_position(DatabaseProvider provider)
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
        async Task<Guid> LevelAsync(string code, int order) => (await PostAsync(client, "/api/v1/organization/position-levels",
            new { code, name = code, displayOrder = order }, HttpStatusCode.Created)).GetProperty("id").GetGuid();
        var low = await LevelAsync("gate-low", 90);
        var medium = await LevelAsync("gate-mid", 5);
        var high = await LevelAsync("gate-high", 40);
        object[] Nodes(Guid upper) => [
            Node("start", "start", new { nextNodeKeys = new[] { "gate" } }),
            Node("gate", "gateway.exclusive", new { nextNodeKeys = new[] { "inside", "outside" }, defaultNextNodeKey = "outside",
                branches = new[] { new { branchKey = "level", nextNodeKey = "inside", condition = new { @operator = "between",
                    initiatorLevel = new { levelIds = new[] { low, medium, upper }, boundaryId = low, upperId = upper,
                        includeLower = false, includeUpper = false } } } } }),
            Cc("inside", "end", new { resolverKindKey = "initiator" }),
            Cc("outside", "end", new { resolverKindKey = "initiator" }), Node("end", "end", new { })];
        var invalid = await PostAsync(client, "/api/v1/workflow/definitions", new { definitionKey = "gate.bad.level",
            draft = new { schemaVersion = 1, workflowKindKey = "automation", nodes = Nodes(Guid.NewGuid()) } }, HttpStatusCode.Created);
        await PostAsync(client, $"/api/v1/workflow/definitions/{invalid.GetProperty("id").GetGuid():D}/publish",
            new { expectedRevision = 1, formVersionId = form }, HttpStatusCode.BadRequest);
        var version = await PublishAsync(client, form, Nodes(high));
        async Task CheckAsync(string key, string expected)
        {
            var id = (await StartResponseAsync(client, version, key, new { requester = actor.ToString("D") })).GetProperty("id").GetGuid();
            await DrainAsync(factory);
            var list = await client.GetFromJsonAsync<JsonElement>($"/api/v1/workflow/cc/mine?instanceId={id:D}", token);
            Assert.AreEqual(expected, list.EnumerateArray().Single().GetProperty("nodeKey").GetString());
        }
        async Task AssignAsync(string code, bool isPrimary)
        {
            var position = await PostAsync(client, "/api/v1/organization/positions", new { code, name = code, displayOrder = 1 }, HttpStatusCode.Created);
            var positionId = position.GetProperty("id").GetGuid();
            using var bind = await client.PutAsJsonAsync($"/api/v1/organization/positions/{positionId:D}/position-level",
                new { positionLevelId = medium, version = position.GetProperty("version").GetInt32() }, token);
            Assert.AreEqual(HttpStatusCode.OK, bind.StatusCode, await bind.Content.ReadAsStringAsync(token));
            await PostAsync(client, "/api/v1/organization/user-positions", new { userId = actor, positionId, isPrimary }, HttpStatusCode.Created);
        }
        await AssignAsync("gate-extra", false);
        await CheckAsync("gate-no-primary", "outside");
        await AssignAsync("gate-main", true);
        await CheckAsync("gate-with-primary", "inside");
        await PostAsync(client, $"/api/v1/organization/position-levels/{high:D}/disable", new { });
        await StartResponseAsync(client, version, "gate-expired", new { }, HttpStatusCode.BadRequest);
    }
}
