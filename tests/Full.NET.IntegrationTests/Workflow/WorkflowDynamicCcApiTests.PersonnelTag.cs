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
    /// <summary>按有效任职标签生成审批、抄送和领取名单，撤销标签后阻止领取。</summary>
    [TestMethod]
    [DataRow(DatabaseProvider.SqlServer)]
    [DataRow(DatabaseProvider.MySql)]
    [DataRow(DatabaseProvider.PostgreSql)]
    [DataRow(DatabaseProvider.Oracle)]
    public async Task Personnel_tags_select_current_approvers_cc_and_claim_candidates(DatabaseProvider provider)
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
        async Task<Guid> AssignAsync(string code)
        {
            var position = await PostAsync(client, "/api/v1/organization/positions", new { code, name = code, displayOrder = 1 }, HttpStatusCode.Created);
            var assigned = await PostAsync(client, assignments, new { userId = actor, positionId = position.GetProperty("id").GetGuid(),
                isPrimary = false, personnelTags = new[] { "审查组", "QA" } }, HttpStatusCode.Created);
            Assert.AreEqual(2, assigned.GetProperty("personnelTags").GetArrayLength());
            return assigned.GetProperty("id").GetGuid();
        }
        var source = new { resolverKindKey = "tag_members", tagName = "审查组" };
        object[] Review(object selected) => [
            Node("start", "start", new { nextNodeKeys = new[] { "review" } }),
            Node("review", "human.approval", new { nextNodeKeys = new[] { "end" }, assigneePolicy = new { sources = new[] { selected } } }),
            Node("end", "end", new { })];
        var first = await AssignAsync("tag-first");
        var second = await AssignAsync("tag-second");
        var listing = await client.GetFromJsonAsync<JsonElement>($"{assignments}?userId={actor:D}", token);
        Assert.AreEqual(2, listing.GetProperty("items").EnumerateArray().Count(row => row.GetProperty("personnelTags").GetArrayLength() == 2));
        var wrongCase = await PostAsync(client, "/api/v1/workflow/definitions", new { definitionKey = "cc." + Guid.NewGuid().ToString("N"),
            draft = new { schemaVersion = 1, workflowKindKey = "automation", nodes = Review(new { resolverKindKey = "tag_members", tagName = "qa" }) } }, HttpStatusCode.Created);
        await PostAsync(client, $"/api/v1/workflow/definitions/{wrongCase.GetProperty("id").GetGuid():D}/publish",
            new { expectedRevision = 1, formVersionId = form }, HttpStatusCode.BadRequest);

        var approval = await PublishAsync(client, form, Review(source));
        var instance = (await StartResponseAsync(client, approval, "tag-approval", new { })).GetProperty("id").GetGuid();
        var todos = await client.GetFromJsonAsync<JsonElement>("/api/v1/workflow/todos/mine", token);
        Assert.AreEqual(1, todos.GetProperty("items").EnumerateArray().Count(row => row.GetProperty("instanceId").GetGuid() == instance));
        var version = await PublishAsync(client, form, [
            Node("start", "start", new { nextNodeKeys = new[] { "copy" } }),
            Cc("copy", "pool", source),
            Node("pool", "human.claim", new { nextNodeKeys = new[] { "end" }, claimPolicy = new { allowRelease = true },
                assigneePolicy = new { sources = new[] { source } } }), Node("end", "end", new { })]);
        var started = (await StartResponseAsync(client, version, "tag-cc", new { })).GetProperty("id").GetGuid();
        await DrainAsync(factory);
        var cc = await client.GetFromJsonAsync<JsonElement>($"/api/v1/workflow/cc/mine?instanceId={started:D}", token);
        Assert.AreEqual(1, cc.GetArrayLength());
        var pools = await client.GetFromJsonAsync<JsonElement>("/api/v1/workflow/claim-pools", token);
        var pool = pools.GetProperty("items").EnumerateArray().Single().GetProperty("id").GetGuid();
        await PostAsync(client, $"{assignments}/{first:D}/disable", new { });
        async Task ChangeAsync(int revision, string[]? tags, HttpStatusCode expected, int count = 0)
        {
            using var result = await client.PutAsJsonAsync($"{assignments}/{second:D}",
                new { isPrimary = false, version = revision, personnelTags = tags }, token);
            Assert.AreEqual(expected, result.StatusCode, await result.Content.ReadAsStringAsync(token));
            if (expected == HttpStatusCode.OK)
                Assert.AreEqual(count, (await result.Content.ReadFromJsonAsync<JsonElement>(token)).GetProperty("personnelTags").GetArrayLength());
        }
        await ChangeAsync(1, ["QA", "QA"], HttpStatusCode.BadRequest);
        await ChangeAsync(1, ["QA%"], HttpStatusCode.BadRequest);
        await ChangeAsync(1, null, HttpStatusCode.OK, 2);
        await ChangeAsync(1, [], HttpStatusCode.Conflict);
        await ChangeAsync(2, [], HttpStatusCode.OK);
        await PostAsync(client, $"/api/v1/workflow/claim-pools/{pool:D}/claim",
            new { expectedRevision = 1, idempotencyKey = "tag-removed" }, HttpStatusCode.Forbidden);
        await StartResponseAsync(client, approval, "tag-empty", new { }, HttpStatusCode.BadRequest);
        await ChangeAsync(3, ["审查组"], HttpStatusCode.OK, 1);
        await PostAsync(client, $"/api/v1/workflow/claim-pools/{pool:D}/claim",
            new { expectedRevision = 1, idempotencyKey = "tag-restored" });
    }
}
