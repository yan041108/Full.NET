using System.Data.Common;
using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Dapper;
using Full.NET.Data.Abstractions;
using Full.NET.IntegrationTests.Api;
using Full.NET.IntegrationTests.Data;
using Full.NET.IntegrationTests.Migrations;
using Full.NET.Modules.Tenancy.Contracts;
using Full.NET.Modules.Workflow.Contracts;
using Full.NET.Modules.Workflow.Execution;
using Microsoft.Data.SqlClient;
using Microsoft.Extensions.DependencyInjection;
using MySqlConnector;
using static Full.NET.IntegrationTests.Notifications.NotificationProfileBindingAssertions;

namespace Full.NET.IntegrationTests.Workflow;

public sealed partial class WorkflowDynamicCcApiTests
{
    /// <summary>手动发起绑定当前项、版本与发起人。后台轮询不得越过选人，重复确认不得生成第二个子根。</summary>
    [TestMethod]
    [DataRow(DatabaseProvider.SqlServer)]
    [DataRow(DatabaseProvider.MySql)]
    [DataRow(DatabaseProvider.PostgreSql)]
    [DataRow(DatabaseProvider.Oracle)]
    public async Task Manual_start_waits_for_bound_starter_and_selection(DatabaseProvider provider)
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
        var form = await FormAsync(client, "requester", [actor]);
        var start = Node("start", "start", new { nextNodeKeys = new[] { "work" } });
        var end = Node("end", "end", new { });
        var child = await PublishAsync(client, form, [start, Cc("work", "end", new
        {
            resolverKindKey = "starter_selected_users",
            selectionPolicy = new { selectionKey = "choice", modeKey = "single", maximumUsers = 1,
                range = new { kindKey = "specified_users", userIds = new[] { actor } } }
        }), end]);
        object Call(bool manualStart) => Node("work", "process.subprocess", new
        {
            nextNodeKeys = new[] { "end" }, fieldPolicies = new { requester = "readOnly" },
            subprocessPolicy = new { definitionVersionId = child, manualStart, inputFields = new { requester = "requester" }, outputFields = new { } }
        });
        var invalid = await PostAsync(client, "/api/v1/workflow/definitions", new
        {
            definitionKey = "auto." + Guid.NewGuid().ToString("N"),
            draft = new { schemaVersion = 1, workflowKindKey = "automation", nodes = new[] { start, Call(false), end } }
        }, HttpStatusCode.Created);
        using (var publish = await client.PostAsJsonAsync($"/api/v1/workflow/definitions/{invalid.GetProperty("id").GetGuid():D}/publish",
            new { expectedRevision = 1, formVersionId = form }, token))
            Assert.AreEqual(HttpStatusCode.BadRequest, publish.StatusCode, await publish.Content.ReadAsStringAsync(token));

        var parent = await PublishAsync(client, form, [start, Call(true), end]);
        var instance = (await StartResponseAsync(client, parent, "manual-test", new { requester = actor })).GetProperty("id").GetGuid();
        async Task TickAsync()
        {
            await using var scope = factory.Services.CreateAsyncScope();
            await scope.ServiceProvider.GetRequiredService<WorkflowSubprocessProcessor>().ProcessPendingAsync(token);
        }
        await TickAsync();
        const string mine = "/api/v1/workflow/subprocess-starts/mine";
        async Task<JsonElement[]> PendingAsync(HttpClient caller)
        {
            using var result = await caller.GetAsync(mine, token);
            var text = await result.Content.ReadAsStringAsync(token);
            Assert.AreEqual(HttpStatusCode.OK, result.StatusCode, text);
            Assert.IsFalse(text.Contains(actor.ToString("D"), StringComparison.OrdinalIgnoreCase));
            return JsonSerializer.Deserialize<JsonElement>(text).GetProperty("items").EnumerateArray().ToArray();
        }
        var row = (await PendingAsync(client)).Single();
        var itemId = row.GetProperty("itemId").GetGuid();
        Assert.AreEqual(instance, row.GetProperty("parentInstanceId").GetGuid());
        Assert.AreEqual(child, row.GetProperty("definitionVersionId").GetGuid());
        var path = $"/api/v1/workflow/subprocess-starts/{itemId:D}/confirm";
        var request = new { parentInstanceId = instance, callId = row.GetProperty("callId").GetGuid(), definitionVersionId = child,
            expectedRevision = row.GetProperty("revision").GetInt64(), assigneeSelections = new { choice = new[] { actor } } };
        if (provider is DatabaseProvider.SqlServer or DatabaseProvider.MySql)
        {
            var other = await factory.CreateHostIdentityAsync("other-" + Guid.NewGuid().ToString("N"), [WorkflowPermissions.InstancesStart]);
            using var outsider = Client(factory, other);
            Assert.AreEqual(0, (await PendingAsync(outsider)).Length);
            await PostAsync(outsider, path, request, HttpStatusCode.NotFound);

            // 发起人与父流程发起人不同时，只有指定用户能确认。截止时刻之后不能抢在后台扫描之前发起。
            var delegated = await PublishAsync(client, form, [start, Node("work", "process.subprocess", new
            {
                nextNodeKeys = new[] { "end" }, fieldPolicies = new { requester = "readOnly" },
                subprocessPolicy = new { definitionVersionId = child, manualStart = true, inputFields = new { requester = "requester" }, outputFields = new { } },
                starterPolicy = new { source = new { kindKey = "specified_user", userId = other.UserId } },
                childTimeoutPolicy = new { dueAfterMinutes = 60, pauseModeKey = "freeze", actionKey = "continue" }
            }), end]);
            await using DbConnection db = provider == DatabaseProvider.SqlServer ? new SqlConnection(connection)
                : new MySqlConnection(Migration114To126RecoveryTestSupport.MySqlQueryConnectionString(connection));
            foreach (var expire in new[] { false, true })
            {
                var root = (await StartResponseAsync(client, delegated, "delegate-" + expire, new { requester = actor })).GetProperty("id").GetGuid();
                await TickAsync();
                Assert.AreEqual(itemId, (await PendingAsync(client)).Single().GetProperty("itemId").GetGuid());
                var assigned = (await PendingAsync(outsider)).Single();
                Assert.AreEqual(root, assigned.GetProperty("parentInstanceId").GetGuid());
                var assignedPath = $"/api/v1/workflow/subprocess-starts/{assigned.GetProperty("itemId").GetGuid():D}/confirm";
                var assignedRequest = request with { parentInstanceId = root, callId = assigned.GetProperty("callId").GetGuid(),
                    expectedRevision = assigned.GetProperty("revision").GetInt64() };
                await PostAsync(client, assignedPath, assignedRequest, HttpStatusCode.NotFound);
                if (expire)
                {
                    await db.ExecuteAsync("UPDATE fn_workflow_subprocess_timeout SET DueAtUtc=@past WHERE InstanceId=@root",
                        new { root, past = DateTimeOffset.UtcNow.AddMinutes(-1) });
                    Assert.AreEqual(0, (await PendingAsync(outsider)).Length);
                    await PostAsync(outsider, assignedPath, assignedRequest, HttpStatusCode.Conflict);
                }
                else
                {
                    var started = await PostAsync(outsider, assignedPath, assignedRequest, HttpStatusCode.Created);
                    var childId = started.GetProperty("id").GetGuid();
                    Assert.AreEqual(other.UserId, await db.ExecuteScalarAsync<Guid>(
                        "SELECT StartedById FROM fn_workflow_instance WHERE Id=@childId", new { childId }));
                }
                for (var attempt = 0; attempt < 10 && await StatusAsync(db, root) != "completed"; attempt++)
                {
                    await TickAsync();
                    await DrainAsync(factory);
                }
                Assert.AreEqual("completed", await StatusAsync(db, root));
                Assert.AreEqual(expire ? 0 : 1, await db.ExecuteScalarAsync<int>(
                    "SELECT COUNT(*) FROM fn_workflow_subprocess_item WHERE InstanceId=@root AND ChildInstanceId IS NOT NULL", new { root }));
            }
        }
        await PostAsync(client, path, request with { expectedRevision = request.expectedRevision + 1 }, HttpStatusCode.NotFound);
        await PostAsync(client, path, new { request.parentInstanceId, request.callId, request.definitionVersionId,
            request.expectedRevision }, HttpStatusCode.BadRequest);
        using (var forged = await client.PostAsJsonAsync(path, new { request.parentInstanceId, request.callId, request.definitionVersionId,
            request.expectedRevision, request.assigneeSelections, initialValues = new { } }, token))
            Assert.AreEqual(HttpStatusCode.BadRequest, forged.StatusCode);
        async Task ChangeStateAsync(Guid id, string action)
        {
            var current = await client.GetFromJsonAsync<JsonElement>($"/api/v1/workflow/instances/{id:D}", token);
            await PostAsync(client, $"/api/v1/workflow/instances/{id:D}/{action}", new
            {
                expectedRevision = current.GetProperty("revision").GetInt64(), reason = "验证发起时父流程状态",
                idempotencyKey = Guid.NewGuid().ToString("N")
            });
        }
        // 同一账号切到其他租户后既不能列出，也不能凭主机上下文拿到的请求确认。
        var tenants = await client.GetFromJsonAsync<TenantContextSummary[]>("/api/v1/tenancy/available", token);
        var tenant = tenants!.Single(item => item.Identifier == "acme");
        client.DefaultRequestHeaders.Authorization = new("Bearer",
            await IntegrationTestTenantContextHelper.SwitchToTenantAsync(client, access, tenant.Id, token));
        Assert.AreEqual(0, (await PendingAsync(client)).Length);
        await PostAsync(client, path, request, HttpStatusCode.NotFound);
        using var switched = await client.PutAsJsonAsync("/api/v1/tenancy/context", new ChangeTenantContextRequest(null), token);
        Assert.AreEqual(HttpStatusCode.OK, switched.StatusCode);
        var host = await switched.Content.ReadFromJsonAsync<JsonElement>(token);
        client.DefaultRequestHeaders.Authorization = new("Bearer", host.GetProperty("accessToken").GetString());
        Assert.AreEqual(itemId, (await PendingAsync(client)).Single().GetProperty("itemId").GetGuid());
        await ChangeStateAsync(instance, "pause");
        Assert.AreEqual(0, (await PendingAsync(client)).Length);
        await PostAsync(client, path, request, HttpStatusCode.Conflict);
        await ChangeStateAsync(instance, "resume");
        Assert.AreEqual(itemId, (await PendingAsync(client)).Single().GetProperty("itemId").GetGuid());
        var created = await PostAsync(client, path, request, HttpStatusCode.Created);
        Assert.AreEqual(itemId.ToString("D"), created.GetProperty("businessId").GetString());
        Assert.AreEqual("workflow.child", created.GetProperty("businessType").GetString());
        Assert.AreEqual(0, (await PendingAsync(client)).Length);
        await PostAsync(client, path, request, HttpStatusCode.NotFound);
        await TickAsync();
        await TickAsync();
        await DrainAsync(factory);
        var detail = await client.GetFromJsonAsync<JsonElement>($"/api/v1/workflow/instances/{instance:D}", token);
        Assert.AreEqual("completed", detail.GetProperty("statusKey").GetString());

        // 串行项只有在上一个结果被接收后才可见。父流程取消后，已取到的项也无法确认。
        var serial = await PublishAsync(client, form, [start, Node("work", "process.subprocess", new
        {
            nextNodeKeys = new[] { "end" }, fieldPolicies = new { requester = "readOnly" },
            subprocessPolicy = new { definitionVersionId = child, manualStart = true, inputFields = new { requester = "requester" }, outputFields = new { } },
            multiInstancePolicy = new { modeKey = "serial", source = new { kindKey = "fixed_count", count = 2 }, requiredPercentage = 100,
                emptyModeKey = "reject", outputReducers = new { } },
            childTimeoutPolicy = new { dueAfterMinutes = 60, pauseModeKey = "freeze", actionKey = "continue" }
        }), end]);
        var serialId = (await StartResponseAsync(client, serial, "serial-test", new { requester = actor })).GetProperty("id").GetGuid();
        await TickAsync();
        for (var number = 1; number <= 2; number++)
        {
            var next = (await PendingAsync(client)).Single();
            Assert.AreEqual(number, next.GetProperty("sequenceNo").GetInt32());
            Assert.AreEqual(serialId, next.GetProperty("parentInstanceId").GetGuid());
            var nextPath = $"/api/v1/workflow/subprocess-starts/{next.GetProperty("itemId").GetGuid():D}/confirm";
            var nextRequest = request with { parentInstanceId = serialId, callId = next.GetProperty("callId").GetGuid(),
                expectedRevision = next.GetProperty("revision").GetInt64() };
            if (number == 1)
            {
                await PostAsync(client, nextPath, nextRequest, HttpStatusCode.Created);
                Assert.AreEqual(0, (await PendingAsync(client)).Length);
                await TickAsync();
            }
            else
            {
                await ChangeStateAsync(serialId, "cancel");
                Assert.AreEqual(0, (await PendingAsync(client)).Length);
                using var cancelled = await client.PostAsJsonAsync(nextPath, nextRequest, token);
                Assert.IsTrue(cancelled.StatusCode is HttpStatusCode.Conflict or HttpStatusCode.NotFound);
            }
        }
    }
}
