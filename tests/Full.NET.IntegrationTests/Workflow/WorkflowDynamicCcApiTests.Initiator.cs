using System.Data.Common;
using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Dapper;
using Full.NET.IntegrationTests.Api;

namespace Full.NET.IntegrationTests.Workflow;

public sealed partial class WorkflowDynamicCcApiTests
{
    /// <summary>实际租户目录逐项判断，主部门没有主管和明确任命后须走不同出口。</summary>
    private static async Task VerifyTenantInitiatorAsync(FullNetApiFactory factory, HttpClient client, Guid form, Guid actor, Guid unit)
    {
        async Task CheckAsync(object source, string key, string expected = "hit")
        {
            var version = await PublishAsync(client, form, GatewayNodes(source));
            var id = (await StartResponseAsync(client, version, key, new { })).GetProperty("id").GetGuid();
            await DrainAsync(factory);
            var list = await client.GetFromJsonAsync<JsonElement>($"/api/v1/workflow/cc/mine?instanceId={id:D}");
            Assert.AreEqual(expected, list.EnumerateArray().Single().GetProperty("nodeKey").GetString());
        }
        await CheckAsync(new { resolverKindKey = "specified_users", userIds = new[] { actor } }, "gate-person");
        await CheckAsync(new { resolverKindKey = "organization_unit_members", unitId = unit }, "gate-unit");
        var position = await PostAsync(client, "/api/v1/organization/positions", new {
            code = "gate-" + Guid.NewGuid().ToString("N")[..12], name = "分流岗位", displayOrder = 1 }, HttpStatusCode.Created);
        var positionId = position.GetProperty("id").GetGuid();
        await PostAsync(client, "/api/v1/organization/user-positions", new { userId = actor, positionId, isPrimary = true }, HttpStatusCode.Created);
        await CheckAsync(new { resolverKindKey = "position_members", positionIds = new[] { positionId } }, "gate-position");
        var primary = await PostAsync(client, "/api/v1/organization/units", new { parentId = (Guid?)null,
            code = "gate-" + Guid.NewGuid().ToString("N")[..12], name = "分流主部门", displayOrder = 1 }, HttpStatusCode.Created);
        var unitId = primary.GetProperty("id").GetGuid();
        await PostAsync(client, "/api/v1/organization/user-units", new { userId = actor, unitId, isPrimary = true }, HttpStatusCode.Created);
        var leader = new { resolverKindKey = "initiator_primary_unit_leader" };
        await CheckAsync(leader, "gate-no-leader", "miss");
        using var response = await client.PutAsJsonAsync($"/api/v1/organization/units/{unitId:D}/leadership",
            new { leaderUserId = actor, expectedUnitVersion = primary.GetProperty("version").GetInt32(), expectedRevision = 0 });
        Assert.AreEqual(HttpStatusCode.OK, response.StatusCode, await response.Content.ReadAsStringAsync());
        await CheckAsync(leader, "gate-leader");
    }

    private static object[] GatewayNodes(object source, Guid? handler = null)
    {
        var nodes = new List<object> { Node("start", "start", new { nextNodeKeys = new[] { handler.HasValue ? "work" : "gate" } }) };
        if (handler.HasValue)
            nodes.Add(Node("work", "human.task", new { nextNodeKeys = new[] { "gate" }, taskPolicy = new { completionModeKey = "all" },
                assigneePolicy = new { sources = new[] { new { resolverKindKey = "specified_users", userIds = new[] { handler.Value } } } } }));
        nodes.Add(Node("gate", "gateway.exclusive", new { nextNodeKeys = new[] { "hit", "miss" }, defaultNextNodeKey = "miss",
            branches = new[] { new { branchKey = "member", nextNodeKey = "hit", condition = new { @operator = "in", initiatorScope = new { sources = new[] { source } } } } } }));
        nodes.Add(Cc("hit", "end", new { resolverKindKey = "initiator" }));
        nodes.Add(Cc("miss", "end", new { resolverKindKey = "initiator" }));
        nodes.Add(Node("end", "end", new { }));
        return nodes.ToArray();
    }

    /// <summary>办理人不同且发起人已退出目标角色时仍沿用启动结果。新实例按新目录分流。</summary>
    private static async Task VerifyInitiatorAfterTaskAsync(FullNetApiFactory factory, DbConnection db, HttpClient starter,
        HttpClient handler, Guid form, Guid actor, Guid assignee)
    {
        var role = Guid.CreateVersion7();
        var sourceRole = await db.QueryFirstAsync<Guid>("SELECT RoleId FROM fn_identity_user_role WHERE UserId=@actor", new { actor });
        await db.ExecuteAsync("""
            INSERT INTO fn_identity_role(Id,TenantId,ScopeKey,Code,Name,IsSystem,IsActive,IsSuperAdministrator,DataScopeKind,CreatedAtUtc,Version)
            SELECT @role,TenantId,ScopeKey,@code,Name,0,1,0,DataScopeKind,CreatedAtUtc,Version FROM fn_identity_role WHERE Id=@sourceRole
            """, new { role, sourceRole, code = "gate-" + role.ToString("N") });
        await db.ExecuteAsync("INSERT INTO fn_identity_user_role(UserId,RoleId) VALUES(@actor,@role)", new { actor, role });
        var source = new { resolverKindKey = "role_members", roleIds = new[] { role } };
        var version = await PublishAsync(starter, form, GatewayNodes(source, assignee));
        var id = (await StartResponseAsync(starter, version, "gate-before", new { })).GetProperty("id").GetGuid();
        await db.ExecuteAsync("DELETE FROM fn_identity_user_role WHERE UserId=@actor AND RoleId=@role", new { actor, role });
        var todo = await db.ExecuteScalarAsync<Guid>("SELECT Id FROM fn_workflow_todo WHERE InstanceId=@id", new { id });
        var state = await handler.GetFromJsonAsync<JsonElement>($"/api/v1/workflow/todos/{todo:D}/runtime");
        await PostAsync(handler, $"/api/v1/workflow/todos/{todo:D}/complete", new { expectedRevision = state.GetProperty("revision").GetInt64(),
            expectedFormRevision = state.GetProperty("submissionRevision").GetInt64(), fieldPatch = new { }, idempotencyKey = "gate-complete" });
        await DrainAsync(factory);
        Assert.AreEqual("hit", await db.ExecuteScalarAsync<string>("SELECT s.NodeKey FROM fn_workflow_cc c JOIN fn_workflow_step s ON s.Id=c.StepId WHERE c.InstanceId=@id", new { id }));
        var next = await PublishAsync(starter, form, GatewayNodes(source));
        var second = (await StartResponseAsync(starter, next, "gate-after", new { })).GetProperty("id").GetGuid();
        await DrainAsync(factory);
        Assert.AreEqual("miss", await db.ExecuteScalarAsync<string>("SELECT s.NodeKey FROM fn_workflow_cc c JOIN fn_workflow_step s ON s.Id=c.StepId WHERE c.InstanceId=@second", new { second }));
        var invalid = await PostAsync(starter, "/api/v1/workflow/definitions", new { definitionKey = "scope." + Guid.NewGuid().ToString("N"),
            draft = new { schemaVersion = 1, workflowKindKey = "automation", nodes = GatewayNodes(new { resolverKindKey = "organization_unit_members", unitId = Guid.NewGuid() }) } }, HttpStatusCode.Created);
        await PostAsync(starter, $"/api/v1/workflow/definitions/{invalid.GetProperty("id").GetGuid():D}/publish",
            new { expectedRevision = 1, formVersionId = form }, HttpStatusCode.BadRequest);
    }
}
