using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Full.NET.Data.Abstractions;
using Full.NET.IntegrationTests.Api;
using Full.NET.Abstractions.Messaging;
using Full.NET.Abstractions.Tenancy;
using System.Data.Common;
using Dapper;
using Microsoft.Data.SqlClient;
using MySqlConnector;
using Microsoft.Extensions.DependencyInjection;
using Full.NET.IntegrationTests.Migrations;
using Full.NET.Modules.Workflow.Contracts;
using static Full.NET.IntegrationTests.Notifications.NotificationProfileBindingAssertions;

namespace Full.NET.IntegrationTests.Workflow;

public sealed partial class WorkflowDynamicCcApiTests
{
    /// <summary>消费真实 Outbox，验证转办、领取、再次领取和重复抄送的去重范围。</summary>
    [TestMethod]
    [DataRow(DatabaseProvider.SqlServer)]
    [DataRow(DatabaseProvider.MySql)]
    public async Task Creation_and_assignment_listeners_follow_steps_and_real_deliveries(DatabaseProvider provider)
    {
        using var timeout = new CancellationTokenSource(TimeSpan.FromMinutes(6));
        var token = timeout.Token;
        var connection = (provider == DatabaseProvider.SqlServer
            ? await SharedDatabaseFixture.CreateSqlServerDatabaseAsync() : await SharedDatabaseFixture.CreateMySqlDatabaseAsync());
        await using var factory = new FullNetApiFactory(provider, connection);
        await factory.InitializeAsync(token, useSchemaTemplate: false);
        using var client = factory.CreateClientForHost("localhost");
        var access = await LoginAsHostAdminAsync(client, token);
        var actor = (await GetCurrentUserAsync(client, access, token)).Id;
        client.DefaultRequestHeaders.Authorization = new("Bearer", access);
        var other = await factory.CreateHostIdentityAsync("participant-" + Guid.NewGuid().ToString("N"),
            [WorkflowPermissions.TodosRead, WorkflowPermissions.TodosComplete, WorkflowPermissions.CcRead, WorkflowPermissions.ClaimPoolsClaim], token);
        var form = await FormAsync(client, "user", [actor, other.UserId]);
        await using DbConnection db = provider == DatabaseProvider.SqlServer ? new SqlConnection(connection) :
            new MySqlConnection(Migration114To126RecoveryTestSupport.MySqlQueryConnectionString(connection));
        var listeners = new object[] {
            new { listenerKey = "begin", eventKey = "created", actionKey = "notify.initiator", actionVersion = 1, enabled = true },
            new { listenerKey = "paused", eventKey = "assigned", actionKey = "notify.initiator", actionVersion = 1, enabled = false },
            new { listenerKey = "bind", eventKey = "assigned", actionKey = "notify.initiator", actionVersion = 1 }
        };
        var assigneePolicy = new { sources = new[] { new { resolverKindKey = "specified_users", userIds = new[] { actor } } } };
        var task = await PublishAsync(client, form, [
            Node("start", "start", new { nextNodeKeys = new[] { "work" } }),
            Node("work", "human.task", new { nextNodeKeys = new[] { "end" }, taskPolicy = new { completionModeKey = "all" },
                assigneePolicy, listeners }), Node("end", "end", new { })]);
        var created = await StartResponseAsync(client, task, "listener-work", new { });
        var initial = created.GetProperty("activeTodoId").GetGuid();
        var runtime = await client.GetFromJsonAsync<JsonElement>($"/api/v1/workflow/todos/{initial:D}/runtime", token);
        var transfer = new { assigneeUserId = other.UserId, expectedRevision = runtime.GetProperty("revision").GetInt64(),
            expectedFormRevision = runtime.GetProperty("submissionRevision").GetInt64(), idempotencyKey = "listener-transfer" };
        var moved = await PostAsync(client, $"/api/v1/workflow/todos/{initial:D}/transfer", transfer);
        await PostAsync(client, $"/api/v1/workflow/todos/{initial:D}/transfer", transfer);

        object Copy(string key, string next) => Node(key, "notify.cc", new { nextNodeKeys = new[] { next },
            recipientUserIds = new[] { actor, other.UserId }, listeners });
        var copies = await PublishAsync(client, form, [
            Node("start", "start", new { nextNodeKeys = new[] { "copy1" } }), Copy("copy1", "copy2"), Copy("copy2", "end"), Node("end", "end", new { })]);
        await StartResponseAsync(client, copies, "listener-copy", new { });
        await DrainAsync(factory);
        var claim = await PublishAsync(client, form, [
            Node("start", "start", new { nextNodeKeys = new[] { "pool" } }),
            Node("pool", "human.claim", new { nextNodeKeys = new[] { "end" }, claimPolicy = new { allowRelease = true },
                assigneePolicy, listeners }), Node("end", "end", new { })]);
        await StartResponseAsync(client, claim, "listener-pool", new { });
        var pools = await client.GetFromJsonAsync<JsonElement>("/api/v1/workflow/claim-pools", token);
        var pool = pools.GetProperty("items").EnumerateArray().Single().GetProperty("id").GetGuid();
        var received = await PostAsync(client, $"/api/v1/workflow/claim-pools/{pool:D}/claim",
            new { expectedRevision = 1, idempotencyKey = "listener-first" });
        await PostAsync(client, $"/api/v1/workflow/todos/{received.GetProperty("activeTodoId").GetGuid():D}/release",
            new { expectedRevision = 1, expectedPoolRevision = 2, expectedFormRevision = 1, idempotencyKey = "listener-release" });
        await PostAsync(client, $"/api/v1/workflow/claim-pools/{pool:D}/claim",
            new { expectedRevision = 3, idempotencyKey = "listener-again" });

        await using var scope = factory.Services.CreateAsyncScope();
        scope.ServiceProvider.GetRequiredService<ICurrentTenantContextWriter>().SetHost();
        var serializer = scope.ServiceProvider.GetRequiredService<IIntegrationEventSerializer>();
        var handlers = scope.ServiceProvider.GetServices<IIntegrationEventHandler>();
        var assignments = new List<WorkflowAssignmentListenerRequestedIntegrationEvent>();
        var steps = new List<string>();
        foreach (var type in new[] { WorkflowNotificationIntegrationEventTypes.ActivityListenerRequested,
            WorkflowNotificationIntegrationEventTypes.AssignmentListenerRequested })
        {
            var handler = handlers.Single(item => item.EventType == type);
            var rows = await db.QueryAsync<(Guid Id, byte[] Payload)>("SELECT Id,Payload FROM fn_outbox_message WHERE MessageType=@type", new { type });
            foreach (var row in rows)
            {
                if (type == WorkflowNotificationIntegrationEventTypes.ActivityListenerRequested)
                {
                    var item = serializer.Deserialize<WorkflowActivityListenerRequestedIntegrationEvent>(row.Payload);
                    if (item.ActionKey == "notify.cc") continue;
                    Assert.AreEqual("created", item.EventKey);
                    Assert.AreEqual(actor, item.RecipientUserId);
                    steps.Add(item.NodeKey);
                }
                else
                {
                    var item = serializer.Deserialize<WorkflowAssignmentListenerRequestedIntegrationEvent>(row.Payload);
                    Assert.AreEqual(actor, item.Listener.RecipientUserId);
                    assignments.Add(item);
                }
                var context = new IntegrationEventContext(row.Id, type, 1, null, null, DateTimeOffset.UtcNow);
                await handler.HandleAsync(context, row.Payload, token);
                await handler.HandleAsync(context with { MessageId = Guid.CreateVersion7() }, row.Payload, token);
            }
        }
        CollectionAssert.AreEquivalent(new[] { "work", "pool", "copy1", "copy2" }, steps);
        CollectionAssert.AreEquivalent(new[] { "work", "work", "pool", "pool", "copy1", "copy1" },
            assignments.Select(item => item.Listener.NodeKey).ToArray());
        CollectionAssert.AreEquivalent(new[] { initial, moved.GetProperty("activeTodoId").GetGuid() },
            assignments.Where(item => item.Listener.NodeKey == "work").Select(item => item.AssignmentId).ToArray());
        Assert.AreEqual(4, await db.ExecuteScalarAsync<int>("SELECT COUNT(*) FROM fn_notifications_intent WHERE SceneKey='workflow.activity.created'"));
        Assert.AreEqual(6, await db.ExecuteScalarAsync<int>("SELECT COUNT(*) FROM fn_notifications_intent WHERE SceneKey='workflow.activity.assigned'"));
    }
}
