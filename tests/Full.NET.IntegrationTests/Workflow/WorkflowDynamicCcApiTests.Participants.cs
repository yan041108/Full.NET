using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Full.NET.Data.Abstractions;
using Full.NET.IntegrationTests.Api;
using Full.NET.IntegrationTests.Data;
using Full.NET.IntegrationTests.Migrations;
using Full.NET.Modules.Workflow.Contracts;
using static Full.NET.IntegrationTests.Notifications.NotificationProfileBindingAssertions;

namespace Full.NET.IntegrationTests.Workflow;

public sealed partial class WorkflowDynamicCcApiTests
{
    /// <summary>待办转办后前后两人都参与过，实际完成者只有后一人。后继选人及抄送必须消费同一轮历史。</summary>
    [TestMethod]
    [DataRow(DatabaseProvider.SqlServer)]
    [DataRow(DatabaseProvider.MySql)]
    [DataRow(DatabaseProvider.PostgreSql)]
    [DataRow(DatabaseProvider.Oracle)]
    public async Task Previous_participants_include_transferred_assignees(DatabaseProvider provider)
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
        var other = await factory.CreateHostIdentityAsync("participant-" + Guid.NewGuid().ToString("N"),
            [WorkflowPermissions.TodosRead, WorkflowPermissions.TodosComplete, WorkflowPermissions.CcRead, WorkflowPermissions.ClaimPoolsClaim], token);
        using var handler = Client(factory, other);
        var form = await FormAsync(client, "user", [actor, other.UserId]);
        object TaskNode(string key, string next, object source) => Node(key, "human.task", new
        {
            nextNodeKeys = new[] { next }, taskPolicy = new { completionModeKey = "all" }, assigneePolicy = new { sources = new[] { source } }
        });
        var participants = new { resolverKindKey = "previous_node_participants", nodeKey = "first" };
        var version = await PublishAsync(client, form, [
            Node("start", "start", new { nextNodeKeys = new[] { "first" } }),
            TaskNode("first", "copy", new { resolverKindKey = "specified_users", userIds = new[] { actor } }),
            Cc("copy", "second", participants),
            TaskNode("second", "third", participants),
            TaskNode("third", "end", new { resolverKindKey = "previous_node_actors", nodeKey = "first" }),
            Node("end", "end", new { })]);
        var created = await StartResponseAsync(client, version, "participants", new { });
        var instance = created.GetProperty("id").GetGuid();
        var first = created.GetProperty("activeTodoId").GetGuid();
        var runtime = await client.GetFromJsonAsync<JsonElement>($"/api/v1/workflow/todos/{first:D}/runtime", token);
        var moved = await PostAsync(client, $"/api/v1/workflow/todos/{first:D}/transfer", new
        {
            assigneeUserId = other.UserId, expectedRevision = runtime.GetProperty("revision").GetInt64(),
            expectedFormRevision = runtime.GetProperty("submissionRevision").GetInt64(), idempotencyKey = "participant-transfer"
        });
        async Task CompleteAsync(HttpClient caller, Guid todo)
        {
            var detail = await caller.GetFromJsonAsync<JsonElement>($"/api/v1/workflow/todos/{todo:D}/runtime", token);
            await PostAsync(caller, $"/api/v1/workflow/todos/{todo:D}/complete", new
            {
                expectedRevision = detail.GetProperty("revision").GetInt64(), expectedFormRevision = detail.GetProperty("submissionRevision").GetInt64(),
                fieldPatch = new { }, idempotencyKey = todo.ToString("N")
            });
        }
        async Task<JsonElement[]> TodosAsync(HttpClient caller)
        {
            var list = await caller.GetFromJsonAsync<JsonElement>("/api/v1/workflow/todos/mine", token);
            return list.GetProperty("items").EnumerateArray().Where(row => row.GetProperty("instanceId").GetGuid() == instance).ToArray();
        }
        await CompleteAsync(handler, moved.GetProperty("activeTodoId").GetGuid());
        await DrainAsync(factory);
        foreach (var recipient in new[] { client, handler })
        {
            var cc = await recipient.GetFromJsonAsync<JsonElement>($"/api/v1/workflow/cc/mine?instanceId={instance:D}", token);
            Assert.AreEqual(1, cc.GetArrayLength(), cc.GetRawText());
            var todo = (await TodosAsync(recipient)).Single();
            Assert.AreEqual("second", todo.GetProperty("nodeKey").GetString());
            await CompleteAsync(recipient, todo.GetProperty("id").GetGuid());
        }
        await DrainAsync(factory);
        Assert.AreEqual(0, (await TodosAsync(client)).Length);
        var last = (await TodosAsync(handler)).Single();
        Assert.AreEqual("third", last.GetProperty("nodeKey").GetString());
        await CompleteAsync(handler, last.GetProperty("id").GetGuid());
        var result = await client.GetFromJsonAsync<JsonElement>($"/api/v1/workflow/instances/{instance:D}", token);
        Assert.AreEqual("completed", result.GetProperty("statusKey").GetString());

        // 先领取后释放也产生过真实待办。仅入池未领取的成员既不能获抄送，也不能凭旧候选资格领取下一步。
        var unused = await factory.CreateHostIdentityAsync("unused-" + Guid.NewGuid().ToString("N"),
            [WorkflowPermissions.ClaimPoolsRead, WorkflowPermissions.ClaimPoolsClaim, WorkflowPermissions.CcRead], token);
        using var candidate = Client(factory, unused);
        object Claim(string key, string next, object source) => Node(key, "human.claim", new
        {
            nextNodeKeys = new[] { next }, claimPolicy = new { allowRelease = true }, assigneePolicy = new { sources = new[] { source } }
        });
        var claims = await PublishAsync(client, form, [
            Node("start", "start", new { nextNodeKeys = new[] { "first" } }),
            Claim("first", "copy", new { resolverKindKey = "specified_users", userIds = new[] { actor, other.UserId, unused.UserId } }),
            Cc("copy", "again", participants), Claim("again", "end", participants), Node("end", "end", new { })]);
        var claimInstance = (await StartResponseAsync(client, claims, "claim-participants", new { })).GetProperty("id").GetGuid();
        async Task<Guid> PoolAsync(HttpClient caller)
        {
            var list = await caller.GetFromJsonAsync<JsonElement>("/api/v1/workflow/claim-pools", token);
            return list.GetProperty("items").EnumerateArray().Single().GetProperty("id").GetGuid();
        }
        var pool = await PoolAsync(candidate);
        var received = await PostAsync(client, $"/api/v1/workflow/claim-pools/{pool:D}/claim",
            new { expectedRevision = 1, idempotencyKey = "first-claim" });
        await PostAsync(client, $"/api/v1/workflow/todos/{received.GetProperty("activeTodoId").GetGuid():D}/release",
            new { expectedRevision = 1, expectedPoolRevision = 2, expectedFormRevision = 1, idempotencyKey = "release" });
        var reclaimed = await PostAsync(handler, $"/api/v1/workflow/claim-pools/{pool:D}/claim",
            new { expectedRevision = 3, idempotencyKey = "second-claim" });
        await CompleteAsync(handler, reclaimed.GetProperty("activeTodoId").GetGuid());
        await DrainAsync(factory);
        foreach (var person in new[] { client, handler, candidate })
        {
            var cc = await person.GetFromJsonAsync<JsonElement>($"/api/v1/workflow/cc/mine?instanceId={claimInstance:D}", token);
            Assert.AreEqual(person == candidate ? 0 : 1, cc.GetArrayLength(), cc.GetRawText());
        }
        var again = await PoolAsync(client);
        Assert.AreNotEqual(pool, again);
        await PostAsync(candidate, $"/api/v1/workflow/claim-pools/{again:D}/claim",
            new { expectedRevision = 1, idempotencyKey = "unassigned" }, HttpStatusCode.Forbidden);
        var assigned = await PostAsync(client, $"/api/v1/workflow/claim-pools/{again:D}/claim",
            new { expectedRevision = 1, idempotencyKey = "prior-member" });
        await CompleteAsync(client, assigned.GetProperty("activeTodoId").GetGuid());
    }
}
