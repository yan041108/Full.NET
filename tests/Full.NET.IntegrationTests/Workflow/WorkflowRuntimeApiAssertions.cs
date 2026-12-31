using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Data.Common;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Full.NET.Abstractions.Tenancy;
using Full.NET.Data.Abstractions;
using Full.NET.Data.MySql;
using Full.NET.IntegrationTests.Api;
using Full.NET.Modules.Identity.Contracts;
using Full.NET.Modules.Identity.Persistence;
using Full.NET.Modules.Tenancy.Contracts;
using Full.NET.Modules.Workflow.Contracts;
using Full.NET.Modules.Workflow.Domain;
using Full.NET.Modules.Workflow.Execution;
using Full.NET.Modules.Workflow.Persistence;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Data.SqlClient;
using MySqlConnector;
using Dapper;

namespace Full.NET.IntegrationTests.Workflow;

/// <summary>验收工作流实例启动、表单安全 Patch、Host/Tenant 隔离和本人待办资源边界。</summary>
internal static class WorkflowRuntimeApiAssertions
{
    /// <summary>验收三人 N-of-M 审批的个人待办、票数进度、收敛取消和幂等回放。</summary>
    /// <param name="factory">当前数据库提供程序的 API 工厂。</param>
    /// <param name="cancellationToken">取消当前异步操作的令牌。</param>
    public static async Task VerifyMultiApprovalAsync(
        FullNetApiFactory factory,
        CancellationToken cancellationToken = default)
    {
        await factory.InitializeAsync(cancellationToken);
        using var client = factory.CreateClientForHost("localhost");
        var first = await factory.CreateHostIdentityAsync(
            $"workflow-multi-first-{Guid.NewGuid():N}",
            [
                WorkflowPermissions.FormsCreate,
                WorkflowPermissions.FormsPublish,
                WorkflowPermissions.DefinitionsCreate,
                WorkflowPermissions.DefinitionsPublish,
                WorkflowPermissions.InstancesStart,
                WorkflowPermissions.TodosRead,
                WorkflowPermissions.TodosApprove,
            ],
            cancellationToken);
        var second = await factory.CreateHostIdentityAsync(
            $"workflow-multi-second-{Guid.NewGuid():N}",
            [WorkflowPermissions.TodosRead, WorkflowPermissions.TodosApprove],
            cancellationToken);
        var third = await factory.CreateHostIdentityAsync(
            $"workflow-multi-third-{Guid.NewGuid():N}",
            [WorkflowPermissions.TodosRead, WorkflowPermissions.TodosApprove],
            cancellationToken);
        var assets = await PublishRuntimeAssetsAsync(client, first.AccessToken, cancellationToken);
        var definitionVersionId = await PublishMultiApprovalDefinitionAsync(
            client,
            first.AccessToken,
            assets.FormVersionId,
            [first.UserId, second.UserId, third.UserId],
            cancellationToken);

        using var start = await client.SendAsync(
            AuthorizedJson(HttpMethod.Post, "/api/v1/workflow/instances", first.AccessToken, new
            {
                definitionVersionId,
                businessType = "leave.multi-approval",
                businessId = Guid.NewGuid().ToString("N"),
                initialValues = new { reason = "multi approval" },
                idempotencyKey = $"start-{Guid.NewGuid():N}",
            }), cancellationToken);
        Assert.AreEqual(HttpStatusCode.Created, start.StatusCode,
            await start.Content.ReadAsStringAsync(cancellationToken));
        using var started = JsonDocument.Parse(await start.Content.ReadAsStringAsync(cancellationToken));
        var instanceId = started.RootElement.GetProperty("id").GetGuid();
        var firstTodoId = await FindActiveTodoAsync(client, first.AccessToken, instanceId, cancellationToken);
        var secondTodoId = await FindActiveTodoAsync(client, second.AccessToken, instanceId, cancellationToken);
        var thirdTodoId = await FindActiveTodoAsync(client, third.AccessToken, instanceId, cancellationToken);

        using var initialDetail = await client.SendAsync(
            Authorized(HttpMethod.Get, $"/api/v1/workflow/todos/{secondTodoId:D}/runtime", second.AccessToken),
            cancellationToken);
        Assert.AreEqual(HttpStatusCode.OK, initialDetail.StatusCode,
            await initialDetail.Content.ReadAsStringAsync(cancellationToken));
        using (var detail = JsonDocument.Parse(await initialDetail.Content.ReadAsStringAsync(cancellationToken)))
        {
            Assert.AreEqual("nOfM", detail.RootElement.GetProperty("approvalModeKey").GetString());
            Assert.AreEqual(2, detail.RootElement.GetProperty("requiredApprovalCount").GetInt32());
            Assert.AreEqual(0, detail.RootElement.GetProperty("approvedCount").GetInt32());
            Assert.AreEqual(3, detail.RootElement.GetProperty("pendingCount").GetInt32());
        }

        using var firstApprove = await client.SendAsync(
            AuthorizedJson(HttpMethod.Post, $"/api/v1/workflow/todos/{firstTodoId:D}/approve", first.AccessToken, new
            {
                expectedRevision = 1,
                expectedFormRevision = 1,
                fieldPatch = new { decision = "first" },
                comment = "first vote",
                idempotencyKey = $"approve-{Guid.NewGuid():N}",
            }), cancellationToken);
        Assert.AreEqual(HttpStatusCode.OK, firstApprove.StatusCode,
            await firstApprove.Content.ReadAsStringAsync(cancellationToken));
        using (var firstResult = JsonDocument.Parse(await firstApprove.Content.ReadAsStringAsync(cancellationToken)))
        {
            Assert.AreEqual("active", firstResult.RootElement.GetProperty("statusKey").GetString());
            Assert.AreEqual(2, firstResult.RootElement.GetProperty("revision").GetInt64());
        }

        using var waitingDetail = await client.SendAsync(
            Authorized(HttpMethod.Get, $"/api/v1/workflow/todos/{secondTodoId:D}/runtime", second.AccessToken),
            cancellationToken);
        Assert.AreEqual(HttpStatusCode.OK, waitingDetail.StatusCode,
            await waitingDetail.Content.ReadAsStringAsync(cancellationToken));
        long secondFormRevision;
        using (var detail = JsonDocument.Parse(await waitingDetail.Content.ReadAsStringAsync(cancellationToken)))
        {
            Assert.AreEqual(1, detail.RootElement.GetProperty("approvedCount").GetInt32());
            Assert.AreEqual(0, detail.RootElement.GetProperty("rejectedCount").GetInt32());
            Assert.AreEqual(2, detail.RootElement.GetProperty("pendingCount").GetInt32());
            secondFormRevision = detail.RootElement.GetProperty("submissionRevision").GetInt64();
        }

        var secondIdempotencyKey = $"approve-{Guid.NewGuid():N}";
        var secondBody = new
        {
            expectedRevision = 1,
            expectedFormRevision = secondFormRevision,
            fieldPatch = new { decision = "second" },
            comment = "second vote",
            idempotencyKey = secondIdempotencyKey,
        };
        using var secondApprove = await client.SendAsync(
            AuthorizedJson(HttpMethod.Post, $"/api/v1/workflow/todos/{secondTodoId:D}/approve", second.AccessToken, secondBody),
            cancellationToken);
        Assert.AreEqual(HttpStatusCode.OK, secondApprove.StatusCode,
            await secondApprove.Content.ReadAsStringAsync(cancellationToken));
        using var completed = JsonDocument.Parse(await secondApprove.Content.ReadAsStringAsync(cancellationToken));
        Assert.AreEqual("completed", completed.RootElement.GetProperty("statusKey").GetString());
        Assert.AreEqual(3, completed.RootElement.GetProperty("revision").GetInt64());

        using var replay = await client.SendAsync(
            AuthorizedJson(HttpMethod.Post, $"/api/v1/workflow/todos/{secondTodoId:D}/approve", second.AccessToken, secondBody),
            cancellationToken);
        Assert.AreEqual(HttpStatusCode.OK, replay.StatusCode,
            await replay.Content.ReadAsStringAsync(cancellationToken));
        using (var replayed = JsonDocument.Parse(await replay.Content.ReadAsStringAsync(cancellationToken)))
        {
            Assert.AreEqual("completed", replayed.RootElement.GetProperty("statusKey").GetString());
            Assert.AreEqual(3, replayed.RootElement.GetProperty("revision").GetInt64());
        }

        await using var connection = CreateConnection(factory);
        Assert.AreEqual(3, await connection.ExecuteScalarAsync<int>(
            "SELECT COUNT(*) FROM fn_workflow_approval_slot WHERE InstanceId = @InstanceId",
            new { InstanceId = instanceId }));
        Assert.AreEqual(2, await connection.ExecuteScalarAsync<int>(
            "SELECT COUNT(*) FROM fn_workflow_approval_slot WHERE InstanceId = @InstanceId AND DecisionKey = 'approve'",
            new { InstanceId = instanceId }));
        Assert.AreEqual(1, await connection.ExecuteScalarAsync<int>(
            "SELECT COUNT(*) FROM fn_workflow_approval_slot WHERE InstanceId = @InstanceId AND DecisionKey = 'cancelled'",
            new { InstanceId = instanceId }));
        Assert.AreEqual("cancelled", await connection.ExecuteScalarAsync<string>(
            "SELECT StatusKey FROM fn_workflow_todo WHERE Id = @Id",
            new { Id = thirdTodoId }));
        Assert.AreEqual(1, await connection.ExecuteScalarAsync<int>(
            "SELECT COUNT(*) FROM fn_workflow_action_record WHERE InstanceId = @InstanceId AND IdempotencyKey = @IdempotencyKey",
            new { InstanceId = instanceId, IdempotencyKey = secondIdempotencyKey }));
    }

    /// <summary>验收退回候选、单调执行链、并发幂等回放以及审计和 Outbox 单次提交。</summary>
    /// <param name="factory">当前数据库提供程序的 API 工厂。</param>
    /// <param name="cancellationToken">取消当前异步操作的令牌。</param>
    public static async Task VerifyReturnAsync(
        FullNetApiFactory factory,
        CancellationToken cancellationToken = default)
    {
        await factory.InitializeAsync(cancellationToken, useSchemaTemplate: false);
        using var client = factory.CreateClientForHost("localhost");
        var identity = await factory.CreateHostIdentityAsync(
            $"workflow-return-{Guid.NewGuid():N}",
            [
                WorkflowPermissions.FormsCreate,
                WorkflowPermissions.FormsPublish,
                WorkflowPermissions.DefinitionsCreate,
                WorkflowPermissions.DefinitionsPublish,
                WorkflowPermissions.InstancesStart,
                WorkflowPermissions.TodosApprove,
                WorkflowPermissions.TodosReturn,
            ],
            cancellationToken);
        var assets = await PublishRuntimeAssetsAsync(client, identity.AccessToken, cancellationToken);
        var definitionVersionId = await PublishReturnDefinitionAsync(
            client, identity.AccessToken, assets.FormVersionId, cancellationToken);

        using var start = await client.SendAsync(
            AuthorizedJson(HttpMethod.Post, "/api/v1/workflow/instances", identity.AccessToken, new
            {
                definitionVersionId,
                businessType = "leave.return-integration",
                businessId = Guid.NewGuid().ToString("N"),
                initialValues = new { reason = "integration", secret = "classified" },
                idempotencyKey = $"start-{Guid.NewGuid():N}",
            }), cancellationToken);
        Assert.AreEqual(HttpStatusCode.Created, start.StatusCode,
            await start.Content.ReadAsStringAsync(cancellationToken));
        using var started = JsonDocument.Parse(await start.Content.ReadAsStringAsync(cancellationToken));
        var instanceId = started.RootElement.GetProperty("id").GetGuid();
        var firstTodoId = started.RootElement.GetProperty("activeTodoId").GetGuid();

        using var firstApprove = await client.SendAsync(
            AuthorizedJson(HttpMethod.Post, $"/api/v1/workflow/todos/{firstTodoId:D}/approve", identity.AccessToken, new
            {
                expectedRevision = 1,
                expectedFormRevision = 1,
                fieldPatch = new { decision = "first-approved" },
                comment = "first stage",
                idempotencyKey = $"approve-{Guid.NewGuid():N}",
            }), cancellationToken);
        Assert.AreEqual(HttpStatusCode.OK, firstApprove.StatusCode,
            await firstApprove.Content.ReadAsStringAsync(cancellationToken));
        using var firstAdvanced = JsonDocument.Parse(await firstApprove.Content.ReadAsStringAsync(cancellationToken));
        var secondTodoId = firstAdvanced.RootElement.GetProperty("activeTodoId").GetGuid();

        using var secondApprove = await client.SendAsync(
            AuthorizedJson(HttpMethod.Post, $"/api/v1/workflow/todos/{secondTodoId:D}/approve", identity.AccessToken, new
            {
                expectedRevision = 1,
                expectedFormRevision = 2,
                fieldPatch = new { decision = "second-approved" },
                comment = "second stage",
                idempotencyKey = $"approve-{Guid.NewGuid():N}",
            }), cancellationToken);
        Assert.AreEqual(HttpStatusCode.OK, secondApprove.StatusCode,
            await secondApprove.Content.ReadAsStringAsync(cancellationToken));
        using var secondAdvanced = JsonDocument.Parse(await secondApprove.Content.ReadAsStringAsync(cancellationToken));
        var thirdTodoId = secondAdvanced.RootElement.GetProperty("activeTodoId").GetGuid();

        using var targetsResponse = await client.SendAsync(
            Authorized(HttpMethod.Get, $"/api/v1/workflow/todos/{thirdTodoId:D}/return-targets", identity.AccessToken),
            cancellationToken);
        Assert.AreEqual(HttpStatusCode.OK, targetsResponse.StatusCode,
            await targetsResponse.Content.ReadAsStringAsync(cancellationToken));
        using var targets = JsonDocument.Parse(await targetsResponse.Content.ReadAsStringAsync(cancellationToken));
        var targetRows = targets.RootElement.EnumerateArray().ToArray();
        var firstStepId = targetRows.Single(row => row.GetProperty("nodeKey").GetString() == "first")
            .GetProperty("stepId").GetGuid();
        var secondStepId = targetRows.Single(row => row.GetProperty("nodeKey").GetString() == "second")
            .GetProperty("stepId").GetGuid();

        await using (var connection = CreateConnection(factory))
        {
            // 人为制造后创建步骤时间更早的场景，证明旧链失效完全依赖单调执行序号。
            await connection.ExecuteAsync(
                "UPDATE fn_workflow_step SET StartedAtUtc = @StartedAtUtc WHERE Id = @Id",
                new { StartedAtUtc = DateTime.UtcNow.AddYears(-1), Id = secondStepId });
        }

        var returnIdempotencyKey = $"return-{Guid.NewGuid():N}";
        var returnBody = new
        {
            targetStepId = firstStepId,
            expectedRevision = 1,
            expectedFormRevision = 3,
            fieldPatch = new { decision = "returned" },
            comment = "return integration",
            idempotencyKey = returnIdempotencyKey,
        };
        var concurrentReturns = await Task.WhenAll(
            client.SendAsync(AuthorizedJson(HttpMethod.Post,
                $"/api/v1/workflow/todos/{thirdTodoId:D}/return", identity.AccessToken, returnBody), cancellationToken),
            client.SendAsync(AuthorizedJson(HttpMethod.Post,
                $"/api/v1/workflow/todos/{thirdTodoId:D}/return", identity.AccessToken, returnBody), cancellationToken));
        using var firstReturn = concurrentReturns[0];
        using var secondReturn = concurrentReturns[1];
        Assert.AreEqual(HttpStatusCode.OK, firstReturn.StatusCode,
            await firstReturn.Content.ReadAsStringAsync(cancellationToken));
        Assert.AreEqual(HttpStatusCode.OK, secondReturn.StatusCode,
            await secondReturn.Content.ReadAsStringAsync(cancellationToken));
        using var returned = JsonDocument.Parse(await firstReturn.Content.ReadAsStringAsync(cancellationToken));
        using var replayedReturn = JsonDocument.Parse(await secondReturn.Content.ReadAsStringAsync(cancellationToken));
        Assert.AreEqual(JsonValueKind.Null, returned.RootElement.GetProperty("activeTodoId").ValueKind);
        Assert.AreEqual(4, returned.RootElement.GetProperty("revision").GetInt64());
        Assert.AreEqual(JsonValueKind.Null, replayedReturn.RootElement.GetProperty("activeTodoId").ValueKind);
        Assert.AreEqual(4, replayedReturn.RootElement.GetProperty("revision").GetInt64());

        await using (var scope = factory.Services.CreateAsyncScope())
            Assert.AreEqual(1, await scope.ServiceProvider.GetRequiredService<WorkflowActivityWorkProcessor>().ProcessPendingAsync(cancellationToken));
        await using var returnedConnection = CreateConnection(factory);
        var returnedTodoId = await returnedConnection.ExecuteScalarAsync<Guid>("SELECT Id FROM fn_workflow_todo WHERE InstanceId=@instanceId AND StatusKey='active'", new { instanceId });

        await AssertReturnPersistenceAsync(
            factory, instanceId, firstStepId, secondStepId, returnIdempotencyKey, cancellationToken);
        await VerifyWorkflowOutboxAsync<WorkflowTodoAssignedIntegrationEvent>(
            factory,
            WorkflowNotificationIntegrationEventTypes.TodoAssigned,
            value => value.InstanceId == instanceId && value.TodoId == returnedTodoId,
            cancellationToken);

        using var approveReturned = await client.SendAsync(
            AuthorizedJson(HttpMethod.Post, $"/api/v1/workflow/todos/{returnedTodoId:D}/approve", identity.AccessToken, new
            {
                expectedRevision = 1,
                expectedFormRevision = 4,
                fieldPatch = new { decision = "approved-after-return" },
                comment = "continue after return",
                idempotencyKey = $"approve-{Guid.NewGuid():N}",
            }), cancellationToken);
        Assert.AreEqual(HttpStatusCode.OK, approveReturned.StatusCode,
            await approveReturned.Content.ReadAsStringAsync(cancellationToken));

        using var stableReplay = await client.SendAsync(
            AuthorizedJson(HttpMethod.Post, $"/api/v1/workflow/todos/{thirdTodoId:D}/return", identity.AccessToken, returnBody),
            cancellationToken);
        Assert.AreEqual(HttpStatusCode.OK, stableReplay.StatusCode,
            await stableReplay.Content.ReadAsStringAsync(cancellationToken));
        using var stable = JsonDocument.Parse(await stableReplay.Content.ReadAsStringAsync(cancellationToken));
        Assert.AreEqual(4, stable.RootElement.GetProperty("revision").GetInt64());
        Assert.AreEqual(JsonValueKind.Null, stable.RootElement.GetProperty("activeTodoId").ValueKind);
    }

    /// <summary>验收启动、办理、改派、取消、暂停/恢复以及 OpenAPI operationId。</summary>
    /// <param name="factory">当前数据库提供程序的 API 工厂。</param>
    /// <param name="cancellationToken">取消当前异步操作的令牌。</param>
    public static async Task VerifyStartAsync(
        FullNetApiFactory factory,
        CancellationToken cancellationToken = default)
    {
        await factory.InitializeAsync(cancellationToken);
        // 在原双库独占夹具中真实执行首轮及回绕后的空扫描，不额外创建数据库。
        await using (var scope = factory.Services.CreateAsyncScope())
        {
            var processor = ActivatorUtilities.CreateInstance<WorkflowTodoTimeoutProcessor>(
                scope.ServiceProvider,
                new WorkflowNotificationOutboxPublisher(scope.ServiceProvider.GetRequiredService<IOutboxWriter>()),
                new WorkflowTodoTimeoutScanCursor());
            Assert.AreEqual(0, await processor.ProcessDueAsync(cancellationToken));
            Assert.AreEqual(0, await processor.ProcessDueAsync(cancellationToken));
        }
        using var client = factory.CreateClientForHost("localhost");
        await VerifyOpenApiAsync(client, cancellationToken);
        var identity = await factory.CreateHostIdentityAsync(
            $"workflow-runtime-{Guid.NewGuid():N}",
            [
                WorkflowPermissions.FormsCreate,
                WorkflowPermissions.FormsPublish,
                WorkflowPermissions.DefinitionsCreate,
                WorkflowPermissions.DefinitionsPublish,
                WorkflowPermissions.InstancesStart,
                WorkflowPermissions.InstancesRead,
                WorkflowPermissions.InstancesCancel,
                WorkflowPermissions.InstancesPause,
                WorkflowPermissions.InstancesResume,
                WorkflowPermissions.InstancesRecover,
                WorkflowPermissions.TodosRead,
                WorkflowPermissions.TodosApprove,
                WorkflowPermissions.TodosReject,
                WorkflowPermissions.CcRead,
                WorkflowPermissions.CcMarkRead,
            ],
            cancellationToken);
        var versions = await PublishRuntimeAssetsAsync(client, identity.AccessToken, cancellationToken);
        var businessId = Guid.NewGuid().ToString("N");

        using var invalidInitialValue = await client.SendAsync(
            AuthorizedJson(HttpMethod.Post, "/api/v1/workflow/instances", identity.AccessToken, new
            {
                definitionVersionId = versions.DefinitionVersionId,
                businessType = "leave.request",
                businessId = Guid.NewGuid().ToString("N"),
                initialValues = new { reason = 42 },
                idempotencyKey = $"start-{Guid.NewGuid():N}",
            }), cancellationToken);
        Assert.AreEqual(HttpStatusCode.BadRequest, invalidInitialValue.StatusCode);

        var startIdempotencyKey = $"start-{Guid.NewGuid():N}";
        using var start = await client.SendAsync(
            AuthorizedJson(HttpMethod.Post, "/api/v1/workflow/instances", identity.AccessToken, new
            {
                definitionVersionId = versions.DefinitionVersionId,
                businessType = "leave.request",
                businessId,
                initialValues = new { reason = "annual leave", secret = "classified" },
                idempotencyKey = startIdempotencyKey,
            }),
            cancellationToken);

        Assert.AreEqual(HttpStatusCode.Created, start.StatusCode, await start.Content.ReadAsStringAsync(cancellationToken));
        using var started = JsonDocument.Parse(await start.Content.ReadAsStringAsync(cancellationToken));
        Assert.AreEqual(versions.DefinitionVersionId, started.RootElement.GetProperty("definitionVersionId").GetGuid());
        Assert.AreEqual(versions.FormVersionId, started.RootElement.GetProperty("formVersionId").GetGuid());
        Assert.AreEqual("active", started.RootElement.GetProperty("statusKey").GetString());
        var instanceId = started.RootElement.GetProperty("id").GetGuid();
        var todoId = started.RootElement.GetProperty("activeTodoId").GetGuid();

        using var startReplay = await client.SendAsync(
            AuthorizedJson(HttpMethod.Post, "/api/v1/workflow/instances", identity.AccessToken, new
            {
                definitionVersionId = versions.DefinitionVersionId,
                businessType = "leave.request",
                businessId,
                initialValues = new { reason = "annual leave", secret = "classified" },
                idempotencyKey = startIdempotencyKey,
            }), cancellationToken);
        Assert.AreEqual(HttpStatusCode.Created, startReplay.StatusCode,
            await startReplay.Content.ReadAsStringAsync(cancellationToken));
        using var replayedStart = JsonDocument.Parse(await startReplay.Content.ReadAsStringAsync(cancellationToken));
        Assert.AreEqual(started.RootElement.GetProperty("id").GetGuid(),
            replayedStart.RootElement.GetProperty("id").GetGuid());
        await VerifyWorkflowOutboxAsync<WorkflowTodoAssignedIntegrationEvent>(
            factory,
            WorkflowNotificationIntegrationEventTypes.TodoAssigned,
            value => value.InstanceId == instanceId && value.TodoId == todoId,
            cancellationToken);

        using var activeConflict = await client.SendAsync(
            AuthorizedJson(HttpMethod.Post, "/api/v1/workflow/instances", identity.AccessToken, new
            {
                definitionVersionId = versions.DefinitionVersionId,
                businessType = "leave.request",
                businessId,
                initialValues = new { reason = "annual leave" },
                idempotencyKey = $"start-{Guid.NewGuid():N}",
            }), cancellationToken);
        Assert.AreEqual(HttpStatusCode.Conflict, activeConflict.StatusCode);

        using var mine = await client.SendAsync(
            Authorized(HttpMethod.Get, "/api/v1/workflow/todos/mine", identity.AccessToken),
            cancellationToken);
        Assert.AreEqual(HttpStatusCode.OK, mine.StatusCode, await mine.Content.ReadAsStringAsync(cancellationToken));
        using var todos = JsonDocument.Parse(await mine.Content.ReadAsStringAsync(cancellationToken));
        var todo = todos.RootElement.GetProperty("items").EnumerateArray()
            .Single(item => item.GetProperty("id").GetGuid() == todoId);
        Assert.AreEqual("active", todo.GetProperty("statusKey").GetString());
        Assert.AreEqual(instanceId, todo.GetProperty("instanceId").GetGuid());

        using var todoDetail = await client.SendAsync(
            Authorized(HttpMethod.Get, $"/api/v1/workflow/todos/{todoId:D}/runtime", identity.AccessToken),
            cancellationToken);
        Assert.AreEqual(HttpStatusCode.OK, todoDetail.StatusCode,
            await todoDetail.Content.ReadAsStringAsync(cancellationToken));
        using var detail = JsonDocument.Parse(await todoDetail.Content.ReadAsStringAsync(cancellationToken));
        Assert.AreEqual(identity.UserId, detail.RootElement.GetProperty("assigneeUserId").GetGuid());
        Assert.AreEqual(versions.FormVersionId, detail.RootElement.GetProperty("formVersionId").GetGuid());
        var visibleSchemaJson = detail.RootElement.GetProperty("formSchema").GetRawText();
        var expectedSchemaHash = Convert.ToHexStringLower(
            SHA256.HashData(Encoding.UTF8.GetBytes(visibleSchemaJson)));
        Assert.AreEqual(expectedSchemaHash, detail.RootElement.GetProperty("formSchemaHash").GetString());
        Assert.AreEqual("annual leave",
            detail.RootElement.GetProperty("submission").GetProperty("reason").GetString());
        Assert.IsFalse(detail.RootElement.GetProperty("submission").TryGetProperty("secret", out _));
        var detailFields = detail.RootElement.GetProperty("formSchema").GetProperty("sections")[0]
            .GetProperty("fields").EnumerateArray()
            .Select(field => field.GetProperty("fieldKey").GetString()).ToArray();
        CollectionAssert.AreEquivalent(new[] { "reason", "decision" }, detailFields);
        Assert.AreEqual("readOnly",
            detail.RootElement.GetProperty("fieldPolicies").GetProperty("reason").GetString());
        Assert.AreEqual("required",
            detail.RootElement.GetProperty("fieldPolicies").GetProperty("decision").GetString());

        var other = await factory.CreateHostIdentityAsync(
            $"workflow-other-{Guid.NewGuid():N}",
            [
                WorkflowPermissions.TodosRead,
                WorkflowPermissions.TodosApprove,
                WorkflowPermissions.InstancesRead,
                WorkflowPermissions.CcRead,
                WorkflowPermissions.CcMarkRead,
            ],
            cancellationToken);
        using var forbidden = await client.SendAsync(
            AuthorizedJson(HttpMethod.Post, $"/api/v1/workflow/todos/{todoId:D}/approve", other.AccessToken,
                new
                {
                    expectedRevision = 1,
                    expectedFormRevision = 1,
                    fieldPatch = new Dictionary<string, object?>(),
                    comment = "not mine",
                    idempotencyKey = $"approve-{Guid.NewGuid():N}",
                }), cancellationToken);
        Assert.AreEqual(HttpStatusCode.Forbidden, forbidden.StatusCode);

        var reassignBusinessId = Guid.NewGuid().ToString("N");
        using var reassignStart = await client.SendAsync(
            AuthorizedJson(HttpMethod.Post, "/api/v1/workflow/instances", identity.AccessToken, new
            {
                definitionVersionId = versions.DefinitionVersionId,
                businessType = "leave.request",
                businessId = reassignBusinessId,
                initialValues = new { reason = "assignee unavailable" },
                idempotencyKey = $"start-{Guid.NewGuid():N}",
            }), cancellationToken);
        Assert.AreEqual(HttpStatusCode.Created, reassignStart.StatusCode,
            await reassignStart.Content.ReadAsStringAsync(cancellationToken));
        using var reassignStarted = JsonDocument.Parse(
            await reassignStart.Content.ReadAsStringAsync(cancellationToken));
        var reassignInstanceId = reassignStarted.RootElement.GetProperty("id").GetGuid();
        var originalReassignTodoId = reassignStarted.RootElement.GetProperty("activeTodoId").GetGuid();

        using var permissionDeniedReassign = await client.SendAsync(
            AuthorizedJson(HttpMethod.Post,
                $"/api/v1/workflow/instances/{reassignInstanceId:D}/reassign", other.AccessToken,
                new
                {
                    assigneeUserId = other.UserId,
                    todoId = originalReassignTodoId,
                    expectedTodoRevision = 1,
                    expectedRevision = 1,
                    reason = "missing recovery permission",
                    idempotencyKey = $"reassign-{Guid.NewGuid():N}",
                }), cancellationToken);
        Assert.AreEqual(HttpStatusCode.Forbidden, permissionDeniedReassign.StatusCode);

        var reassignIdempotencyKey = $"reassign-{Guid.NewGuid():N}";
        using var reassign = await client.SendAsync(
            AuthorizedJson(HttpMethod.Post,
                $"/api/v1/workflow/instances/{reassignInstanceId:D}/reassign", identity.AccessToken,
                new
                {
                    assigneeUserId = other.UserId,
                    todoId = originalReassignTodoId,
                    expectedTodoRevision = 1,
                    expectedRevision = 1,
                    reason = "审批人请假",
                    idempotencyKey = reassignIdempotencyKey,
                }), cancellationToken);
        Assert.AreEqual(HttpStatusCode.OK, reassign.StatusCode,
            await reassign.Content.ReadAsStringAsync(cancellationToken));
        using var reassigned = JsonDocument.Parse(await reassign.Content.ReadAsStringAsync(cancellationToken));
        Assert.AreEqual(2, reassigned.RootElement.GetProperty("revision").GetInt64());
        var reassignTodoId = reassigned.RootElement.GetProperty("activeTodoId").GetGuid();
        Assert.AreNotEqual(originalReassignTodoId, reassignTodoId);

        using var reassignReplay = await client.SendAsync(
            AuthorizedJson(HttpMethod.Post,
                $"/api/v1/workflow/instances/{reassignInstanceId:D}/reassign", identity.AccessToken,
                new
                {
                    assigneeUserId = other.UserId,
                    todoId = originalReassignTodoId,
                    expectedTodoRevision = 1,
                    expectedRevision = 1,
                    reason = "审批人请假",
                    idempotencyKey = reassignIdempotencyKey,
                }), cancellationToken);
        Assert.AreEqual(HttpStatusCode.OK, reassignReplay.StatusCode,
            await reassignReplay.Content.ReadAsStringAsync(cancellationToken));
        await VerifyWorkflowOutboxAsync<WorkflowTodoAssignedIntegrationEvent>(
            factory,
            WorkflowNotificationIntegrationEventTypes.TodoAssigned,
            value => value.InstanceId == reassignInstanceId &&
                     value.TodoId == reassignTodoId &&
                     value.RecipientUserId == other.UserId,
            cancellationToken);

        using var reassignedMine = await client.SendAsync(
            Authorized(HttpMethod.Get, "/api/v1/workflow/todos/mine", other.AccessToken),
            cancellationToken);
        Assert.AreEqual(HttpStatusCode.OK, reassignedMine.StatusCode,
            await reassignedMine.Content.ReadAsStringAsync(cancellationToken));
        using var reassignedTodos = JsonDocument.Parse(
            await reassignedMine.Content.ReadAsStringAsync(cancellationToken));
        Assert.IsTrue(reassignedTodos.RootElement.GetProperty("items").EnumerateArray().Any(item =>
            item.GetProperty("id").GetGuid() == reassignTodoId));

        await AssertDangerousPatchesRejectedAsync(
            client, identity.AccessToken, todoId, cancellationToken);

        var approveIdempotencyKey = $"approve-{Guid.NewGuid():N}";
        using var approve = await client.SendAsync(
            AuthorizedJson(HttpMethod.Post, $"/api/v1/workflow/todos/{todoId:D}/approve", identity.AccessToken,
                new
                {
                    expectedRevision = 1,
                    expectedFormRevision = 1,
                    fieldPatch = new { decision = "approved" },
                    comment = "approved",
                    idempotencyKey = approveIdempotencyKey,
                }), cancellationToken);
        Assert.AreEqual(HttpStatusCode.OK, approve.StatusCode, await approve.Content.ReadAsStringAsync(cancellationToken));
        using var approved = JsonDocument.Parse(await approve.Content.ReadAsStringAsync(cancellationToken));
        Assert.AreEqual("completed", approved.RootElement.GetProperty("statusKey").GetString());
        Assert.AreEqual(2, approved.RootElement.GetProperty("revision").GetInt64());

        using var replay = await client.SendAsync(
            AuthorizedJson(HttpMethod.Post, $"/api/v1/workflow/todos/{todoId:D}/approve", identity.AccessToken,
                new
                {
                    expectedRevision = 1,
                    expectedFormRevision = 1,
                    fieldPatch = new { decision = "approved" },
                    comment = "approved",
                    idempotencyKey = approveIdempotencyKey,
                }), cancellationToken);
        Assert.AreEqual(HttpStatusCode.OK, replay.StatusCode, await replay.Content.ReadAsStringAsync(cancellationToken));
        using var replayed = JsonDocument.Parse(await replay.Content.ReadAsStringAsync(cancellationToken));
        Assert.AreEqual(approved.RootElement.GetProperty("revision").GetInt64(),
            replayed.RootElement.GetProperty("revision").GetInt64());
        await VerifyWorkflowOutboxAsync<WorkflowInstanceCompletedIntegrationEvent>(
            factory,
            WorkflowNotificationIntegrationEventTypes.InstanceCompleted,
            value => value.InstanceId == instanceId,
            cancellationToken);

        using var readInstance = await client.SendAsync(
            Authorized(HttpMethod.Get, $"/api/v1/workflow/instances/{instanceId:D}", identity.AccessToken),
            cancellationToken);
        Assert.AreEqual(HttpStatusCode.OK, readInstance.StatusCode);
        using var instance = JsonDocument.Parse(await readInstance.Content.ReadAsStringAsync(cancellationToken));
        Assert.AreEqual("completed", instance.RootElement.GetProperty("statusKey").GetString());

        using var forbiddenInstance = await client.SendAsync(
            Authorized(HttpMethod.Get, $"/api/v1/workflow/instances/{instanceId:D}", other.AccessToken),
            cancellationToken);
        Assert.AreEqual(HttpStatusCode.Forbidden, forbiddenInstance.StatusCode);

        using var emptyMine = await client.SendAsync(
            Authorized(HttpMethod.Get, "/api/v1/workflow/todos/mine", identity.AccessToken),
            cancellationToken);
        using var remaining = JsonDocument.Parse(await emptyMine.Content.ReadAsStringAsync(cancellationToken));
        Assert.AreEqual(0, remaining.RootElement.GetProperty("items").GetArrayLength());

        await VerifyLinearMultiApprovalAsync(
            client, identity.AccessToken, versions.FormVersionId, cancellationToken);
        await VerifyExclusiveGatewayRuntimeAsync(
            client, identity.AccessToken, versions.FormVersionId, cancellationToken);
        await VerifyCcRuntimeAsync(
            client,
            identity.AccessToken,
            other.AccessToken,
            other.UserId,
            versions.FormVersionId,
            cancellationToken);

        using var reopen = await client.SendAsync(
            AuthorizedJson(HttpMethod.Post, "/api/v1/workflow/instances", identity.AccessToken, new
            {
                definitionVersionId = versions.DefinitionVersionId,
                businessType = "leave.request",
                businessId,
                initialValues = new { reason = "reopened request" },
                idempotencyKey = $"start-{Guid.NewGuid():N}",
            }), cancellationToken);
        Assert.AreEqual(HttpStatusCode.Created, reopen.StatusCode, await reopen.Content.ReadAsStringAsync(cancellationToken));
        using var reopened = JsonDocument.Parse(await reopen.Content.ReadAsStringAsync(cancellationToken));
        var reopenedTodoId = reopened.RootElement.GetProperty("activeTodoId").GetGuid();

        using var reject = await client.SendAsync(
            AuthorizedJson(HttpMethod.Post, $"/api/v1/workflow/todos/{reopenedTodoId:D}/reject", identity.AccessToken,
                new
                {
                    expectedRevision = 1,
                    expectedFormRevision = 1,
                    fieldPatch = new { decision = "rejected" },
                    comment = "rejected",
                    idempotencyKey = $"reject-{Guid.NewGuid():N}",
                }), cancellationToken);
        Assert.AreEqual(HttpStatusCode.OK, reject.StatusCode, await reject.Content.ReadAsStringAsync(cancellationToken));
        using var rejected = JsonDocument.Parse(await reject.Content.ReadAsStringAsync(cancellationToken));
        Assert.AreEqual("rejected", rejected.RootElement.GetProperty("statusKey").GetString());

        var reopenedInstanceId = reopened.RootElement.GetProperty("id").GetGuid();
        await VerifyWorkflowOutboxAsync<WorkflowInstanceRejectedIntegrationEvent>(
            factory,
            WorkflowNotificationIntegrationEventTypes.InstanceRejected,
            value => value.InstanceId == reopenedInstanceId,
            cancellationToken);
        using var logs = await client.SendAsync(
            Authorized(HttpMethod.Get,
                $"/api/v1/workflow/instances/{reopenedInstanceId:D}/execution-logs",
                identity.AccessToken), cancellationToken);
        Assert.AreEqual(HttpStatusCode.OK, logs.StatusCode,
            await logs.Content.ReadAsStringAsync(cancellationToken));
        using var executionLogs = JsonDocument.Parse(await logs.Content.ReadAsStringAsync(cancellationToken));
        CollectionAssert.AreEqual(
            new[] { "instance.start", "todo.reject" },
            executionLogs.RootElement.EnumerateArray()
                .Select(item => item.GetProperty("transitionKey").GetString()).ToArray());

        var cancelBusinessId = Guid.NewGuid().ToString("N");
        using var cancelStart = await client.SendAsync(
            AuthorizedJson(HttpMethod.Post, "/api/v1/workflow/instances", identity.AccessToken, new
            {
                definitionVersionId = versions.DefinitionVersionId,
                businessType = "leave.request",
                businessId = cancelBusinessId,
                initialValues = new { reason = "cancelled request" },
                idempotencyKey = $"start-{Guid.NewGuid():N}",
            }), cancellationToken);
        Assert.AreEqual(HttpStatusCode.Created, cancelStart.StatusCode,
            await cancelStart.Content.ReadAsStringAsync(cancellationToken));
        using var cancelStarted = JsonDocument.Parse(
            await cancelStart.Content.ReadAsStringAsync(cancellationToken));
        var cancelInstanceId = cancelStarted.RootElement.GetProperty("id").GetGuid();

        using var permissionDeniedCancel = await client.SendAsync(
            AuthorizedJson(HttpMethod.Post,
                $"/api/v1/workflow/instances/{cancelInstanceId:D}/cancel", other.AccessToken,
                new
                {
                    expectedRevision = 1,
                    reason = "missing action permission",
                    idempotencyKey = $"cancel-{Guid.NewGuid():N}",
                }), cancellationToken);
        Assert.AreEqual(HttpStatusCode.Forbidden, permissionDeniedCancel.StatusCode);

        var unrelatedCanceller = await factory.CreateHostIdentityAsync(
            $"workflow-canceller-{Guid.NewGuid():N}",
            [WorkflowPermissions.InstancesRead, WorkflowPermissions.InstancesCancel],
            cancellationToken);
        using var resourceDeniedCancel = await client.SendAsync(
            AuthorizedJson(HttpMethod.Post,
                $"/api/v1/workflow/instances/{cancelInstanceId:D}/cancel", unrelatedCanceller.AccessToken,
                new
                {
                    expectedRevision = 1,
                    reason = "not a participant",
                    idempotencyKey = $"cancel-{Guid.NewGuid():N}",
                }), cancellationToken);
        Assert.AreEqual(HttpStatusCode.Forbidden, resourceDeniedCancel.StatusCode);

        var cancelIdempotencyKey = $"cancel-{Guid.NewGuid():N}";
        using var cancel = await client.SendAsync(
            AuthorizedJson(HttpMethod.Post,
                $"/api/v1/workflow/instances/{cancelInstanceId:D}/cancel", identity.AccessToken,
                new
                {
                    expectedRevision = 1,
                    reason = "request withdrawn",
                    idempotencyKey = cancelIdempotencyKey,
                }), cancellationToken);
        Assert.AreEqual(HttpStatusCode.OK, cancel.StatusCode,
            await cancel.Content.ReadAsStringAsync(cancellationToken));
        using var cancelled = JsonDocument.Parse(await cancel.Content.ReadAsStringAsync(cancellationToken));
        Assert.AreEqual("cancelled", cancelled.RootElement.GetProperty("statusKey").GetString());
        Assert.AreEqual(2, cancelled.RootElement.GetProperty("revision").GetInt64());
        Assert.AreEqual(JsonValueKind.Null,
            cancelled.RootElement.GetProperty("activeTodoId").ValueKind);

        using var cancelReplay = await client.SendAsync(
            AuthorizedJson(HttpMethod.Post,
                $"/api/v1/workflow/instances/{cancelInstanceId:D}/cancel", identity.AccessToken,
                new
                {
                    expectedRevision = 1,
                    reason = "request withdrawn",
                    idempotencyKey = cancelIdempotencyKey,
                }), cancellationToken);
        Assert.AreEqual(HttpStatusCode.OK, cancelReplay.StatusCode,
            await cancelReplay.Content.ReadAsStringAsync(cancellationToken));
        await VerifyWorkflowOutboxAsync<WorkflowInstanceCancelledIntegrationEvent>(
            factory,
            WorkflowNotificationIntegrationEventTypes.InstanceCancelled,
            value => value.InstanceId == cancelInstanceId,
            cancellationToken);

        using var changedReplay = await client.SendAsync(
            AuthorizedJson(HttpMethod.Post,
                $"/api/v1/workflow/instances/{cancelInstanceId:D}/cancel", identity.AccessToken,
                new
                {
                    expectedRevision = 1,
                    reason = "different request",
                    idempotencyKey = cancelIdempotencyKey,
                }), cancellationToken);
        Assert.AreEqual(HttpStatusCode.Conflict, changedReplay.StatusCode);

        using var terminalCancel = await client.SendAsync(
            AuthorizedJson(HttpMethod.Post,
                $"/api/v1/workflow/instances/{cancelInstanceId:D}/cancel", identity.AccessToken,
                new
                {
                    expectedRevision = 2,
                    reason = "cancel twice",
                    idempotencyKey = $"cancel-{Guid.NewGuid():N}",
                }), cancellationToken);
        Assert.AreEqual(HttpStatusCode.Conflict, terminalCancel.StatusCode);

        using var cancelLogs = await client.SendAsync(
            Authorized(HttpMethod.Get,
                $"/api/v1/workflow/instances/{cancelInstanceId:D}/execution-logs",
                identity.AccessToken), cancellationToken);
        Assert.AreEqual(HttpStatusCode.OK, cancelLogs.StatusCode);
        using var cancellationLogs = JsonDocument.Parse(
            await cancelLogs.Content.ReadAsStringAsync(cancellationToken));
        CollectionAssert.AreEqual(
            new[] { "instance.start", "instance.cancel" },
            cancellationLogs.RootElement.EnumerateArray()
                .Select(item => item.GetProperty("transitionKey").GetString()).ToArray());

        await VerifyPauseResumeRecoverAsync(
            client, identity, other, versions, cancellationToken);

        var concurrentBusinessId = Guid.NewGuid().ToString("N");
        using var concurrentStart = await client.SendAsync(
            AuthorizedJson(HttpMethod.Post, "/api/v1/workflow/instances", identity.AccessToken, new
            {
                definitionVersionId = versions.DefinitionVersionId,
                businessType = "leave.request",
                businessId = concurrentBusinessId,
                initialValues = new { reason = "concurrent decision" },
                idempotencyKey = $"start-{Guid.NewGuid():N}",
            }), cancellationToken);
        Assert.AreEqual(HttpStatusCode.Created, concurrentStart.StatusCode);
        using var concurrentInstance = JsonDocument.Parse(
            await concurrentStart.Content.ReadAsStringAsync(cancellationToken));
        var concurrentInstanceId = concurrentInstance.RootElement.GetProperty("id").GetGuid();
        var concurrentTodoId = concurrentInstance.RootElement.GetProperty("activeTodoId").GetGuid();
        using var approveRequest = AuthorizedJson(
            HttpMethod.Post, $"/api/v1/workflow/todos/{concurrentTodoId:D}/approve", identity.AccessToken,
            new
            {
                expectedRevision = 1,
                expectedFormRevision = 1,
                fieldPatch = new { decision = "approved" },
                comment = "approve race",
                idempotencyKey = $"approve-{Guid.NewGuid():N}",
            });
        using var rejectRequest = AuthorizedJson(
            HttpMethod.Post, $"/api/v1/workflow/todos/{concurrentTodoId:D}/reject", identity.AccessToken,
            new
            {
                expectedRevision = 1,
                expectedFormRevision = 1,
                fieldPatch = new { decision = "rejected" },
                comment = "reject race",
                idempotencyKey = $"reject-{Guid.NewGuid():N}",
            });
        var decisions = await Task.WhenAll(
            client.SendAsync(approveRequest, cancellationToken),
            client.SendAsync(rejectRequest, cancellationToken));
        using var firstDecision = decisions[0];
        using var secondDecision = decisions[1];
        CollectionAssert.AreEquivalent(
            new[] { HttpStatusCode.OK, HttpStatusCode.Conflict },
            decisions.Select(response => response.StatusCode).ToArray());

        using var concurrentRead = await client.SendAsync(
            Authorized(HttpMethod.Get,
                $"/api/v1/workflow/instances/{concurrentInstanceId:D}", identity.AccessToken),
            cancellationToken);
        using var concurrentResult = JsonDocument.Parse(
            await concurrentRead.Content.ReadAsStringAsync(cancellationToken));
        CollectionAssert.Contains(
            new[] { "completed", "rejected" },
            concurrentResult.RootElement.GetProperty("statusKey").GetString());
        await VerifyRecoveryTasksAsync(factory, client, identity, versions, cancellationToken);
    }

    /// <summary>验收独立 Worker 扫描异常实例、生成恢复任务并在耗尽后安全暂停实例。</summary>
    /// <param name="factory">当前数据库提供程序的 API 工厂。</param>
    /// <param name="cancellationToken">取消当前异步操作的令牌。</param>
    public static async Task VerifyRecoveryWorkerAsync(
        FullNetApiFactory factory,
        CancellationToken cancellationToken = default)
    {
        await factory.InitializeAsync(cancellationToken).ConfigureAwait(false);
        using var client = factory.CreateClientForHost("localhost");
        var identity = await factory.CreateHostIdentityAsync(
            $"workflow-recovery-worker-{Guid.NewGuid():N}",
            [
                WorkflowPermissions.FormsCreate,
                WorkflowPermissions.FormsPublish,
                WorkflowPermissions.DefinitionsCreate,
                WorkflowPermissions.DefinitionsPublish,
                WorkflowPermissions.InstancesStart,
                WorkflowPermissions.InstancesRead,
                WorkflowPermissions.RecoveryTasksRead,
            ],
            cancellationToken).ConfigureAwait(false);
        var versions = await PublishRuntimeAssetsAsync(client, identity.AccessToken, cancellationToken)
            .ConfigureAwait(false);
        using var start = await client.SendAsync(
                AuthorizedJson(HttpMethod.Post, "/api/v1/workflow/instances", identity.AccessToken, new
                {
                    definitionVersionId = versions.DefinitionVersionId,
                    businessType = "leave.request",
                    businessId = Guid.NewGuid().ToString("N"),
                    initialValues = new { reason = "recovery worker integration" },
                    idempotencyKey = $"recovery-worker-{Guid.NewGuid():N}",
                }),
                cancellationToken)
            .ConfigureAwait(false);
        Assert.AreEqual(HttpStatusCode.Created, start.StatusCode,
            await start.Content.ReadAsStringAsync(cancellationToken).ConfigureAwait(false));
        using var started = JsonDocument.Parse(await start.Content.ReadAsStringAsync(cancellationToken)
            .ConfigureAwait(false));
        var instanceId = started.RootElement.GetProperty("id").GetGuid();
        var todoId = started.RootElement.GetProperty("activeTodoId").GetGuid();

        var now = DateTimeOffset.UtcNow;
        await using (var scope = factory.Services.CreateAsyncScope())
        {
            var command = scope.ServiceProvider.GetRequiredService<ICommandExecutor>();
            var closedTodo = await command.ExecuteAsync(
                    new SqlStatement(
                        "test.workflow.recovery_worker.close_abandoned_todo",
                        """
                        UPDATE fn_workflow_todo
                        SET StatusKey = 'completed',
                            CompletedAtUtc = @Now,
                            ResultActionKey = 'system'
                        WHERE Id = @TodoId
                          AND StatusKey = 'active'
                        """,
                        SqlDataScope.Global),
                    WorkflowSqlParameters.Create(("TodoId", todoId), ("Now", now)),
                    cancellationToken)
                .ConfigureAwait(false);
            Assert.AreEqual(1, closedTodo, "故障夹具必须关闭唯一的活动待办。");

            var expiredLease = await command.ExecuteAsync(
                    new SqlStatement(
                        "test.workflow.recovery_worker.expire_instance_lease",
                        """
                        UPDATE fn_workflow_instance
                        SET LeaseOwnerKey = 'abandoned-worker',
                            LeaseExpiresAtUtc = @ExpiredAtUtc
                        WHERE Id = @InstanceId
                          AND StatusKey = 'active'
                        """,
                        SqlDataScope.Global),
                    WorkflowSqlParameters.Create(
                        ("InstanceId", instanceId),
                        ("ExpiredAtUtc", now.AddMinutes(-1))),
                    cancellationToken)
                .ConfigureAwait(false);
            Assert.AreEqual(1, expiredLease, "故障夹具必须让实例租约过期。");
        }

        using var workerHost = await IntegrationWorkerHostFactory.BuildAsync(
                factory.Provider,
                factory.ConnectionString,
                new Dictionary<string, string?>
                {
                    ["Workflow:RecoveryWorker:BatchSize"] = "10",
                    ["Workflow:RecoveryWorker:PollMilliseconds"] = "100",
                    ["Workflow:RecoveryWorker:MaxAttempts"] = "1",
                    ["Workflow:RecoveryWorker:RetryDelaySeconds"] = "1",
                    ["Workflow:RecoveryWorker:RetryBackoffMode"] = "fixed",
                    ["Workflow:RecoveryWorker:RetryMaxDelaySeconds"] = "1",
                },
                "Full.NET.IntegrationTests.WorkflowRecovery.Worker",
                "WorkflowRecoveryHostedProcessor")
            .ConfigureAwait(false);
        await workerHost.StartAsync(cancellationToken).ConfigureAwait(false);
        try
        {
            var deadline = DateTimeOffset.UtcNow.AddSeconds(20);
            string? instanceStatus = null;
            var currentTaskItems = Array.Empty<(string Kind, string Status)>();
            while (DateTimeOffset.UtcNow < deadline)
            {
                using var tasksResponse = await client.SendAsync(
                        Authorized(HttpMethod.Get, "/api/v1/workflow/recovery-tasks?page=1&pageSize=100", identity.AccessToken),
                        cancellationToken)
                    .ConfigureAwait(false);
                Assert.AreEqual(HttpStatusCode.OK, tasksResponse.StatusCode,
                    await tasksResponse.Content.ReadAsStringAsync(cancellationToken).ConfigureAwait(false));
                using var tasks = JsonDocument.Parse(await tasksResponse.Content.ReadAsStringAsync(cancellationToken)
                    .ConfigureAwait(false));
                currentTaskItems = tasks.RootElement.GetProperty("items").EnumerateArray()
                    .Where(item => item.GetProperty("instanceId").GetGuid() == instanceId)
                    .Select(item => (
                        item.GetProperty("kindKey").GetString()!,
                        item.GetProperty("statusKey").GetString()!))
                    .ToArray();

                using var instanceResponse = await client.SendAsync(
                        Authorized(HttpMethod.Get, $"/api/v1/workflow/instances/{instanceId:D}", identity.AccessToken),
                        cancellationToken)
                    .ConfigureAwait(false);
                Assert.AreEqual(HttpStatusCode.OK, instanceResponse.StatusCode,
                    await instanceResponse.Content.ReadAsStringAsync(cancellationToken).ConfigureAwait(false));
                using var instance = JsonDocument.Parse(await instanceResponse.Content.ReadAsStringAsync(cancellationToken)
                    .ConfigureAwait(false));
                instanceStatus = instance.RootElement.GetProperty("statusKey").GetString();
                var taskKinds = currentTaskItems.Select(item => item.Kind).ToHashSet(StringComparer.Ordinal);
                var allRecoveryKindsPresent = taskKinds.Contains("expired_lease")
                    && taskKinds.Contains("stuck_instance")
                    && taskKinds.Contains("incomplete_step");
                var allTasksTerminal = currentTaskItems.Length > 0
                    && currentTaskItems.All(item => item.Status is "dead_lettered" or "succeeded");
                if (instanceStatus == "suspended"
                    && currentTaskItems.Any(item => item.Status == "dead_lettered")
                    && allRecoveryKindsPresent
                    && allTasksTerminal)
                {
                    break;
                }

                await Task.Delay(TimeSpan.FromMilliseconds(100), cancellationToken).ConfigureAwait(false);
            }

            Assert.AreEqual("suspended", instanceStatus, "恢复任务耗尽后必须暂停无法自动修复的实例。");
            Assert.IsTrue(currentTaskItems.Any(item => item.Status == "dead_lettered"));
            CollectionAssert.Contains(currentTaskItems.Select(item => item.Kind).ToArray(), "expired_lease");
            CollectionAssert.Contains(currentTaskItems.Select(item => item.Kind).ToArray(), "stuck_instance");
            CollectionAssert.Contains(currentTaskItems.Select(item => item.Kind).ToArray(), "incomplete_step");
            Assert.IsTrue(currentTaskItems.All(item => item.Status is "dead_lettered" or "succeeded"));
        }
        finally
        {
            await workerHost.StopAsync(cancellationToken).ConfigureAwait(false);
        }
    }

    /// <summary>
    /// 在种子租户内复验同意/拒绝、危险 Patch 422、旧修订 409、精确权限 403，以及禁止引用 Host 定义。
    /// </summary>
    public static async Task VerifyTenantScopeAsync(
        FullNetApiFactory factory,
        CancellationToken cancellationToken = default)
    {
        await factory.InitializeAsync(cancellationToken);
        // Host/Tenant 会话 Cookie 不能共用同一个 HttpClient，否则后一次上下文会覆盖先签发的 Bearer。
        using var hostClient = factory.CreateClientForHost("localhost");
        using var tenantClient = factory.CreateClientForHost("localhost");
        using var limitedClient = factory.CreateClientForHost("localhost");
        var hostAdminToken = await LoginAsHostAdminAsync(hostClient, cancellationToken);
        var tenantContext = await EnterAcmeTenantContextAsync(
            tenantClient,
            await LoginAsHostAdminAsync(tenantClient, cancellationToken),
            cancellationToken);
        var tenantAdminToken = tenantContext.AccessToken;
        var tenantId = tenantContext.Context.TenantId
            ?? throw new InvalidOperationException("租户上下文令牌缺少 TenantId。");
        var legacyTenantRecipientUserId = await CreateTenantRecipientCandidateAsync(
            factory, tenantId, cancellationToken);
        // 正向夹具经正式成员入口创建；旧直属账号和旧角色保留为反向边界。
        var tenantRecipientUserId = await ProvisionTenantRecipientCandidateAsync(tenantClient, tenantAdminToken, cancellationToken);
        var activeMemberUserId = await ProvisionTenantRecipientCandidateAsync(tenantClient, tenantAdminToken, cancellationToken);
        var hostOnlyRecipient = await factory.CreateHostIdentityAsync(
            $"workflow-host-only-{Guid.NewGuid():N}",
            [],
            cancellationToken);
        var activeHostRecipient = await factory.CreateHostIdentityAsync(
            $"workflow-tenant-member-{Guid.NewGuid():N}",
            [],
            cancellationToken);
        var inactiveRoleRecipient = await factory.CreateHostIdentityAsync(
            $"workflow-inactive-member-{Guid.NewGuid():N}",
            [],
            cancellationToken);
        var otherTenantRecipient = await factory.CreateHostIdentityAsync(
            $"workflow-other-tenant-{Guid.NewGuid():N}",
            [],
            cancellationToken);
        await AssignHostRecipientTenantRoleAsync(
            factory, activeHostRecipient.UserId, tenantId, true, cancellationToken);
        await AssignHostRecipientTenantRoleAsync(
            factory, inactiveRoleRecipient.UserId, tenantId, false, cancellationToken);
        await AssignHostRecipientTenantRoleAsync(
            factory, otherTenantRecipient.UserId, Guid.CreateVersion7(), true, cancellationToken);

        var hostVersions = await PublishRuntimeAssetsAsync(hostClient, hostAdminToken, cancellationToken);
        using var crossScopeStart = await tenantClient.SendAsync(
            AuthorizedJson(HttpMethod.Post, "/api/v1/workflow/instances", tenantAdminToken, new
            {
                definitionVersionId = hostVersions.DefinitionVersionId,
                businessType = "leave.request",
                businessId = Guid.NewGuid().ToString("N"),
                initialValues = new { reason = "must not bind host version" },
                idempotencyKey = $"start-{Guid.NewGuid():N}",
            }), cancellationToken);
        var crossScopeBody = await crossScopeStart.Content.ReadAsStringAsync(cancellationToken);
        Assert.AreEqual(HttpStatusCode.BadRequest, crossScopeStart.StatusCode, crossScopeBody);
        using var crossScopeProblem = JsonDocument.Parse(crossScopeBody);
        Assert.AreEqual(WorkflowErrorCodes.VersionNotPublished,
            crossScopeProblem.RootElement.GetProperty("code").GetString());

        var tenantVersions = await PublishRuntimeAssetsAsync(tenantClient, tenantAdminToken, cancellationToken);
        await AssertTenantRecipientDirectoryAsync(
            tenantClient,
            tenantAdminToken,
            tenantVersions.FormVersionId,
            tenantRecipientUserId,
            activeMemberUserId,
            [legacyTenantRecipientUserId, activeHostRecipient.UserId, hostOnlyRecipient.UserId, inactiveRoleRecipient.UserId, otherTenantRecipient.UserId],
            cancellationToken);
        using var start = await tenantClient.SendAsync(
            AuthorizedJson(HttpMethod.Post, "/api/v1/workflow/instances", tenantAdminToken, new
            {
                definitionVersionId = tenantVersions.DefinitionVersionId,
                businessType = "leave.request",
                businessId = Guid.NewGuid().ToString("N"),
                initialValues = new { reason = "tenant approved", secret = "classified" },
                idempotencyKey = $"start-{Guid.NewGuid():N}",
            }), cancellationToken);
        Assert.AreEqual(HttpStatusCode.Created, start.StatusCode,
            await start.Content.ReadAsStringAsync(cancellationToken));
        using var started = JsonDocument.Parse(await start.Content.ReadAsStringAsync(cancellationToken));
        var todoId = started.RootElement.GetProperty("activeTodoId").GetGuid();
        var instanceId = started.RootElement.GetProperty("id").GetGuid();

        using var hostRead = await hostClient.SendAsync(
            Authorized(HttpMethod.Get, $"/api/v1/workflow/instances/{instanceId:D}", hostAdminToken),
            cancellationToken);
        Assert.AreEqual(HttpStatusCode.NotFound, hostRead.StatusCode);

        await AssertDangerousPatchesRejectedAsync(tenantClient, tenantAdminToken, todoId, cancellationToken);

        using var approve = await tenantClient.SendAsync(
            AuthorizedJson(HttpMethod.Post, $"/api/v1/workflow/todos/{todoId:D}/approve", tenantAdminToken,
                new
                {
                    expectedRevision = 1,
                    expectedFormRevision = 1,
                    fieldPatch = new { decision = "approved" },
                    comment = "tenant approved",
                    idempotencyKey = $"approve-{Guid.NewGuid():N}",
                }), cancellationToken);
        Assert.AreEqual(HttpStatusCode.OK, approve.StatusCode,
            await approve.Content.ReadAsStringAsync(cancellationToken));
        using var approved = JsonDocument.Parse(await approve.Content.ReadAsStringAsync(cancellationToken));
        Assert.AreEqual("completed", approved.RootElement.GetProperty("statusKey").GetString());

        using var rejectStart = await tenantClient.SendAsync(
            AuthorizedJson(HttpMethod.Post, "/api/v1/workflow/instances", tenantAdminToken, new
            {
                definitionVersionId = tenantVersions.DefinitionVersionId,
                businessType = "leave.request",
                businessId = Guid.NewGuid().ToString("N"),
                initialValues = new { reason = "tenant rejected" },
                idempotencyKey = $"start-{Guid.NewGuid():N}",
            }), cancellationToken);
        Assert.AreEqual(HttpStatusCode.Created, rejectStart.StatusCode,
            await rejectStart.Content.ReadAsStringAsync(cancellationToken));
        using var rejectStarted = JsonDocument.Parse(
            await rejectStart.Content.ReadAsStringAsync(cancellationToken));
        var rejectTodoId = rejectStarted.RootElement.GetProperty("activeTodoId").GetGuid();
        using var reject = await tenantClient.SendAsync(
            AuthorizedJson(HttpMethod.Post, $"/api/v1/workflow/todos/{rejectTodoId:D}/reject", tenantAdminToken,
                new
                {
                    expectedRevision = 1,
                    expectedFormRevision = 1,
                    fieldPatch = new { decision = "rejected" },
                    comment = "tenant rejected",
                    idempotencyKey = $"reject-{Guid.NewGuid():N}",
                }), cancellationToken);
        Assert.AreEqual(HttpStatusCode.OK, reject.StatusCode,
            await reject.Content.ReadAsStringAsync(cancellationToken));
        using var rejected = JsonDocument.Parse(await reject.Content.ReadAsStringAsync(cancellationToken));
        Assert.AreEqual("rejected", rejected.RootElement.GetProperty("statusKey").GetString());

        using var staleStart = await tenantClient.SendAsync(
            AuthorizedJson(HttpMethod.Post, "/api/v1/workflow/instances", tenantAdminToken, new
            {
                definitionVersionId = tenantVersions.DefinitionVersionId,
                businessType = "leave.request",
                businessId = Guid.NewGuid().ToString("N"),
                initialValues = new { reason = "stale revision" },
                idempotencyKey = $"start-{Guid.NewGuid():N}",
            }), cancellationToken);
        using var staleStarted = JsonDocument.Parse(
            await staleStart.Content.ReadAsStringAsync(cancellationToken));
        var staleTodoId = staleStarted.RootElement.GetProperty("activeTodoId").GetGuid();
        using var firstApprove = await tenantClient.SendAsync(
            AuthorizedJson(HttpMethod.Post, $"/api/v1/workflow/todos/{staleTodoId:D}/approve", tenantAdminToken,
                new
                {
                    expectedRevision = 1,
                    expectedFormRevision = 1,
                    fieldPatch = new { decision = "first" },
                    comment = "authoritative",
                    idempotencyKey = $"approve-{Guid.NewGuid():N}",
                }), cancellationToken);
        Assert.AreEqual(HttpStatusCode.OK, firstApprove.StatusCode);
        using var staleApprove = await tenantClient.SendAsync(
            AuthorizedJson(HttpMethod.Post, $"/api/v1/workflow/todos/{staleTodoId:D}/approve", tenantAdminToken,
                new
                {
                    expectedRevision = 1,
                    expectedFormRevision = 1,
                    fieldPatch = new { decision = "stale" },
                    comment = "stale",
                    idempotencyKey = $"approve-{Guid.NewGuid():N}",
                }), cancellationToken);
        Assert.AreEqual(HttpStatusCode.Conflict, staleApprove.StatusCode);

        var limitedTenantToken = await EnterAcmeTenantWithRolePermissionsAsync(
            limitedClient,
            [
                WorkflowPermissions.FormsRead,
                WorkflowPermissions.FormsCreate,
                WorkflowPermissions.FormsPublish,
                WorkflowPermissions.DefinitionsRead,
                WorkflowPermissions.DefinitionsCreate,
                WorkflowPermissions.DefinitionsPublish,
                WorkflowPermissions.InstancesRead,
                WorkflowPermissions.InstancesStart,
                WorkflowPermissions.TodosRead,
            ],
            cancellationToken);
        var limitedVersions = await PublishRuntimeAssetsAsync(limitedClient, limitedTenantToken, cancellationToken);
        using var limitedStart = await limitedClient.SendAsync(
            AuthorizedJson(HttpMethod.Post, "/api/v1/workflow/instances", limitedTenantToken, new
            {
                definitionVersionId = limitedVersions.DefinitionVersionId,
                businessType = "leave.request",
                businessId = Guid.NewGuid().ToString("N"),
                initialValues = new { reason = "limited tenant" },
                idempotencyKey = $"start-{Guid.NewGuid():N}",
            }), cancellationToken);
        Assert.AreEqual(HttpStatusCode.Created, limitedStart.StatusCode,
            await limitedStart.Content.ReadAsStringAsync(cancellationToken));
        using var limitedStarted = JsonDocument.Parse(
            await limitedStart.Content.ReadAsStringAsync(cancellationToken));
        var limitedTodoId = limitedStarted.RootElement.GetProperty("activeTodoId").GetGuid();
        using var forbiddenApprove = await limitedClient.SendAsync(
            AuthorizedJson(HttpMethod.Post, $"/api/v1/workflow/todos/{limitedTodoId:D}/approve", limitedTenantToken,
                new
                {
                    expectedRevision = 1,
                    expectedFormRevision = 1,
                    fieldPatch = new { decision = "bypass" },
                    comment = "must be forbidden",
                    idempotencyKey = $"approve-{Guid.NewGuid():N}",
                }), cancellationToken);
        Assert.AreEqual(HttpStatusCode.Forbidden, forbiddenApprove.StatusCode);
        using var forbiddenProblem = JsonDocument.Parse(
            await forbiddenApprove.Content.ReadAsStringAsync(cancellationToken));
        Assert.AreEqual("authorization.permission_denied",
            forbiddenProblem.RootElement.GetProperty("code").GetString());
    }

    /// <summary>
    /// Enforced 阶段下，租户作用域 Workflow 变更（表单/定义/启动）须具备 <c>feature.workflow</c> 绑定。
    /// 资产在切换 Enforced 前发布，以便单独验证启动门禁。
    /// </summary>
    public static async Task VerifyEnforcedTenantWorkflowStartRequiresFeatureBindingAsync(
        FullNetApiFactory factory,
        CancellationToken cancellationToken = default)
    {
        await factory.InitializeAsync(cancellationToken);
        using var hostClient = factory.CreateClientForHost("localhost");
        using var tenantClient = factory.CreateClientForHost("localhost");
        var hostAdminToken = await LoginAsHostAdminAsync(hostClient, cancellationToken);
        var tenantContext = await EnterAcmeTenantContextAsync(
            tenantClient,
            await LoginAsHostAdminAsync(tenantClient, cancellationToken),
            cancellationToken);
        var tenantAdminToken = tenantContext.AccessToken;
        var tenantId = tenantContext.Context.TenantId
            ?? throw new InvalidOperationException("租户上下文令牌缺少 TenantId。");

        var tenantVersions = await PublishRuntimeAssetsAsync(tenantClient, tenantAdminToken, cancellationToken);

        var phase = await GetEntitlementEnforcementPhaseAsync(hostClient, hostAdminToken, cancellationToken);
        Assert.IsNotNull(phase);
        var enforced = await PutEntitlementEnforcementPhaseAsync(
            hostClient,
            hostAdminToken,
            TenantEntitlementEnforcementPhases.Enforced,
            phase!.Version,
            cancellationToken);
        Assert.AreEqual(TenantEntitlementEnforcementPhases.Enforced, enforced!.Phase);

        var workflowCatalogId = await FindEntitlementCatalogIdAsync(
            hostClient,
            hostAdminToken,
            TenantEntitlementCatalogCodes.Workflow,
            cancellationToken);

        using var deniedFormCreate = await tenantClient.SendAsync(
            AuthorizedJson(HttpMethod.Post, "/api/v1/workflow/forms", tenantAdminToken, new
            {
                formKey = $"entitlement.{Guid.NewGuid():N}",
                draft = new
                {
                    schemaVersion = 1,
                    adapterVersion = 1,
                    sections = new[]
                    {
                        new
                        {
                            sectionKey = "main",
                            fields = new[]
                            {
                                new
                                {
                                    fieldKey = "reason",
                                    fieldTypeKey = "text",
                                    required = true,
                                    constraints = new Dictionary<string, object?>(),
                                },
                            },
                        },
                    },
                },
            }), cancellationToken);
        Assert.AreEqual(HttpStatusCode.UnprocessableEntity, deniedFormCreate.StatusCode,
            await deniedFormCreate.Content.ReadAsStringAsync(cancellationToken));
        using var deniedFormProblem = JsonDocument.Parse(
            await deniedFormCreate.Content.ReadAsStringAsync(cancellationToken));
        Assert.AreEqual(
            TenancyErrorCodes.EntitlementFeatureNotGranted,
            deniedFormProblem.RootElement.GetProperty("code").GetString());

        using var deniedStart = await tenantClient.SendAsync(
            AuthorizedJson(HttpMethod.Post, "/api/v1/workflow/instances", tenantAdminToken, new
            {
                definitionVersionId = tenantVersions.DefinitionVersionId,
                businessType = "leave.request",
                businessId = Guid.NewGuid().ToString("N"),
                initialValues = new { reason = "entitlement gate" },
                idempotencyKey = $"start-{Guid.NewGuid():N}",
            }), cancellationToken);
        Assert.AreEqual(HttpStatusCode.UnprocessableEntity, deniedStart.StatusCode);
        using var deniedProblem = JsonDocument.Parse(
            await deniedStart.Content.ReadAsStringAsync(cancellationToken));
        Assert.AreEqual(
            TenancyErrorCodes.EntitlementFeatureNotGranted,
            deniedProblem.RootElement.GetProperty("code").GetString());

        using var bindRequest = AuthorizedJson(
            HttpMethod.Post,
            $"/api/v1/tenancy/tenants/{tenantId:D}/entitlements",
            hostAdminToken,
            new CreateTenantEntitlementBindingRequest(
                workflowCatalogId,
                DateTimeOffset.UtcNow.AddMinutes(-5),
                null,
                null));
        using var bindResponse = await hostClient.SendAsync(bindRequest, cancellationToken);
        Assert.AreEqual(HttpStatusCode.OK, bindResponse.StatusCode,
            await bindResponse.Content.ReadAsStringAsync(cancellationToken));

        using var allowedStart = await tenantClient.SendAsync(
            AuthorizedJson(HttpMethod.Post, "/api/v1/workflow/instances", tenantAdminToken, new
            {
                definitionVersionId = tenantVersions.DefinitionVersionId,
                businessType = "leave.request",
                businessId = Guid.NewGuid().ToString("N"),
                initialValues = new { reason = "entitlement granted" },
                idempotencyKey = $"start-{Guid.NewGuid():N}",
            }), cancellationToken);
        Assert.AreEqual(HttpStatusCode.Created, allowedStart.StatusCode,
            await allowedStart.Content.ReadAsStringAsync(cancellationToken));
    }

    private static async Task<TenantEntitlementEnforcementResponse?> GetEntitlementEnforcementPhaseAsync(
        HttpClient client,
        string token,
        CancellationToken cancellationToken)
    {
        using var getRequest = Authorized(
            HttpMethod.Get,
            "/api/v1/tenancy/settings/entitlement-enforcement",
            token);
        using var getResponse = await client.SendAsync(getRequest, cancellationToken);
        Assert.AreEqual(HttpStatusCode.OK, getResponse.StatusCode);
        return await getResponse.Content.ReadFromJsonAsync<TenantEntitlementEnforcementResponse>(
            cancellationToken);
    }

    private static async Task<TenantEntitlementEnforcementResponse?> PutEntitlementEnforcementPhaseAsync(
        HttpClient client,
        string token,
        string phase,
        int version,
        CancellationToken cancellationToken)
    {
        using var putRequest = AuthorizedJson(
            HttpMethod.Put,
            "/api/v1/tenancy/settings/entitlement-enforcement",
            token,
            new UpdateTenantEntitlementEnforcementRequest(phase, version));
        using var putResponse = await client.SendAsync(putRequest, cancellationToken);
        Assert.AreEqual(HttpStatusCode.OK, putResponse.StatusCode);
        return await putResponse.Content.ReadFromJsonAsync<TenantEntitlementEnforcementResponse>(
            cancellationToken);
    }

    private static async Task<Guid> FindEntitlementCatalogIdAsync(
        HttpClient client,
        string token,
        string code,
        CancellationToken cancellationToken)
    {
        using var listRequest = Authorized(HttpMethod.Get, "/api/v1/tenancy/entitlements/catalog", token);
        using var listResponse = await client.SendAsync(listRequest, cancellationToken);
        Assert.AreEqual(HttpStatusCode.OK, listResponse.StatusCode);
        var catalog = await listResponse.Content.ReadFromJsonAsync<
            IReadOnlyList<TenantEntitlementCatalogResponse>>(cancellationToken);
        Assert.IsNotNull(catalog);
        var entry = catalog!.Single(item =>
            string.Equals(item.Code, code, StringComparison.Ordinal));
        return entry.Id;
    }

    private static async Task AssertDangerousPatchesRejectedAsync(
        HttpClient client,
        string token,
        Guid todoId,
        CancellationToken cancellationToken)
    {
        using var invalidTypePatch = await client.SendAsync(
            AuthorizedJson(HttpMethod.Post, $"/api/v1/workflow/todos/{todoId:D}/approve", token,
                new
                {
                    expectedRevision = 1,
                    expectedFormRevision = 1,
                    fieldPatch = new { reason = 42 },
                    comment = "invalid type",
                    idempotencyKey = $"approve-{Guid.NewGuid():N}",
                }), cancellationToken);
        Assert.AreEqual(HttpStatusCode.UnprocessableEntity, invalidTypePatch.StatusCode);

        using var readOnlyPatch = await client.SendAsync(
            AuthorizedJson(HttpMethod.Post, $"/api/v1/workflow/todos/{todoId:D}/approve", token,
                new
                {
                    expectedRevision = 1,
                    expectedFormRevision = 1,
                    fieldPatch = new { reason = "changed" },
                    comment = "read only",
                    idempotencyKey = $"approve-{Guid.NewGuid():N}",
                }), cancellationToken);
        Assert.AreEqual(HttpStatusCode.UnprocessableEntity, readOnlyPatch.StatusCode);

        using var hiddenPatch = await client.SendAsync(
            AuthorizedJson(HttpMethod.Post, $"/api/v1/workflow/todos/{todoId:D}/approve", token,
                new
                {
                    expectedRevision = 1,
                    expectedFormRevision = 1,
                    fieldPatch = new { secret = "exposed" },
                    comment = "hidden patch",
                    idempotencyKey = $"approve-{Guid.NewGuid():N}",
                }), cancellationToken);
        Assert.AreEqual(HttpStatusCode.UnprocessableEntity, hiddenPatch.StatusCode);

        using var missingRequiredPatch = await client.SendAsync(
            AuthorizedJson(HttpMethod.Post, $"/api/v1/workflow/todos/{todoId:D}/approve", token,
                new
                {
                    expectedRevision = 1,
                    expectedFormRevision = 1,
                    fieldPatch = new Dictionary<string, object?>(),
                    comment = "missing required decision",
                    idempotencyKey = $"approve-{Guid.NewGuid():N}",
                }), cancellationToken);
        Assert.AreEqual(HttpStatusCode.UnprocessableEntity, missingRequiredPatch.StatusCode);

        using var invalidPatch = await client.SendAsync(
            AuthorizedJson(HttpMethod.Post, $"/api/v1/workflow/todos/{todoId:D}/approve", token,
                new
                {
                    expectedRevision = 1,
                    expectedFormRevision = 1,
                    fieldPatch = new { injected = "forbidden" },
                    comment = "invalid patch",
                    idempotencyKey = $"approve-{Guid.NewGuid():N}",
                }), cancellationToken);
        Assert.AreEqual(HttpStatusCode.UnprocessableEntity, invalidPatch.StatusCode);
        using var problem = JsonDocument.Parse(await invalidPatch.Content.ReadAsStringAsync(cancellationToken));
        Assert.AreEqual(WorkflowErrorCodes.SchemaInvalid, problem.RootElement.GetProperty("code").GetString());
    }

    private static async Task<string> LoginAsHostAdminAsync(
        HttpClient client,
        CancellationToken cancellationToken)
    {
        using var loginRequest = new HttpRequestMessage(HttpMethod.Post, "/api/v1/auth/login")
        {
            Content = JsonContent.Create(new LoginRequest("admin", FullNetApiFactory.TestPassword)),
        };
        loginRequest.Headers.Add("Origin", "http://localhost");
        using var loginResponse = await client.SendAsync(loginRequest, cancellationToken);
        Assert.AreEqual(HttpStatusCode.OK, loginResponse.StatusCode);
        var loginToken = await loginResponse.Content.ReadFromJsonAsync<TokenResponse>(cancellationToken);
        Assert.IsNotNull(loginToken);
        return loginToken.AccessToken;
    }

    private static async Task<string> EnterAcmeTenantWithRolePermissionsAsync(
        HttpClient client,
        IReadOnlyCollection<string> workflowPermissions,
        CancellationToken cancellationToken)
    {
        var hostAdminToken = await LoginAsHostAdminAsync(client, cancellationToken);
        var roleCode = $"wf-bound-{Guid.NewGuid():N}".ToLowerInvariant();
        var username = $"wf-bound-{Guid.NewGuid():N}".ToLowerInvariant();
        var rolePermissions = new[]
            {
                "platform.dashboard.read",
                "tenancy.tenants.read",
                "tenancy.tenants.switch",
            }
            .Concat(workflowPermissions)
            .Distinct(StringComparer.Ordinal)
            .ToArray();

        using var createRoleResponse = await client.SendAsync(
            AuthorizedJson(HttpMethod.Post, "/api/v1/identity/roles", hostAdminToken,
                new CreateHostRoleRequest(roleCode, "工作流租户动作边界角色")),
            cancellationToken);
        Assert.AreEqual(HttpStatusCode.Created, createRoleResponse.StatusCode);
        var createdRole = await createRoleResponse.Content
            .ReadFromJsonAsync<HostRoleResponse>(cancellationToken);
        Assert.IsNotNull(createdRole);

        using var updatePermissionsResponse = await client.SendAsync(
            AuthorizedJson(HttpMethod.Put, $"/api/v1/identity/roles/{createdRole.Id:D}/permissions", hostAdminToken,
                new ReplaceHostRolePermissionsRequest(rolePermissions, createdRole.Version)),
            cancellationToken);
        Assert.AreEqual(HttpStatusCode.OK, updatePermissionsResponse.StatusCode);

        using var createUserResponse = await client.SendAsync(
            AuthorizedJson(HttpMethod.Post, "/api/v1/identity/users", hostAdminToken,
                new CreateHostUserRequest(username, "工作流租户动作边界用户", FullNetApiFactory.TestPassword)),
            cancellationToken);
        Assert.AreEqual(HttpStatusCode.Created, createUserResponse.StatusCode);
        var createdUser = await createUserResponse.Content
            .ReadFromJsonAsync<HostUserResponse>(cancellationToken);
        Assert.IsNotNull(createdUser);

        using var getRolesRequest = Authorized(
            HttpMethod.Get, $"/api/v1/identity/users/{createdUser.Id:D}/roles", hostAdminToken);
        using var getRolesResponse = await client.SendAsync(getRolesRequest, cancellationToken);
        Assert.AreEqual(HttpStatusCode.OK, getRolesResponse.StatusCode);
        var userRoles = await getRolesResponse.Content
            .ReadFromJsonAsync<HostUserRolesResponse>(cancellationToken);
        Assert.IsNotNull(userRoles);

        using var assignRoleResponse = await client.SendAsync(
            AuthorizedJson(HttpMethod.Put, $"/api/v1/identity/users/{createdUser.Id:D}/roles", hostAdminToken,
                new ReplaceHostUserRolesRequest([createdRole.Id], userRoles.Version)),
            cancellationToken);
        Assert.AreEqual(HttpStatusCode.OK, assignRoleResponse.StatusCode);

        var hostAccessToken = await IntegrationTestAuthHelper.LoginAsHostUserAsync(
            client,
            username,
            cancellationToken: cancellationToken);
        return await EnterAcmeTenantAsync(client, hostAccessToken, cancellationToken);
    }

    private static async Task<string> EnterAcmeTenantAsync(
        HttpClient client,
        string hostAccessToken,
        CancellationToken cancellationToken)
    {
        var entered = await EnterAcmeTenantContextAsync(client, hostAccessToken, cancellationToken);
        return entered.AccessToken;
    }

    /// <summary>进入种子租户并返回服务端确认的完整租户上下文。</summary>
    /// <param name="client">保留当前登录会话 Cookie 的测试客户端。</param>
    /// <param name="hostAccessToken">Host 上下文访问令牌。</param>
    /// <param name="cancellationToken">测试取消令牌。</param>
    /// <returns>新签发的租户令牌及其可信上下文摘要。</returns>
    private static async Task<TenantContextTokenResponse> EnterAcmeTenantContextAsync(
        HttpClient client,
        string hostAccessToken,
        CancellationToken cancellationToken)
    {
        using var availableRequest = Authorized(HttpMethod.Get, "/api/v1/tenancy/available", hostAccessToken);
        using var availableResponse = await client.SendAsync(availableRequest, cancellationToken);
        Assert.AreEqual(HttpStatusCode.OK, availableResponse.StatusCode);
        var available = await availableResponse.Content
            .ReadFromJsonAsync<TenantContextSummary[]>(cancellationToken);
        Assert.IsNotNull(available);
        var acme = available.Single(tenant => tenant.Identifier == "acme");

        using var enterRequest = AuthorizedJson(
            HttpMethod.Put, "/api/v1/tenancy/context", hostAccessToken, new ChangeTenantContextRequest(acme.Id));
        using var enterResponse = await client.SendAsync(enterRequest, cancellationToken);
        Assert.AreEqual(HttpStatusCode.OK, enterResponse.StatusCode);
        var entered = await enterResponse.Content
            .ReadFromJsonAsync<TenantContextTokenResponse>(cancellationToken);
        Assert.IsNotNull(entered);
        return entered;
    }

    /// <summary>经真实 Tenant 成员 Provision 入口建立无旧租户角色的正向审批候选。</summary>
    private static async Task<Guid> ProvisionTenantRecipientCandidateAsync(
        HttpClient client, string token, CancellationToken cancellationToken)
    {
        using var response = await client.SendAsync(AuthorizedJson(HttpMethod.Post,
            "/api/v1/identity/tenant-members/provision", token,
            new ProvisionTenantMemberRequest($"wf-member-{Guid.NewGuid():N}", "现代审批成员",
                "FullNet!2026Integration", TenantMemberRoles.Member, null)), cancellationToken).ConfigureAwait(false);
        Assert.AreEqual(HttpStatusCode.OK, response.StatusCode, await response.Content.ReadAsStringAsync(cancellationToken).ConfigureAwait(false));
        var member = await response.Content.ReadFromJsonAsync<TenantMemberResponse>(cancellationToken).ConfigureAwait(false);
        Assert.IsNotNull(member);
        return member.UserId;
    }

    /// <summary>保留无现代成员关系的旧直属账号，验证历史身份不能充当活动成员。</summary>
    /// <param name="factory">当前数据库提供程序对应的 API 工厂。</param>
    /// <param name="tenantId">旧账号所属租户标识。</param>
    /// <param name="cancellationToken">测试取消令牌。</param>
    /// <returns>用于反向验证的旧账号标识。</returns>
    private static async Task<Guid> CreateTenantRecipientCandidateAsync(
        FullNetApiFactory factory,
        Guid tenantId,
        CancellationToken cancellationToken)
    {
        var now = DateTimeOffset.UtcNow;
        var userId = Guid.CreateVersion7();
        var suffix = userId.ToString("N");
        var scopeKey = $"tenant:{tenantId:N}";
        await using var scope = factory.Services.CreateAsyncScope();
        var currentTenant = scope.ServiceProvider.GetRequiredService<CurrentTenantAccessor>();
        currentTenant.SetHost();
        try
        {
            var command = scope.ServiceProvider.GetRequiredService<ICommandExecutor>();

            // 身份主数据只能经 Host 控制面写入；运行时候选查询仍必须依赖请求中的可信 Tenant 上下文。
            await command.ExecuteAsync(
                IdentitySql.InsertUser,
                new IdentityUserRecord(
                    userId,
                    tenantId,
                    scopeKey,
                    $"tenant-recipient-{suffix}",
                    $"TENANT-RECIPIENT-{suffix.ToUpperInvariant()}",
                    "租户审批候选人",
                    "unused",
                    true,
                    0,
                    null,
                    Guid.NewGuid().ToString("N"),
                    now,
                    null,
                    1),
                cancellationToken);
            return userId;
        }
        finally
        {
            currentTenant.Clear();
        }
    }

    /// <summary>给 Host 用户写入一个用于候选目录验收的租户角色关系。</summary>
    /// <param name="factory">当前数据库提供程序对应的 API 工厂。</param>
    /// <param name="userId">待授予角色的 Host 用户标识。</param>
    /// <param name="tenantId">角色归属租户标识。</param>
    /// <param name="isActive">角色是否处于活动状态。</param>
    /// <param name="cancellationToken">测试取消令牌。</param>
    private static async Task AssignHostRecipientTenantRoleAsync(
        FullNetApiFactory factory,
        Guid userId,
        Guid tenantId,
        bool isActive,
        CancellationToken cancellationToken)
    {
        var roleId = Guid.CreateVersion7();
        var scopeKey = $"tenant:{tenantId:N}";
        var now = DateTimeOffset.UtcNow;
        await using var scope = factory.Services.CreateAsyncScope();
        var currentTenant = scope.ServiceProvider.GetRequiredService<CurrentTenantAccessor>();
        currentTenant.SetHost();
        try
        {
            var command = scope.ServiceProvider.GetRequiredService<ICommandExecutor>();

            // 旧角色不足以证明现行成员资格；保留活动、停用和其他租户旧关系验证失败关闭。
            await command.ExecuteAsync(
                IdentitySql.InsertRole,
                new InsertIdentityRole(
                    roleId,
                    tenantId,
                    scopeKey,
                    $"workflow-recipient-{roleId:N}",
                    "工作流候选角色",
                    false,
                    isActive,
                    false,
                    RoleDataScopeKinds.All,
                    now,
                    null,
                    1),
                cancellationToken);
            await command.ExecuteAsync(
                IdentitySql.EnsureUserRole,
                new IdentityUserRole(userId, roleId),
                cancellationToken);
        }
        finally
        {
            currentTenant.Clear();
        }
    }

    /// <summary>验证租户候选目录和发布校验共享同一身份边界。</summary>
    /// <param name="client">处于租户上下文的测试客户端。</param>
    /// <param name="token">具备工作流定义读写权限的租户令牌。</param>
    /// <param name="formVersionId">发布定义时绑定的租户表单版本。</param>
    /// <param name="tenantRecipientUserId">当前租户的有效候选用户。</param>
    /// <param name="activeHostRecipientUserId">通过成员入口建立的当前租户活动共享 Host 账号。</param>
    /// <param name="invalidRecipientUserIds">旧直属账号、仅有旧角色、Host-only 或其他租户关系等无效用户。</param>
    /// <param name="cancellationToken">测试取消令牌。</param>
    private static async Task AssertTenantRecipientDirectoryAsync(
        HttpClient client,
        string token,
        Guid formVersionId,
        Guid tenantRecipientUserId,
        Guid activeHostRecipientUserId,
        IReadOnlyCollection<Guid> invalidRecipientUserIds,
        CancellationToken cancellationToken)
    {
        using var candidates = await client.SendAsync(
            Authorized(HttpMethod.Get,
                "/api/v1/workflow/definitions/recipient-candidates?page=1&pageSize=100",
                token),
            cancellationToken);
        Assert.AreEqual(HttpStatusCode.OK, candidates.StatusCode,
            await candidates.Content.ReadAsStringAsync(cancellationToken));
        using var candidatePage = JsonDocument.Parse(
            await candidates.Content.ReadAsStringAsync(cancellationToken));
        var candidateIds = candidatePage.RootElement.GetProperty("items")
            .EnumerateArray()
            .Select(item => item.GetProperty("id").GetGuid())
            .ToArray();
        CollectionAssert.Contains(candidateIds, tenantRecipientUserId);
        CollectionAssert.Contains(candidateIds, activeHostRecipientUserId);
        foreach (var invalidRecipientUserId in invalidRecipientUserIds)
        {
            CollectionAssert.DoesNotContain(candidateIds, invalidRecipientUserId);
        }

        // 先证明无旧角色的现代成员能发布，再逐一验证旧关系不能代替成员资格。
        _ = await PublishCcDefinitionAsync(
            client, token, tenantRecipientUserId, formVersionId, cancellationToken);
        _ = await PublishCcDefinitionAsync(
            client, token, activeHostRecipientUserId, formVersionId, cancellationToken);
        var fieldPolicies = new Dictionary<string, string>
        {
            ["reason"] = "readOnly",
            ["secret"] = "hidden",
            ["decision"] = "required",
        };
        foreach (var invalidRecipientUserId in invalidRecipientUserIds)
        {
            using var create = await client.SendAsync(
                AuthorizedJson(HttpMethod.Post, "/api/v1/workflow/definitions", token, new
                {
                    definitionKey = $"runtime.invalid-tenant-cc.{Guid.NewGuid():N}",
                    draft = new
                    {
                        schemaVersion = 1,
                        nodes = new object[]
                        {
                            new { nodeKey = "start", nodeTypeKey = "start", nodeSchemaVersion = 1,
                                config = new { nextNodeKeys = new[] { "notify" } } },
                            new { nodeKey = "notify", nodeTypeKey = "notify.cc", nodeSchemaVersion = 1,
                                config = new { nextNodeKeys = new[] { "approve" }, recipientUserIds = new[] { invalidRecipientUserId } } },
                            new { nodeKey = "approve", nodeTypeKey = "human.approval", nodeSchemaVersion = 1,
                                config = new { nextNodeKeys = new[] { "end" }, fieldPolicies } },
                            new { nodeKey = "end", nodeTypeKey = "end", nodeSchemaVersion = 1,
                                config = new { nextNodeKeys = Array.Empty<string>() } },
                        },
                    },
                }), cancellationToken);
            Assert.AreEqual(HttpStatusCode.Created, create.StatusCode,
                await create.Content.ReadAsStringAsync(cancellationToken));
            using var definition = JsonDocument.Parse(await create.Content.ReadAsStringAsync(cancellationToken));
            using var publish = await client.SendAsync(
                AuthorizedJson(HttpMethod.Post,
                    $"/api/v1/workflow/definitions/{definition.RootElement.GetProperty("id").GetGuid():D}/publish",
                    token,
                    new { expectedRevision = 1, formVersionId }),
                cancellationToken);
            var publishBody = await publish.Content.ReadAsStringAsync(cancellationToken);
            Assert.AreEqual(HttpStatusCode.BadRequest, publish.StatusCode, publishBody);
            using var problem = JsonDocument.Parse(publishBody);
            Assert.AreEqual(
                WorkflowErrorCodes.DefinitionCcRecipientsInvalid,
                problem.RootElement.GetProperty("code").GetString());
        }
    }

    private static async Task VerifyLinearMultiApprovalAsync(
        HttpClient client,
        string token,
        Guid formVersionId,
        CancellationToken cancellationToken)
    {
        var definitionVersionId = await PublishLinearMultiApprovalDefinitionAsync(
            client, token, formVersionId, cancellationToken);
        using var start = await client.SendAsync(
            AuthorizedJson(HttpMethod.Post, "/api/v1/workflow/instances", token, new
            {
                definitionVersionId,
                businessType = "leave.multi-approval",
                businessId = Guid.NewGuid().ToString("N"),
                initialValues = new { reason = "multi-stage", secret = "classified" },
                idempotencyKey = $"start-{Guid.NewGuid():N}",
            }), cancellationToken);
        Assert.AreEqual(HttpStatusCode.Created, start.StatusCode,
            await start.Content.ReadAsStringAsync(cancellationToken));
        using var started = JsonDocument.Parse(await start.Content.ReadAsStringAsync(cancellationToken));
        var firstTodoId = started.RootElement.GetProperty("activeTodoId").GetGuid();
        var firstIdempotencyKey = $"approve-{Guid.NewGuid():N}";

        using var firstApprove = await client.SendAsync(
            AuthorizedJson(HttpMethod.Post, $"/api/v1/workflow/todos/{firstTodoId:D}/approve", token, new
            {
                expectedRevision = 1,
                expectedFormRevision = 1,
                fieldPatch = new { decision = "first-approved" },
                comment = "first stage",
                idempotencyKey = firstIdempotencyKey,
            }), cancellationToken);
        Assert.AreEqual(HttpStatusCode.OK, firstApprove.StatusCode,
            await firstApprove.Content.ReadAsStringAsync(cancellationToken));
        using var advanced = JsonDocument.Parse(await firstApprove.Content.ReadAsStringAsync(cancellationToken));
        Assert.AreEqual("active", advanced.RootElement.GetProperty("statusKey").GetString());
        Assert.AreEqual(2, advanced.RootElement.GetProperty("revision").GetInt64());
        var secondTodoId = advanced.RootElement.GetProperty("activeTodoId").GetGuid();
        Assert.AreNotEqual(firstTodoId, secondTodoId);

        using var replay = await client.SendAsync(
            AuthorizedJson(HttpMethod.Post, $"/api/v1/workflow/todos/{firstTodoId:D}/approve", token, new
            {
                expectedRevision = 1,
                expectedFormRevision = 1,
                fieldPatch = new { decision = "first-approved" },
                comment = "first stage",
                idempotencyKey = firstIdempotencyKey,
            }), cancellationToken);
        Assert.AreEqual(HttpStatusCode.OK, replay.StatusCode,
            await replay.Content.ReadAsStringAsync(cancellationToken));
        using var replayed = JsonDocument.Parse(await replay.Content.ReadAsStringAsync(cancellationToken));
        Assert.AreEqual(secondTodoId, replayed.RootElement.GetProperty("activeTodoId").GetGuid());

        using var secondApprove = await client.SendAsync(
            AuthorizedJson(HttpMethod.Post, $"/api/v1/workflow/todos/{secondTodoId:D}/approve", token, new
            {
                expectedRevision = 1,
                expectedFormRevision = 2,
                fieldPatch = new { decision = "final-approved" },
                comment = "final stage",
                idempotencyKey = $"approve-{Guid.NewGuid():N}",
            }), cancellationToken);
        Assert.AreEqual(HttpStatusCode.OK, secondApprove.StatusCode,
            await secondApprove.Content.ReadAsStringAsync(cancellationToken));
        using var completed = JsonDocument.Parse(await secondApprove.Content.ReadAsStringAsync(cancellationToken));
        Assert.AreEqual("completed", completed.RootElement.GetProperty("statusKey").GetString());
        Assert.AreEqual(3, completed.RootElement.GetProperty("revision").GetInt64());
        Assert.AreEqual(JsonValueKind.Null, completed.RootElement.GetProperty("activeTodoId").ValueKind);
    }

    private static async Task<Guid> PublishLinearMultiApprovalDefinitionAsync(
        HttpClient client,
        string token,
        Guid formVersionId,
        CancellationToken cancellationToken)
    {
        var fieldPolicies = new Dictionary<string, string>
        {
            ["reason"] = "readOnly",
            ["secret"] = "hidden",
            ["decision"] = "required",
        };
        using var create = await client.SendAsync(
            AuthorizedJson(HttpMethod.Post, "/api/v1/workflow/definitions", token, new
            {
                definitionKey = $"runtime.multi.{Guid.NewGuid():N}",
                draft = new
                {
                    schemaVersion = 1,
                    nodes = new object[]
                    {
                        new { nodeKey = "start", nodeTypeKey = "start", nodeSchemaVersion = 1,
                            config = new { nextNodeKeys = new[] { "first" } } },
                        new { nodeKey = "first", nodeTypeKey = "human.approval", nodeSchemaVersion = 1,
                            config = new { nextNodeKeys = new[] { "second" }, fieldPolicies } },
                        new { nodeKey = "second", nodeTypeKey = "human.approval", nodeSchemaVersion = 1,
                            config = new { nextNodeKeys = new[] { "end" }, fieldPolicies } },
                        new { nodeKey = "end", nodeTypeKey = "end", nodeSchemaVersion = 1,
                            config = new { nextNodeKeys = Array.Empty<string>() } },
                    },
                },
            }), cancellationToken);
        Assert.AreEqual(HttpStatusCode.Created, create.StatusCode,
            await create.Content.ReadAsStringAsync(cancellationToken));
        using var definition = JsonDocument.Parse(await create.Content.ReadAsStringAsync(cancellationToken));

        using var publish = await client.SendAsync(
            AuthorizedJson(HttpMethod.Post,
                $"/api/v1/workflow/definitions/{definition.RootElement.GetProperty("id").GetGuid():D}/publish",
                token, new { expectedRevision = 1, formVersionId }), cancellationToken);
        Assert.AreEqual(HttpStatusCode.OK, publish.StatusCode,
            await publish.Content.ReadAsStringAsync(cancellationToken));
        using var version = JsonDocument.Parse(await publish.Content.ReadAsStringAsync(cancellationToken));
        return version.RootElement.GetProperty("id").GetGuid();
    }

    /// <summary>发布包含三个线性人工审批节点的退回测试定义。</summary>
    /// <param name="client">Host API 客户端。</param>
    /// <param name="token">具备定义管理权限的访问令牌。</param>
    /// <param name="formVersionId">绑定的已发布表单版本。</param>
    /// <param name="cancellationToken">取消当前异步操作的令牌。</param>
    /// <returns>已发布工作流定义版本标识。</returns>
    private static async Task<Guid> PublishReturnDefinitionAsync(
        HttpClient client,
        string token,
        Guid formVersionId,
        CancellationToken cancellationToken)
    {
        var fieldPolicies = new Dictionary<string, string>
        {
            ["reason"] = "readOnly",
            ["secret"] = "hidden",
            ["decision"] = "required",
        };
        using var create = await client.SendAsync(
            AuthorizedJson(HttpMethod.Post, "/api/v1/workflow/definitions", token, new
            {
                definitionKey = $"runtime.return.{Guid.NewGuid():N}",
                draft = new
                {
                    schemaVersion = 1,
                    nodes = new object[]
                    {
                        new { nodeKey = "start", nodeTypeKey = "start", nodeSchemaVersion = 1,
                            config = new { nextNodeKeys = new[] { "first" } } },
                        new { nodeKey = "first", nodeTypeKey = "human.approval", nodeSchemaVersion = 1,
                            config = new { nextNodeKeys = new[] { "second" }, fieldPolicies } },
                        new { nodeKey = "second", nodeTypeKey = "human.approval", nodeSchemaVersion = 1,
                            config = new { nextNodeKeys = new[] { "third" }, fieldPolicies } },
                        new { nodeKey = "third", nodeTypeKey = "human.approval", nodeSchemaVersion = 1,
                            config = new { nextNodeKeys = new[] { "end" }, fieldPolicies } },
                        new { nodeKey = "end", nodeTypeKey = "end", nodeSchemaVersion = 1,
                            config = new { nextNodeKeys = Array.Empty<string>() } },
                    },
                },
            }), cancellationToken);
        Assert.AreEqual(HttpStatusCode.Created, create.StatusCode,
            await create.Content.ReadAsStringAsync(cancellationToken));
        using var definition = JsonDocument.Parse(await create.Content.ReadAsStringAsync(cancellationToken));

        using var publish = await client.SendAsync(
            AuthorizedJson(HttpMethod.Post,
                $"/api/v1/workflow/definitions/{definition.RootElement.GetProperty("id").GetGuid():D}/publish",
                token, new { expectedRevision = 1, formVersionId }), cancellationToken);
        Assert.AreEqual(HttpStatusCode.OK, publish.StatusCode,
            await publish.Content.ReadAsStringAsync(cancellationToken));
        using var version = JsonDocument.Parse(await publish.Content.ReadAsStringAsync(cancellationToken));
        return version.RootElement.GetProperty("id").GetGuid();
    }

    /// <summary>验收审批字段补丁驱动排他网关，并持久化唯一分支执行轨迹。</summary>
    /// <param name="client">已绑定目标数据库提供程序的测试客户端。</param>
    /// <param name="token">具备定义、实例和待办权限的访问令牌。</param>
    /// <param name="formVersionId">已经发布的不可变表单版本。</param>
    /// <param name="cancellationToken">测试取消令牌。</param>
    private static async Task VerifyExclusiveGatewayRuntimeAsync(
        HttpClient client,
        string token,
        Guid formVersionId,
        CancellationToken cancellationToken)
    {
        var definitionVersionId = await PublishExclusiveGatewayDefinitionAsync(
            client, token, formVersionId, cancellationToken);
        using var start = await client.SendAsync(
            AuthorizedJson(HttpMethod.Post, "/api/v1/workflow/instances", token, new
            {
                definitionVersionId,
                businessType = "leave.gateway",
                businessId = Guid.NewGuid().ToString("N"),
                initialValues = new { reason = "gateway-stage", secret = "classified" },
                idempotencyKey = $"start-{Guid.NewGuid():N}",
            }), cancellationToken);
        Assert.AreEqual(HttpStatusCode.Created, start.StatusCode,
            await start.Content.ReadAsStringAsync(cancellationToken));
        using var started = JsonDocument.Parse(await start.Content.ReadAsStringAsync(cancellationToken));
        var instanceId = started.RootElement.GetProperty("id").GetGuid();
        var firstTodoId = started.RootElement.GetProperty("activeTodoId").GetGuid();

        using var approve = await client.SendAsync(
            AuthorizedJson(HttpMethod.Post, $"/api/v1/workflow/todos/{firstTodoId:D}/approve", token, new
            {
                expectedRevision = 1,
                expectedFormRevision = 1,
                fieldPatch = new { decision = "finance" },
                comment = "route to finance",
                idempotencyKey = $"approve-{Guid.NewGuid():N}",
            }), cancellationToken);
        Assert.AreEqual(HttpStatusCode.OK, approve.StatusCode,
            await approve.Content.ReadAsStringAsync(cancellationToken));
        using var advanced = JsonDocument.Parse(await approve.Content.ReadAsStringAsync(cancellationToken));
        Assert.AreEqual("active", advanced.RootElement.GetProperty("statusKey").GetString());
        var secondTodoId = advanced.RootElement.GetProperty("activeTodoId").GetGuid();

        using var runtime = await client.SendAsync(
            Authorized(HttpMethod.Get, $"/api/v1/workflow/todos/{secondTodoId:D}/runtime", token),
            cancellationToken);
        Assert.AreEqual(HttpStatusCode.OK, runtime.StatusCode,
            await runtime.Content.ReadAsStringAsync(cancellationToken));
        using var nextTodo = JsonDocument.Parse(await runtime.Content.ReadAsStringAsync(cancellationToken));
        Assert.AreEqual("finance",
            nextTodo.RootElement.GetProperty("submission").GetProperty("decision").GetString());
        Assert.AreEqual("readOnly",
            nextTodo.RootElement.GetProperty("fieldPolicies").GetProperty("decision").GetString());

        using var logs = await client.SendAsync(
            Authorized(HttpMethod.Get, $"/api/v1/workflow/instances/{instanceId:D}/execution-logs", token),
            cancellationToken);
        using var executionLogs = JsonDocument.Parse(await logs.Content.ReadAsStringAsync(cancellationToken));
        CollectionAssert.Contains(
            executionLogs.RootElement.EnumerateArray()
                .Select(item => item.GetProperty("transitionKey").GetString()).ToArray(),
            "node.gateway.exclusive");

        using var defaultStart = await client.SendAsync(
            AuthorizedJson(HttpMethod.Post, "/api/v1/workflow/instances", token, new
            {
                definitionVersionId,
                businessType = "leave.gateway.default",
                businessId = Guid.NewGuid().ToString("N"),
                initialValues = new { reason = "default-stage" },
                idempotencyKey = $"start-{Guid.NewGuid():N}",
            }), cancellationToken);
        Assert.AreEqual(HttpStatusCode.Created, defaultStart.StatusCode,
            await defaultStart.Content.ReadAsStringAsync(cancellationToken));
        using var defaultStarted = JsonDocument.Parse(
            await defaultStart.Content.ReadAsStringAsync(cancellationToken));
        var defaultFirstTodoId = defaultStarted.RootElement.GetProperty("activeTodoId").GetGuid();
        using var defaultApprove = await client.SendAsync(
            AuthorizedJson(HttpMethod.Post, $"/api/v1/workflow/todos/{defaultFirstTodoId:D}/approve", token, new
            {
                expectedRevision = 1,
                expectedFormRevision = 1,
                fieldPatch = new { decision = "manager" },
                comment = "route to default",
                idempotencyKey = $"approve-{Guid.NewGuid():N}",
            }), cancellationToken);
        Assert.AreEqual(HttpStatusCode.OK, defaultApprove.StatusCode,
            await defaultApprove.Content.ReadAsStringAsync(cancellationToken));
        using var defaultAdvanced = JsonDocument.Parse(
            await defaultApprove.Content.ReadAsStringAsync(cancellationToken));
        var managerTodoId = defaultAdvanced.RootElement.GetProperty("activeTodoId").GetGuid();
        using var managerRuntime = await client.SendAsync(
            Authorized(HttpMethod.Get, $"/api/v1/workflow/todos/{managerTodoId:D}/runtime", token),
            cancellationToken);
        Assert.AreEqual(HttpStatusCode.OK, managerRuntime.StatusCode,
            await managerRuntime.Content.ReadAsStringAsync(cancellationToken));
        using var managerTodo = JsonDocument.Parse(
            await managerRuntime.Content.ReadAsStringAsync(cancellationToken));
        Assert.IsFalse(managerTodo.RootElement.GetProperty("fieldPolicies")
            .TryGetProperty("decision", out _));
        Assert.IsFalse(managerTodo.RootElement.GetProperty("submission").TryGetProperty("decision", out _));

        using var rejectStart = await client.SendAsync(
            AuthorizedJson(HttpMethod.Post, "/api/v1/workflow/instances", token, new
            {
                definitionVersionId,
                businessType = "leave.gateway.reject",
                businessId = Guid.NewGuid().ToString("N"),
                initialValues = new { reason = "reject-before-gateway" },
                idempotencyKey = $"start-{Guid.NewGuid():N}",
            }), cancellationToken);
        Assert.AreEqual(HttpStatusCode.Created, rejectStart.StatusCode,
            await rejectStart.Content.ReadAsStringAsync(cancellationToken));
        using var rejectStarted = JsonDocument.Parse(
            await rejectStart.Content.ReadAsStringAsync(cancellationToken));
        var rejectInstanceId = rejectStarted.RootElement.GetProperty("id").GetGuid();
        var rejectTodoId = rejectStarted.RootElement.GetProperty("activeTodoId").GetGuid();
        using var reject = await client.SendAsync(
            AuthorizedJson(HttpMethod.Post, $"/api/v1/workflow/todos/{rejectTodoId:D}/reject", token, new
            {
                expectedRevision = 1,
                expectedFormRevision = 1,
                fieldPatch = new { decision = "finance" },
                comment = "reject before route",
                idempotencyKey = $"reject-{Guid.NewGuid():N}",
            }), cancellationToken);
        Assert.AreEqual(HttpStatusCode.OK, reject.StatusCode,
            await reject.Content.ReadAsStringAsync(cancellationToken));
        using var rejectLogs = await client.SendAsync(
            Authorized(HttpMethod.Get,
                $"/api/v1/workflow/instances/{rejectInstanceId:D}/execution-logs", token),
            cancellationToken);
        Assert.AreEqual(HttpStatusCode.OK, rejectLogs.StatusCode,
            await rejectLogs.Content.ReadAsStringAsync(cancellationToken));
        using var rejectedExecutionLogs = JsonDocument.Parse(
            await rejectLogs.Content.ReadAsStringAsync(cancellationToken));
        CollectionAssert.DoesNotContain(
            rejectedExecutionLogs.RootElement.EnumerateArray()
                .Select(item => item.GetProperty("transitionKey").GetString()).ToArray(),
            "node.gateway.exclusive");
    }

    /// <summary>发布包含审批后排他网关的定义，供双数据库运行时断言复用。</summary>
    /// <param name="client">测试客户端。</param>
    /// <param name="token">定义发布访问令牌。</param>
    /// <param name="formVersionId">绑定的不可变表单版本。</param>
    /// <param name="cancellationToken">测试取消令牌。</param>
    /// <returns>已发布定义版本标识。</returns>
    private static async Task<Guid> PublishExclusiveGatewayDefinitionAsync(
        HttpClient client,
        string token,
        Guid formVersionId,
        CancellationToken cancellationToken)
    {
        var initialFieldPolicies = new Dictionary<string, string>
        {
            ["reason"] = "readOnly",
            ["secret"] = "hidden",
            ["decision"] = "editable",
        };
        var financeFieldPolicies = new Dictionary<string, string>(initialFieldPolicies)
        {
            ["decision"] = "readOnly",
        };
        var managerFieldPolicies = new Dictionary<string, string>(initialFieldPolicies)
        {
            ["decision"] = "hidden",
        };
        using var create = await client.SendAsync(
            AuthorizedJson(HttpMethod.Post, "/api/v1/workflow/definitions", token, new
            {
                definitionKey = $"runtime.gateway.{Guid.NewGuid():N}",
                draft = new
                {
                    schemaVersion = 1,
                    nodes = new object[]
                    {
                        new { nodeKey = "start", nodeTypeKey = "start", nodeSchemaVersion = 1,
                            config = new { nextNodeKeys = new[] { "initial" } } },
                        new { nodeKey = "initial", nodeTypeKey = "human.approval", nodeSchemaVersion = 1,
                            config = new { nextNodeKeys = new[] { "route" }, fieldPolicies = initialFieldPolicies } },
                        new
                        {
                            nodeKey = "route",
                            nodeTypeKey = "gateway.exclusive",
                            nodeSchemaVersion = 1,
                            config = new
                            {
                                nextNodeKeys = new[] { "finance", "manager" },
                                branches = new[]
                                {
                                    new
                                    {
                                        branchKey = "finance",
                                        nextNodeKey = "finance",
                                        condition = new { fieldKey = "decision", @operator = "equals", value = "finance" },
                                    },
                                },
                                defaultNextNodeKey = "manager",
                            },
                        },
                        new { nodeKey = "finance", nodeTypeKey = "human.approval", nodeSchemaVersion = 1,
                            config = new { nextNodeKeys = new[] { "end" }, fieldPolicies = financeFieldPolicies } },
                        new { nodeKey = "manager", nodeTypeKey = "human.approval", nodeSchemaVersion = 1,
                            config = new { nextNodeKeys = new[] { "end" }, fieldPolicies = managerFieldPolicies } },
                        new { nodeKey = "end", nodeTypeKey = "end", nodeSchemaVersion = 1,
                            config = new { nextNodeKeys = Array.Empty<string>() } },
                    },
                },
            }), cancellationToken);
        Assert.AreEqual(HttpStatusCode.Created, create.StatusCode,
            await create.Content.ReadAsStringAsync(cancellationToken));
        using var definition = JsonDocument.Parse(await create.Content.ReadAsStringAsync(cancellationToken));
        using var publish = await client.SendAsync(
            AuthorizedJson(HttpMethod.Post,
                $"/api/v1/workflow/definitions/{definition.RootElement.GetProperty("id").GetGuid():D}/publish",
                token,
                new { expectedRevision = 1, formVersionId }), cancellationToken);
        Assert.AreEqual(HttpStatusCode.OK, publish.StatusCode,
            await publish.Content.ReadAsStringAsync(cancellationToken));
        using var version = JsonDocument.Parse(await publish.Content.ReadAsStringAsync(cancellationToken));
        return version.RootElement.GetProperty("id").GetGuid();
    }

    /// <summary>验收启动前置和审批尾部抄送、实例级去重、本人查询与幂等已读。</summary>
    /// <param name="client">已绑定目标数据库提供程序的测试客户端。</param>
    /// <param name="publisherToken">具备定义发布、实例启动和待办动作权限的访问令牌。</param>
    /// <param name="recipientToken">具备抄送读取、已读和实例读取权限的收件人令牌。</param>
    /// <param name="recipientUserId">定义发布时校验并在运行时接收抄送的活动用户。</param>
    /// <param name="formVersionId">已经发布的不可变表单版本。</param>
    /// <param name="cancellationToken">测试取消令牌。</param>
    private static async Task VerifyCcRuntimeAsync(
        HttpClient client,
        string publisherToken,
        string recipientToken,
        Guid recipientUserId,
        Guid formVersionId,
        CancellationToken cancellationToken)
    {
        var definitionVersionId = await PublishCcDefinitionAsync(
            client,
            publisherToken,
            recipientUserId,
            formVersionId,
            cancellationToken);
        using var start = await client.SendAsync(
            AuthorizedJson(HttpMethod.Post, "/api/v1/workflow/instances", publisherToken, new
            {
                definitionVersionId,
                businessType = "leave.cc",
                businessId = Guid.NewGuid().ToString("N"),
                initialValues = new { reason = "cc-stage", secret = "classified" },
                idempotencyKey = $"start-{Guid.NewGuid():N}",
            }), cancellationToken);
        Assert.AreEqual(HttpStatusCode.Created, start.StatusCode,
            await start.Content.ReadAsStringAsync(cancellationToken));
        using var started = JsonDocument.Parse(await start.Content.ReadAsStringAsync(cancellationToken));
        var instanceId = started.RootElement.GetProperty("id").GetGuid();
        var todoId = started.RootElement.GetProperty("activeTodoId").GetGuid();

        using var approve = await client.SendAsync(
            AuthorizedJson(HttpMethod.Post, $"/api/v1/workflow/todos/{todoId:D}/approve", publisherToken, new
            {
                expectedRevision = 1,
                expectedFormRevision = 1,
                fieldPatch = new { decision = "approved" },
                comment = "cc runtime",
                idempotencyKey = $"approve-{Guid.NewGuid():N}",
            }), cancellationToken);
        Assert.AreEqual(HttpStatusCode.OK, approve.StatusCode,
            await approve.Content.ReadAsStringAsync(cancellationToken));

        using var mine = await client.SendAsync(
            Authorized(HttpMethod.Get, "/api/v1/workflow/cc/mine", recipientToken),
            cancellationToken);
        Assert.AreEqual(HttpStatusCode.OK, mine.StatusCode,
            await mine.Content.ReadAsStringAsync(cancellationToken));
        using var records = JsonDocument.Parse(await mine.Content.ReadAsStringAsync(cancellationToken));
        var cc = records.RootElement.EnumerateArray()
            .Single(item => item.GetProperty("instanceId").GetGuid() == instanceId);
        Assert.AreEqual(JsonValueKind.Null, cc.GetProperty("readAtUtc").ValueKind);
        var ccId = cc.GetProperty("id").GetGuid();

        using var participantRead = await client.SendAsync(
            Authorized(HttpMethod.Get, $"/api/v1/workflow/instances/{instanceId:D}", recipientToken),
            cancellationToken);
        Assert.AreEqual(HttpStatusCode.OK, participantRead.StatusCode,
            await participantRead.Content.ReadAsStringAsync(cancellationToken));

        using var concealedCrossUserRead = await client.SendAsync(
            Authorized(HttpMethod.Post, $"/api/v1/workflow/cc/{ccId:D}/read", publisherToken),
            cancellationToken);
        Assert.AreEqual(HttpStatusCode.NotFound, concealedCrossUserRead.StatusCode);

        using var markRead = await client.SendAsync(
            Authorized(HttpMethod.Post, $"/api/v1/workflow/cc/{ccId:D}/read", recipientToken),
            cancellationToken);
        Assert.AreEqual(HttpStatusCode.OK, markRead.StatusCode,
            await markRead.Content.ReadAsStringAsync(cancellationToken));
        using var replay = await client.SendAsync(
            Authorized(HttpMethod.Post, $"/api/v1/workflow/cc/{ccId:D}/read", recipientToken),
            cancellationToken);
        Assert.AreEqual(HttpStatusCode.OK, replay.StatusCode,
            await replay.Content.ReadAsStringAsync(cancellationToken));

        using var logs = await client.SendAsync(
            Authorized(HttpMethod.Get,
                $"/api/v1/workflow/instances/{instanceId:D}/execution-logs",
                recipientToken), cancellationToken);
        using var executionLogs = JsonDocument.Parse(await logs.Content.ReadAsStringAsync(cancellationToken));
        Assert.AreEqual(2, executionLogs.RootElement.EnumerateArray()
            .Count(item => item.GetProperty("transitionKey").GetString() == "node.notify.cc"));

        using var rejectedStart = await client.SendAsync(
            AuthorizedJson(HttpMethod.Post, "/api/v1/workflow/instances", publisherToken, new
            {
                definitionVersionId,
                businessType = "leave.cc.rejected",
                businessId = Guid.NewGuid().ToString("N"),
                initialValues = new { reason = "cc-reject", secret = "classified" },
                idempotencyKey = $"start-{Guid.NewGuid():N}",
            }), cancellationToken);
        Assert.AreEqual(HttpStatusCode.Created, rejectedStart.StatusCode,
            await rejectedStart.Content.ReadAsStringAsync(cancellationToken));
        using var rejectedInstance = JsonDocument.Parse(
            await rejectedStart.Content.ReadAsStringAsync(cancellationToken));
        var rejectedInstanceId = rejectedInstance.RootElement.GetProperty("id").GetGuid();
        var rejectedTodoId = rejectedInstance.RootElement.GetProperty("activeTodoId").GetGuid();

        using var reject = await client.SendAsync(
            AuthorizedJson(HttpMethod.Post, $"/api/v1/workflow/todos/{rejectedTodoId:D}/reject", publisherToken, new
            {
                expectedRevision = 1,
                expectedFormRevision = 1,
                fieldPatch = new { decision = "rejected" },
                comment = "cc reject path",
                idempotencyKey = $"reject-{Guid.NewGuid():N}",
            }), cancellationToken);
        Assert.AreEqual(HttpStatusCode.OK, reject.StatusCode,
            await reject.Content.ReadAsStringAsync(cancellationToken));

        using var rejectedLogs = await client.SendAsync(
            Authorized(HttpMethod.Get,
                $"/api/v1/workflow/instances/{rejectedInstanceId:D}/execution-logs",
                recipientToken), cancellationToken);
        Assert.AreEqual(HttpStatusCode.OK, rejectedLogs.StatusCode,
            await rejectedLogs.Content.ReadAsStringAsync(cancellationToken));
        using var rejectedExecutionLogs = JsonDocument.Parse(
            await rejectedLogs.Content.ReadAsStringAsync(cancellationToken));
        Assert.AreEqual(1, rejectedExecutionLogs.RootElement.EnumerateArray()
            .Count(item => item.GetProperty("transitionKey").GetString() == "node.notify.cc"));
    }

    /// <summary>发布包含前置和尾部抄送的线性审批定义。</summary>
    /// <param name="client">已绑定目标数据库提供程序的测试客户端。</param>
    /// <param name="token">具备定义管理权限的访问令牌。</param>
    /// <param name="recipientUserId">活动抄送人标识。</param>
    /// <param name="formVersionId">绑定的不可变表单版本。</param>
    /// <param name="cancellationToken">测试取消令牌。</param>
    /// <returns>发布后的定义版本标识。</returns>
    private static async Task<Guid> PublishCcDefinitionAsync(
        HttpClient client,
        string token,
        Guid recipientUserId,
        Guid formVersionId,
        CancellationToken cancellationToken)
    {
        var fieldPolicies = new Dictionary<string, string>
        {
            ["reason"] = "readOnly",
            ["secret"] = "hidden",
            ["decision"] = "required",
        };
        using var create = await client.SendAsync(
            AuthorizedJson(HttpMethod.Post, "/api/v1/workflow/definitions", token, new
            {
                definitionKey = $"runtime.cc.{Guid.NewGuid():N}",
                draft = new
                {
                    schemaVersion = 1,
                    nodes = new object[]
                    {
                        new { nodeKey = "start", nodeTypeKey = "start", nodeSchemaVersion = 1,
                            config = new { nextNodeKeys = new[] { "before" } } },
                        new { nodeKey = "before", nodeTypeKey = "notify.cc", nodeSchemaVersion = 1,
                            config = new { nextNodeKeys = new[] { "approve" }, recipientUserIds = new[] { recipientUserId } } },
                        new { nodeKey = "approve", nodeTypeKey = "human.approval", nodeSchemaVersion = 1,
                            config = new { nextNodeKeys = new[] { "after" }, fieldPolicies } },
                        new { nodeKey = "after", nodeTypeKey = "notify.cc", nodeSchemaVersion = 1,
                            config = new { nextNodeKeys = new[] { "end" }, recipientUserIds = new[] { recipientUserId } } },
                        new { nodeKey = "end", nodeTypeKey = "end", nodeSchemaVersion = 1,
                            config = new { nextNodeKeys = Array.Empty<string>() } },
                    },
                },
            }), cancellationToken);
        Assert.AreEqual(HttpStatusCode.Created, create.StatusCode,
            await create.Content.ReadAsStringAsync(cancellationToken));
        using var definition = JsonDocument.Parse(await create.Content.ReadAsStringAsync(cancellationToken));
        using var publish = await client.SendAsync(
            AuthorizedJson(HttpMethod.Post,
                $"/api/v1/workflow/definitions/{definition.RootElement.GetProperty("id").GetGuid():D}/publish",
                token,
                new { expectedRevision = 1, formVersionId }), cancellationToken);
        Assert.AreEqual(HttpStatusCode.OK, publish.StatusCode,
            await publish.Content.ReadAsStringAsync(cancellationToken));
        using var version = JsonDocument.Parse(await publish.Content.ReadAsStringAsync(cancellationToken));
        return version.RootElement.GetProperty("id").GetGuid();
    }

    /// <summary>从当前办理人的待办列表中查找指定实例的活动待办。</summary>
    /// <param name="client">API 客户端。</param>
    /// <param name="token">当前办理人的访问令牌。</param>
    /// <param name="instanceId">目标实例标识。</param>
    /// <param name="cancellationToken">取消当前 HTTP 调用的令牌。</param>
    /// <returns>该办理人在目标实例中的活动待办标识。</returns>
    private static async Task<Guid> FindActiveTodoAsync(
        HttpClient client,
        string token,
        Guid instanceId,
        CancellationToken cancellationToken)
    {
        using var response = await client.SendAsync(
            Authorized(HttpMethod.Get, "/api/v1/workflow/todos/mine", token),
            cancellationToken);
        Assert.AreEqual(HttpStatusCode.OK, response.StatusCode,
            await response.Content.ReadAsStringAsync(cancellationToken));
        using var document = JsonDocument.Parse(await response.Content.ReadAsStringAsync(cancellationToken));
        return document.RootElement.GetProperty("items").EnumerateArray()
            .Single(item => item.GetProperty("instanceId").GetGuid() == instanceId &&
                item.GetProperty("statusKey").GetString() == "active")
            .GetProperty("id").GetGuid();
    }

    /// <summary>创建并发布绑定三个活动办理人的 N-of-M 审批定义。</summary>
    /// <param name="client">API 客户端。</param>
    /// <param name="token">具备定义创建和发布权限的访问令牌。</param>
    /// <param name="formVersionId">定义绑定的已发布表单版本。</param>
    /// <param name="approverUserIds">节点激活时固化的三个办理人标识。</param>
    /// <param name="cancellationToken">取消当前 HTTP 调用的令牌。</param>
    /// <returns>已发布的定义版本标识。</returns>
    private static async Task<Guid> PublishMultiApprovalDefinitionAsync(
        HttpClient client,
        string token,
        Guid formVersionId,
        IReadOnlyList<Guid> approverUserIds,
        CancellationToken cancellationToken)
    {
        using var create = await client.SendAsync(
            AuthorizedJson(HttpMethod.Post, "/api/v1/workflow/definitions", token, new
            {
                definitionKey = $"multi-approval.{Guid.NewGuid():N}",
                draft = new
                {
                    schemaVersion = 1,
                    nodes = new object[]
                    {
                        new
                        {
                            nodeKey = "start",
                            nodeTypeKey = "start",
                            nodeSchemaVersion = 1,
                            config = new { nextNodeKeys = new[] { "approve" } },
                        },
                        new
                        {
                            nodeKey = "approve",
                            nodeTypeKey = "human.approval",
                            nodeSchemaVersion = 1,
                            config = new
                            {
                                nextNodeKeys = new[] { "end" },
                                fieldPolicies = new Dictionary<string, string>
                                {
                                    ["reason"] = "readOnly",
                                    ["secret"] = "hidden",
                                    ["decision"] = "required",
                                },
                                approvalPolicy = new
                                {
                                    modeKey = "nOfM",
                                    approverUserIds,
                                    requiredApprovals = 2,
                                },
                            },
                        },
                        new
                        {
                            nodeKey = "end",
                            nodeTypeKey = "end",
                            nodeSchemaVersion = 1,
                            config = new { nextNodeKeys = Array.Empty<string>() },
                        },
                    },
                },
            }), cancellationToken);
        Assert.AreEqual(HttpStatusCode.Created, create.StatusCode,
            await create.Content.ReadAsStringAsync(cancellationToken));
        using var definition = JsonDocument.Parse(await create.Content.ReadAsStringAsync(cancellationToken));
        var definitionId = definition.RootElement.GetProperty("id").GetGuid();

        using var publish = await client.SendAsync(
            AuthorizedJson(HttpMethod.Post, $"/api/v1/workflow/definitions/{definitionId:D}/publish", token,
                new { expectedRevision = 1, formVersionId }), cancellationToken);
        Assert.AreEqual(HttpStatusCode.OK, publish.StatusCode,
            await publish.Content.ReadAsStringAsync(cancellationToken));
        using var version = JsonDocument.Parse(await publish.Content.ReadAsStringAsync(cancellationToken));
        return version.RootElement.GetProperty("id").GetGuid();
    }

    private static async Task<PublishedRuntimeAssets> PublishRuntimeAssetsAsync(
        HttpClient client,
        string token,
        CancellationToken cancellationToken)
    {
        using var createForm = await client.SendAsync(
            AuthorizedJson(HttpMethod.Post, "/api/v1/workflow/forms", token, new
            {
                formKey = $"runtime.{Guid.NewGuid():N}",
                draft = new
                {
                    schemaVersion = 1,
                    adapterVersion = 1,
                    sections = new[]
                    {
                        new
                        {
                            sectionKey = "main",
                            fields = new[]
                            {
                                new
                                {
                                    fieldKey = "reason",
                                    fieldTypeKey = "text",
                                    required = true,
                                    constraints = new Dictionary<string, object?>(),
                                },
                                new
                                {
                                    fieldKey = "secret",
                                    fieldTypeKey = "text",
                                    required = false,
                                    constraints = new Dictionary<string, object?>(),
                                },
                                new
                                {
                                    fieldKey = "decision",
                                    fieldTypeKey = "text",
                                    required = false,
                                    constraints = new Dictionary<string, object?>(),
                                },
                            },
                        },
                    },
                },
            }), cancellationToken);
        Assert.AreEqual(HttpStatusCode.Created, createForm.StatusCode);
        using var form = JsonDocument.Parse(await createForm.Content.ReadAsStringAsync(cancellationToken));
        var formId = form.RootElement.GetProperty("id").GetGuid();

        using var publishForm = await client.SendAsync(
            AuthorizedJson(HttpMethod.Post, $"/api/v1/workflow/forms/{formId:D}/publish", token,
                new { expectedRevision = 1 }), cancellationToken);
        Assert.AreEqual(HttpStatusCode.OK, publishForm.StatusCode);
        using var formVersion = JsonDocument.Parse(await publishForm.Content.ReadAsStringAsync(cancellationToken));
        var formVersionId = formVersion.RootElement.GetProperty("id").GetGuid();

        using var createDefinition = await client.SendAsync(
            AuthorizedJson(HttpMethod.Post, "/api/v1/workflow/definitions", token, new
            {
                definitionKey = $"runtime.{Guid.NewGuid():N}",
                draft = new
                {
                    schemaVersion = 1,
                    nodes = new object[]
                    {
                        new { nodeKey = "start", nodeTypeKey = "start", nodeSchemaVersion = 1, config = new { nextNodeKeys = new[] { "approve" } } },
                        new
                        {
                            nodeKey = "approve",
                            nodeTypeKey = "human.approval",
                            nodeSchemaVersion = 1,
                            config = new
                            {
                                nextNodeKeys = new[] { "end" },
                                fieldPolicies = new Dictionary<string, string>
                                {
                                    ["reason"] = "readOnly",
                                    ["secret"] = "hidden",
                                    ["decision"] = "required",
                                },
                            },
                        },
                        new { nodeKey = "end", nodeTypeKey = "end", nodeSchemaVersion = 1, config = new { nextNodeKeys = Array.Empty<string>() } },
                    },
                },
            }), cancellationToken);
        Assert.AreEqual(HttpStatusCode.Created, createDefinition.StatusCode);
        using var definition = JsonDocument.Parse(await createDefinition.Content.ReadAsStringAsync(cancellationToken));
        var definitionId = definition.RootElement.GetProperty("id").GetGuid();

        using var publishDefinition = await client.SendAsync(
            AuthorizedJson(HttpMethod.Post, $"/api/v1/workflow/definitions/{definitionId:D}/publish", token,
                new { expectedRevision = 1, formVersionId }), cancellationToken);
        Assert.AreEqual(HttpStatusCode.OK, publishDefinition.StatusCode);
        using var definitionVersion = JsonDocument.Parse(await publishDefinition.Content.ReadAsStringAsync(cancellationToken));
        return new(definitionVersion.RootElement.GetProperty("id").GetGuid(), formVersionId);
    }

    /// <summary>
    /// 验收暂停、普通恢复和强制恢复的权限、状态拒绝、幂等、冲突和业务占用。
    /// </summary>
    /// <param name="client">已指向 Host 的 HTTP 客户端。</param>
    /// <param name="identity">具备暂停/恢复权限的发起人。</param>
    /// <param name="other">无暂停权限的旁观者。</param>
    /// <param name="versions">已发布的定义与表单版本。</param>
    /// <param name="cancellationToken">取消当前 HTTP 调用的令牌。</param>
    private static async Task VerifyPauseResumeRecoverAsync(
        HttpClient client,
        HostTestIdentity identity,
        HostTestIdentity other,
        PublishedRuntimeAssets versions,
        CancellationToken cancellationToken)
    {
        var businessId = Guid.NewGuid().ToString("N");
        using var start = await client.SendAsync(
            AuthorizedJson(HttpMethod.Post, "/api/v1/workflow/instances", identity.AccessToken, new
            {
                definitionVersionId = versions.DefinitionVersionId,
                businessType = "leave.request",
                businessId,
                initialValues = new { reason = "pause occupancy" },
                idempotencyKey = $"start-{Guid.NewGuid():N}",
            }), cancellationToken);
        Assert.AreEqual(HttpStatusCode.Created, start.StatusCode, await start.Content.ReadAsStringAsync(cancellationToken));
        using var started = JsonDocument.Parse(await start.Content.ReadAsStringAsync(cancellationToken));
        var instanceId = started.RootElement.GetProperty("id").GetGuid();
        var todoId = started.RootElement.GetProperty("activeTodoId").GetGuid();

        using var permissionDeniedPause = await client.SendAsync(
            AuthorizedJson(HttpMethod.Post,
                $"/api/v1/workflow/instances/{instanceId:D}/pause", other.AccessToken,
                new
                {
                    expectedRevision = 1,
                    reason = "missing pause permission",
                    idempotencyKey = $"pause-{Guid.NewGuid():N}",
                }), cancellationToken);
        Assert.AreEqual(HttpStatusCode.Forbidden, permissionDeniedPause.StatusCode);

        var pauseKey = $"pause-{Guid.NewGuid():N}";
        using var pause = await client.SendAsync(
            AuthorizedJson(HttpMethod.Post,
                $"/api/v1/workflow/instances/{instanceId:D}/pause", identity.AccessToken,
                new { expectedRevision = 1, reason = "等待材料", idempotencyKey = pauseKey }),
            cancellationToken);
        Assert.AreEqual(HttpStatusCode.OK, pause.StatusCode, await pause.Content.ReadAsStringAsync(cancellationToken));
        using var paused = JsonDocument.Parse(await pause.Content.ReadAsStringAsync(cancellationToken));
        Assert.AreEqual("suspended", paused.RootElement.GetProperty("statusKey").GetString());
        Assert.AreEqual(todoId, paused.RootElement.GetProperty("activeTodoId").GetGuid());
        Assert.AreEqual(2, paused.RootElement.GetProperty("revision").GetInt64());

        using var pauseReplay = await client.SendAsync(
            AuthorizedJson(HttpMethod.Post,
                $"/api/v1/workflow/instances/{instanceId:D}/pause", identity.AccessToken,
                new { expectedRevision = 1, reason = "等待材料", idempotencyKey = pauseKey }),
            cancellationToken);
        Assert.AreEqual(HttpStatusCode.OK, pauseReplay.StatusCode);
        using var pauseReplayBody = JsonDocument.Parse(
            await pauseReplay.Content.ReadAsStringAsync(cancellationToken));
        Assert.AreEqual(todoId, pauseReplayBody.RootElement.GetProperty("activeTodoId").GetGuid());

        using var pauseDigestConflict = await client.SendAsync(
            AuthorizedJson(HttpMethod.Post,
                $"/api/v1/workflow/instances/{instanceId:D}/pause", identity.AccessToken,
                new { expectedRevision = 1, reason = "不同原因", idempotencyKey = pauseKey }),
            cancellationToken);
        Assert.AreEqual(HttpStatusCode.Conflict, pauseDigestConflict.StatusCode);

        using var stalePause = await client.SendAsync(
            AuthorizedJson(HttpMethod.Post,
                $"/api/v1/workflow/instances/{instanceId:D}/pause", identity.AccessToken,
                new { expectedRevision = 1, reason = null as string, idempotencyKey = $"pause-{Guid.NewGuid():N}" }),
            cancellationToken);
        Assert.AreEqual(HttpStatusCode.Conflict, stalePause.StatusCode);

        using var occupancyConflict = await client.SendAsync(
            AuthorizedJson(HttpMethod.Post, "/api/v1/workflow/instances", identity.AccessToken, new
            {
                definitionVersionId = versions.DefinitionVersionId,
                businessType = "leave.request",
                businessId,
                initialValues = new { reason = "second occupancy" },
                idempotencyKey = $"start-{Guid.NewGuid():N}",
            }), cancellationToken);
        Assert.AreEqual(HttpStatusCode.Conflict, occupancyConflict.StatusCode);

        using var approveWhilePaused = await client.SendAsync(
            AuthorizedJson(HttpMethod.Post, $"/api/v1/workflow/todos/{todoId:D}/approve", identity.AccessToken,
                new
                {
                    expectedRevision = 1,
                    expectedFormRevision = 1,
                    fieldPatch = new { decision = "approved" },
                    comment = "paused",
                    idempotencyKey = $"approve-{Guid.NewGuid():N}",
                }), cancellationToken);
        Assert.AreEqual(HttpStatusCode.Conflict, approveWhilePaused.StatusCode);

        using var reassignWhilePaused = await client.SendAsync(
            AuthorizedJson(HttpMethod.Post,
                $"/api/v1/workflow/instances/{instanceId:D}/reassign", identity.AccessToken,
                new
                {
                    assigneeUserId = other.UserId,
                    todoId,
                    expectedTodoRevision = 1,
                    expectedRevision = 2,
                    reason = "paused",
                    idempotencyKey = $"reassign-{Guid.NewGuid():N}",
                }), cancellationToken);
        Assert.AreEqual(HttpStatusCode.Conflict, reassignWhilePaused.StatusCode, await reassignWhilePaused.Content.ReadAsStringAsync(cancellationToken));

        using var missingRecoverReason = await client.SendAsync(
            AuthorizedJson(HttpMethod.Post,
                $"/api/v1/workflow/instances/{instanceId:D}/recover", identity.AccessToken,
                new { expectedRevision = 2, reason = "  ", idempotencyKey = $"recover-{Guid.NewGuid():N}" }),
            cancellationToken);
        Assert.AreEqual(HttpStatusCode.BadRequest, missingRecoverReason.StatusCode);

        using var permissionDeniedRecover = await client.SendAsync(
            AuthorizedJson(HttpMethod.Post,
                $"/api/v1/workflow/instances/{instanceId:D}/recover", other.AccessToken,
                new { expectedRevision = 2, reason = "强制恢复", idempotencyKey = $"recover-{Guid.NewGuid():N}" }),
            cancellationToken);
        Assert.AreEqual(HttpStatusCode.Forbidden, permissionDeniedRecover.StatusCode);

        var recoverKey = $"recover-{Guid.NewGuid():N}";
        using var recover = await client.SendAsync(
            AuthorizedJson(HttpMethod.Post,
                $"/api/v1/workflow/instances/{instanceId:D}/recover", identity.AccessToken,
                new { expectedRevision = 2, reason = "卡住后强制恢复", idempotencyKey = recoverKey }),
            cancellationToken);
        Assert.AreEqual(HttpStatusCode.OK, recover.StatusCode, await recover.Content.ReadAsStringAsync(cancellationToken));
        using var recovered = JsonDocument.Parse(await recover.Content.ReadAsStringAsync(cancellationToken));
        Assert.AreEqual("active", recovered.RootElement.GetProperty("statusKey").GetString());
        Assert.AreEqual(todoId, recovered.RootElement.GetProperty("activeTodoId").GetGuid());
        Assert.AreEqual(3, recovered.RootElement.GetProperty("revision").GetInt64());

        using var recoverReplay = await client.SendAsync(
            AuthorizedJson(HttpMethod.Post,
                $"/api/v1/workflow/instances/{instanceId:D}/recover", identity.AccessToken,
                new { expectedRevision = 2, reason = "卡住后强制恢复", idempotencyKey = recoverKey }),
            cancellationToken);
        Assert.AreEqual(HttpStatusCode.OK, recoverReplay.StatusCode);
        using var recoverReplayBody = JsonDocument.Parse(
            await recoverReplay.Content.ReadAsStringAsync(cancellationToken));
        Assert.AreEqual(todoId, recoverReplayBody.RootElement.GetProperty("activeTodoId").GetGuid());

        using var recoverDigestConflict = await client.SendAsync(
            AuthorizedJson(HttpMethod.Post,
                $"/api/v1/workflow/instances/{instanceId:D}/recover", identity.AccessToken,
                new { expectedRevision = 2, reason = "另一原因", idempotencyKey = recoverKey }),
            cancellationToken);
        Assert.AreEqual(HttpStatusCode.Conflict, recoverDigestConflict.StatusCode);

        using var secondPause = await client.SendAsync(
            AuthorizedJson(HttpMethod.Post,
                $"/api/v1/workflow/instances/{instanceId:D}/pause", identity.AccessToken,
                new { expectedRevision = 3, reason = null as string, idempotencyKey = $"pause-{Guid.NewGuid():N}" }),
            cancellationToken);
        Assert.AreEqual(HttpStatusCode.OK, secondPause.StatusCode);

        using var permissionDeniedResume = await client.SendAsync(
            AuthorizedJson(HttpMethod.Post,
                $"/api/v1/workflow/instances/{instanceId:D}/resume", other.AccessToken,
                new { expectedRevision = 4, reason = null as string, idempotencyKey = $"resume-{Guid.NewGuid():N}" }),
            cancellationToken);
        Assert.AreEqual(HttpStatusCode.Forbidden, permissionDeniedResume.StatusCode);

        var resumeKey = $"resume-{Guid.NewGuid():N}";
        using var resume = await client.SendAsync(
            AuthorizedJson(HttpMethod.Post,
                $"/api/v1/workflow/instances/{instanceId:D}/resume", identity.AccessToken,
                new { expectedRevision = 4, reason = null as string, idempotencyKey = resumeKey }),
            cancellationToken);
        Assert.AreEqual(HttpStatusCode.OK, resume.StatusCode, await resume.Content.ReadAsStringAsync(cancellationToken));
        using var resumed = JsonDocument.Parse(await resume.Content.ReadAsStringAsync(cancellationToken));
        Assert.AreEqual("active", resumed.RootElement.GetProperty("statusKey").GetString());
        Assert.AreEqual(todoId, resumed.RootElement.GetProperty("activeTodoId").GetGuid());

        using var resumeReplay = await client.SendAsync(
            AuthorizedJson(HttpMethod.Post,
                $"/api/v1/workflow/instances/{instanceId:D}/resume", identity.AccessToken,
                new { expectedRevision = 4, reason = null as string, idempotencyKey = resumeKey }),
            cancellationToken);
        Assert.AreEqual(HttpStatusCode.OK, resumeReplay.StatusCode);

        using var resumeActive = await client.SendAsync(
            AuthorizedJson(HttpMethod.Post,
                $"/api/v1/workflow/instances/{instanceId:D}/resume", identity.AccessToken,
                new { expectedRevision = 5, reason = null as string, idempotencyKey = $"resume-{Guid.NewGuid():N}" }),
            cancellationToken);
        Assert.AreEqual(HttpStatusCode.Conflict, resumeActive.StatusCode);

        using var recoverActive = await client.SendAsync(
            AuthorizedJson(HttpMethod.Post,
                $"/api/v1/workflow/instances/{instanceId:D}/recover", identity.AccessToken,
                new { expectedRevision = 5, reason = "不应恢复运行中实例", idempotencyKey = $"recover-{Guid.NewGuid():N}" }),
            cancellationToken);
        Assert.AreEqual(HttpStatusCode.Conflict, recoverActive.StatusCode);

        using var cancelSuspendedStart = await client.SendAsync(
            AuthorizedJson(HttpMethod.Post, "/api/v1/workflow/instances", identity.AccessToken, new
            {
                definitionVersionId = versions.DefinitionVersionId,
                businessType = "leave.request",
                businessId = Guid.NewGuid().ToString("N"),
                initialValues = new { reason = "cancel suspended" },
                idempotencyKey = $"start-{Guid.NewGuid():N}",
            }), cancellationToken);
        Assert.AreEqual(HttpStatusCode.Created, cancelSuspendedStart.StatusCode);
        using var cancelSuspendedStarted = JsonDocument.Parse(
            await cancelSuspendedStart.Content.ReadAsStringAsync(cancellationToken));
        var cancelSuspendedId = cancelSuspendedStarted.RootElement.GetProperty("id").GetGuid();
        using var pauseForCancel = await client.SendAsync(
            AuthorizedJson(HttpMethod.Post,
                $"/api/v1/workflow/instances/{cancelSuspendedId:D}/pause", identity.AccessToken,
                new { expectedRevision = 1, reason = null as string, idempotencyKey = $"pause-{Guid.NewGuid():N}" }),
            cancellationToken);
        Assert.AreEqual(HttpStatusCode.OK, pauseForCancel.StatusCode);
        using var cancelSuspended = await client.SendAsync(
            AuthorizedJson(HttpMethod.Post,
                $"/api/v1/workflow/instances/{cancelSuspendedId:D}/cancel", identity.AccessToken,
                new { expectedRevision = 2, reason = "关闭暂停实例", idempotencyKey = $"cancel-{Guid.NewGuid():N}" }),
            cancellationToken);
        Assert.AreEqual(HttpStatusCode.OK, cancelSuspended.StatusCode,
            await cancelSuspended.Content.ReadAsStringAsync(cancellationToken));
    }

    /// <summary>验收恢复任务查询、作用域隔离、人工重试、对账和精确权限。</summary>
    /// <param name="factory">当前数据库提供程序的 API 工厂。</param>
    /// <param name="client">已指向 Host 的 HTTP 客户端。</param>
    /// <param name="identity">具备启动实例权限的宿主身份。</param>
    /// <param name="versions">已发布的运行时定义与表单版本。</param>
    /// <param name="cancellationToken">取消当前异步操作的令牌。</param>
    private static async Task VerifyRecoveryTasksAsync(
        FullNetApiFactory factory,
        HttpClient client,
        HostTestIdentity identity,
        PublishedRuntimeAssets versions,
        CancellationToken cancellationToken)
    {
        using var start = await client.SendAsync(
            AuthorizedJson(HttpMethod.Post, "/api/v1/workflow/instances", identity.AccessToken, new
            {
                definitionVersionId = versions.DefinitionVersionId,
                businessType = "leave.request",
                businessId = Guid.NewGuid().ToString("N"),
                initialValues = new { reason = "annual leave" },
                idempotencyKey = $"recovery-start-{Guid.NewGuid():N}",
            }),
            cancellationToken);
        Assert.AreEqual(HttpStatusCode.Created, start.StatusCode, await start.Content.ReadAsStringAsync(cancellationToken));
        using var started = JsonDocument.Parse(await start.Content.ReadAsStringAsync(cancellationToken));
        var instanceId = started.RootElement.GetProperty("id").GetGuid();
        var todoId = started.RootElement.GetProperty("activeTodoId").GetGuid();
        var reader = await factory.CreateHostIdentityAsync(
            $"workflow-recovery-reader-{Guid.NewGuid():N}",
            [WorkflowPermissions.InstancesRead],
            cancellationToken);
        using var forbidden = await client.SendAsync(
            Authorized(HttpMethod.Get, "/api/v1/workflow/recovery-tasks", reader.AccessToken),
            cancellationToken);
        Assert.AreEqual(HttpStatusCode.Forbidden, forbidden.StatusCode);

        var operatorIdentity = await factory.CreateHostIdentityAsync(
            $"workflow-recovery-operator-{Guid.NewGuid():N}",
            [
                WorkflowPermissions.RecoveryTasksRead,
                WorkflowPermissions.RecoveryTasksRetry,
                WorkflowPermissions.RecoveryTasksReconcile,
            ],
            cancellationToken);
        var retryDenied = await factory.CreateHostIdentityAsync(
            $"workflow-recovery-noretry-{Guid.NewGuid():N}",
            [WorkflowPermissions.RecoveryTasksRead],
            cancellationToken);

        var taskId = Guid.CreateVersion7();
        var now = DateTimeOffset.UtcNow;
        await using (var scope = factory.Services.CreateAsyncScope())
        {
            var command = scope.ServiceProvider.GetRequiredService<ICommandExecutor>();
            await command.ExecuteAsync(
                    new SqlStatement(
                        "test.workflow.recovery.close_todo",
                        """
                        UPDATE fn_workflow_todo
                        SET StatusKey = 'completed',
                            CompletedAtUtc = @Now,
                            ResultActionKey = 'system'
                        WHERE Id = @TodoId
                        """,
                        SqlDataScope.Global),
                    WorkflowSqlParameters.Create(("TodoId", todoId), ("Now", now)),
                    cancellationToken)
                .ConfigureAwait(false);
            await command.ExecuteAsync(
                    WorkflowRecoverySql.InsertOpenTask,
                    WorkflowSqlParameters.Create(
                        ("Id", taskId),
                        ("TenantId", null),
                        ("ScopeKey", "host"),
                        ("TenantScopeKey", "host"),
                        ("InstanceId", instanceId),
                        ("StepId", null),
                        ("KindKey", WorkflowRecoveryKinds.StuckInstance),
                        ("CreatedAtUtc", now),
                        ("UpdatedAtUtc", now)),
                    cancellationToken)
                .ConfigureAwait(false);
            await command.ExecuteAsync(
                    new SqlStatement(
                        "test.workflow.recovery.mark_failed",
                        """
                        UPDATE fn_workflow_recovery_task
                        SET StatusKey = 'failed',
                            AttemptCount = 2,
                            Revision = 2,
                            UpdatedAtUtc = @Now
                        WHERE Id = @Id
                        """,
                        SqlDataScope.Global),
                    WorkflowSqlParameters.Create(("Id", taskId), ("Now", now)),
                    cancellationToken)
                .ConfigureAwait(false);
        }

        using var listed = await client.SendAsync(
            Authorized(HttpMethod.Get, "/api/v1/workflow/recovery-tasks", operatorIdentity.AccessToken),
            cancellationToken);
        Assert.AreEqual(HttpStatusCode.OK, listed.StatusCode, await listed.Content.ReadAsStringAsync(cancellationToken));
        using var listedDocument = JsonDocument.Parse(await listed.Content.ReadAsStringAsync(cancellationToken));
        Assert.IsTrue(
            listedDocument.RootElement.GetProperty("items").EnumerateArray()
                .Any(item => item.GetProperty("id").GetGuid() == taskId));

        using var foreign = await client.SendAsync(
            Authorized(HttpMethod.Get, $"/api/v1/workflow/recovery-tasks/{Guid.CreateVersion7():D}", operatorIdentity.AccessToken),
            cancellationToken);
        Assert.AreEqual(HttpStatusCode.NotFound, foreign.StatusCode);

        using var retryForbidden = await client.SendAsync(
            AuthorizedJson(
                HttpMethod.Post,
                $"/api/v1/workflow/recovery-tasks/{taskId:D}/retry",
                retryDenied.AccessToken,
                new { expectedRevision = 2, reason = "卡住", idempotencyKey = $"retry-{Guid.NewGuid():N}" }),
            cancellationToken);
        Assert.AreEqual(HttpStatusCode.Forbidden, retryForbidden.StatusCode);

        using var stale = await client.SendAsync(
            AuthorizedJson(
                HttpMethod.Post,
                $"/api/v1/workflow/recovery-tasks/{taskId:D}/retry",
                operatorIdentity.AccessToken,
                new { expectedRevision = 1, reason = "卡住", idempotencyKey = $"retry-{Guid.NewGuid():N}" }),
            cancellationToken);
        Assert.AreEqual(HttpStatusCode.Conflict, stale.StatusCode);

        var retryKey = $"retry-{Guid.NewGuid():N}";
        using var retried = await client.SendAsync(
            AuthorizedJson(
                HttpMethod.Post,
                $"/api/v1/workflow/recovery-tasks/{taskId:D}/retry",
                operatorIdentity.AccessToken,
                new { expectedRevision = 2, reason = "卡住待办", idempotencyKey = retryKey }),
            cancellationToken);
        Assert.AreEqual(HttpStatusCode.OK, retried.StatusCode, await retried.Content.ReadAsStringAsync(cancellationToken));
        using var retriedDocument = JsonDocument.Parse(await retried.Content.ReadAsStringAsync(cancellationToken));
        Assert.AreEqual("pending", retriedDocument.RootElement.GetProperty("statusKey").GetString());
        Assert.AreEqual(0, retriedDocument.RootElement.GetProperty("attemptCount").GetInt32());

        using var replay = await client.SendAsync(
            AuthorizedJson(
                HttpMethod.Post,
                $"/api/v1/workflow/recovery-tasks/{taskId:D}/retry",
                operatorIdentity.AccessToken,
                new { expectedRevision = 2, reason = "卡住待办", idempotencyKey = retryKey }),
            cancellationToken);
        Assert.AreEqual(HttpStatusCode.OK, replay.StatusCode, await replay.Content.ReadAsStringAsync(cancellationToken));

        using var reconcileInvalid = await client.SendAsync(
            AuthorizedJson(
                HttpMethod.Post,
                $"/api/v1/workflow/recovery-tasks/{taskId:D}/reconcile",
                operatorIdentity.AccessToken,
                new { expectedRevision = retriedDocument.RootElement.GetProperty("revision").GetInt64(), reason = (string?)null, idempotencyKey = $"rec-{Guid.NewGuid():N}" }),
            cancellationToken);
        Assert.AreEqual(
            HttpStatusCode.BadRequest,
            reconcileInvalid.StatusCode,
            "实例仍卡住时对账必须拒绝，避免静默关闭未修复任务。");
    }

    private static async Task VerifyOpenApiAsync(HttpClient client, CancellationToken cancellationToken)
    {
        using var response = await client.GetAsync("/openapi/v1.json", cancellationToken);
        Assert.AreEqual(HttpStatusCode.OK, response.StatusCode);
        using var document = JsonDocument.Parse(await response.Content.ReadAsStringAsync(cancellationToken));
        OpenApiPilotContractAssertions.AssertOperation(
            document.RootElement, "/api/v1/workflow/instances", HttpMethod.Post,
            "workflowStartInstance", "WorkflowInstances", 201, "application/json", "application/json");
        OpenApiPilotContractAssertions.AssertOperation(
            document.RootElement, "/api/v1/workflow/instances/{instanceId}/cancel", HttpMethod.Post,
            "workflowCancelInstance", "WorkflowInstances", 200, "application/json", "application/json");
        OpenApiPilotContractAssertions.AssertOperation(
            document.RootElement, "/api/v1/workflow/instances/{instanceId}/pause", HttpMethod.Post,
            "workflowPauseInstance", "WorkflowInstances", 200, "application/json", "application/json");
        OpenApiPilotContractAssertions.AssertOperation(
            document.RootElement, "/api/v1/workflow/instances/{instanceId}/resume", HttpMethod.Post,
            "workflowResumeInstance", "WorkflowInstances", 200, "application/json", "application/json");
        OpenApiPilotContractAssertions.AssertOperation(
            document.RootElement, "/api/v1/workflow/instances/{instanceId}/recover", HttpMethod.Post,
            "workflowRecoverInstance", "WorkflowInstances", 200, "application/json", "application/json");
        OpenApiPilotContractAssertions.AssertOperation(
            document.RootElement, "/api/v1/workflow/instances/{instanceId}/reassign", HttpMethod.Post,
            "workflowReassignInstance", "WorkflowInstances", 200, "application/json", "application/json");
        OpenApiPilotContractAssertions.AssertOperation(
            document.RootElement, "/api/v1/workflow/todos/{todoId}", HttpMethod.Get,
            "workflowGetTodo", "WorkflowTodos", 200, "application/json");
        OpenApiPilotContractAssertions.AssertOperation(
            document.RootElement, "/api/v1/workflow/todos/{todoId}/approve", HttpMethod.Post,
            "workflowApproveTodo", "WorkflowTodos", 200, "application/json", "application/json");
        OpenApiPilotContractAssertions.AssertOperation(
            document.RootElement, "/api/v1/workflow/todos/{todoId}/reject", HttpMethod.Post,
            "workflowRejectTodo", "WorkflowTodos", 200, "application/json", "application/json");
        OpenApiPilotContractAssertions.AssertOperation(
            document.RootElement, "/api/v1/workflow/instances/{instanceId}/execution-logs", HttpMethod.Get,
            "workflowListInstanceExecutionLogs", "WorkflowInstances", 200, "application/json");
        OpenApiPilotContractAssertions.AssertOperation(
            document.RootElement, "/api/v1/workflow/definitions/recipient-candidates", HttpMethod.Get,
            "workflowListRecipientCandidates", "WorkflowDefinitions", 200, "application/json");
        OpenApiPilotContractAssertions.AssertOperation(
            document.RootElement, "/api/v1/workflow/cc/mine", HttpMethod.Get,
            "workflowListMyCc", "WorkflowCc", 200, "application/json");
        OpenApiPilotContractAssertions.AssertOperation(
            document.RootElement, "/api/v1/workflow/cc/{ccId}/read", HttpMethod.Post,
            "workflowMarkCcRead", "WorkflowCc", 200, "application/json");
        OpenApiPilotContractAssertions.AssertOperation(
            document.RootElement, "/api/v1/workflow/recovery-tasks", HttpMethod.Get,
            "workflowListRecoveryTasks", "WorkflowRecoveryTasks", 200, "application/json");
        OpenApiPilotContractAssertions.AssertOperation(
            document.RootElement, "/api/v1/workflow/recovery-tasks/{taskId}", HttpMethod.Get,
            "workflowGetRecoveryTask", "WorkflowRecoveryTasks", 200, "application/json");
        OpenApiPilotContractAssertions.AssertOperation(
            document.RootElement, "/api/v1/workflow/recovery-tasks/{taskId}/retry", HttpMethod.Post,
            "workflowRetryRecoveryTask", "WorkflowRecoveryTasks", 200, "application/json", "application/json");
        OpenApiPilotContractAssertions.AssertOperation(
            document.RootElement, "/api/v1/workflow/recovery-tasks/{taskId}/reconcile", HttpMethod.Post,
            "workflowReconcileRecoveryTask", "WorkflowRecoveryTasks", 200, "application/json", "application/json");
    }

    /// <summary>验证退回事务只追加一次动作和审计，并按严格序号失效目标及后续旧步骤。</summary>
    /// <param name="factory">当前数据库提供程序的 API 工厂。</param>
    /// <param name="instanceId">退回实例标识。</param>
    /// <param name="firstStepId">选中的退回目标步骤。</param>
    /// <param name="secondStepId">目标之后且时间被回拨的旧步骤。</param>
    /// <param name="idempotencyKey">并发请求共享的幂等键。</param>
    /// <param name="cancellationToken">取消当前数据库读取的令牌。</param>
    private static async Task AssertReturnPersistenceAsync(
        FullNetApiFactory factory,
        Guid instanceId,
        Guid firstStepId,
        Guid secondStepId,
        string idempotencyKey,
        CancellationToken cancellationToken)
    {
        await using var connection = CreateConnection(factory);
        await connection.OpenAsync(cancellationToken);
        var steps = (await connection.QueryAsync<WorkflowReturnStepState>(
            """
            SELECT Id, StatusKey, ExecutionSequence
            FROM fn_workflow_step
            WHERE Id IN (@FirstStepId, @SecondStepId)
            """,
            new { FirstStepId = firstStepId, SecondStepId = secondStepId })).ToArray();
        Assert.HasCount(2, steps);
        Assert.IsTrue(steps.All(step => step.StatusKey == "rolled_back"));
        Assert.IsTrue(steps.Single(step => step.Id == firstStepId).ExecutionSequence <
            steps.Single(step => step.Id == secondStepId).ExecutionSequence);
        Assert.AreEqual(1, await connection.ExecuteScalarAsync<int>(
            """
            SELECT COUNT(1)
            FROM fn_workflow_action_record
            WHERE InstanceId = @InstanceId
              AND ActionKey = 'return'
              AND IdempotencyKey = @IdempotencyKey
            """,
            new { InstanceId = instanceId, IdempotencyKey = idempotencyKey }));
        Assert.AreEqual(1, await connection.ExecuteScalarAsync<int>(
            """
            SELECT COUNT(1)
            FROM fn_workflow_domain_audit
            WHERE InstanceId = @InstanceId
              AND OperationKey = 'todo.return'
            """,
            new { InstanceId = instanceId }));
    }

    /// <summary>按测试工厂的双库配置创建连接，并保持 MySQL UUID 二进制映射一致。</summary>
    /// <param name="factory">当前数据库提供程序的 API 工厂。</param>
    /// <returns>尚未打开的数据库连接。</returns>
    private static DbConnection CreateConnection(FullNetApiFactory factory) => factory.Provider switch
    {
        DatabaseProvider.SqlServer => new SqlConnection(factory.ConnectionString),
        DatabaseProvider.MySql => new MySqlConnection(MySqlConnectionStringPolicy.Create(
            factory.ConnectionString,
            MySqlGuidStorageMode.Binary16,
            allowUserVariables: false)),
        _ => throw new InvalidOperationException($"Unsupported provider '{factory.Provider}'."),
    };

    /// <summary>验证指定实例的 Workflow 提醒事件只写入一次事务 Outbox。</summary>
    /// <typeparam name="TEvent">具体 MemoryPack 提醒事件类型。</typeparam>
    /// <param name="factory">当前数据库提供程序的 API 工厂。</param>
    /// <param name="messageType">规范消息类型。</param>
    /// <param name="matches">定位当前测试实例的载荷断言。</param>
    /// <param name="cancellationToken">取消当前数据库读取的令牌。</param>
    private static async Task VerifyWorkflowOutboxAsync<TEvent>(
        FullNetApiFactory factory,
        string messageType,
        Func<TEvent, bool> matches,
        CancellationToken cancellationToken)
        where TEvent : notnull
    {
        await using var scope = factory.Services.CreateAsyncScope();
        var rows = await scope.ServiceProvider.GetRequiredService<IQueryExecutor>()
            .QueryAsync<WorkflowNotificationOutboxRecord>(
                new SqlStatement(
                    "test.workflow.notification_outbox",
                    """
                    SELECT SchemaVersion, Payload
                    FROM fn_outbox_message
                    WHERE MessageType = @MessageType
                    """,
                    SqlDataScope.Global),
                new { MessageType = messageType },
                cancellationToken);
        var serializer = scope.ServiceProvider.GetRequiredService<IIntegrationEventSerializer>();
        var matching = rows.Count(row =>
            row.SchemaVersion == 1 && matches(serializer.Deserialize<TEvent>(row.Payload)));
        Assert.AreEqual(1, matching, $"{messageType} 对当前实例必须恰好写入一次。");
    }

    private static HttpRequestMessage Authorized(HttpMethod method, string path, string token)
    {
        var request = new HttpRequestMessage(method, path);
        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token);
        return request;
    }

    private static HttpRequestMessage AuthorizedJson<T>(HttpMethod method, string path, string token, T body)
    {
        var request = Authorized(method, path, token);
        request.Content = JsonContent.Create(body);
        return request;
    }

    private sealed record PublishedRuntimeAssets(Guid DefinitionVersionId, Guid FormVersionId);

    /// <summary>读取退回目标旧步骤状态和严格执行序号的最小投影。</summary>
    private sealed class WorkflowReturnStepState
    {
        /// <summary>获取或设置步骤标识。</summary>
        public Guid Id { get; set; }

        /// <summary>获取或设置步骤状态机器码。</summary>
        public string StatusKey { get; set; } = string.Empty;

        /// <summary>获取或设置实例内严格单调执行序号。</summary>
        public long ExecutionSequence { get; set; }
    }

    /// <summary>读取 Workflow 通知 Outbox 载荷所需的最小投影。</summary>
    private sealed class WorkflowNotificationOutboxRecord
    {
        /// <summary>获取或设置事件模式版本。</summary>
        public int SchemaVersion { get; set; }

        /// <summary>获取或设置 MemoryPack 载荷。</summary>
        public byte[] Payload { get; set; } = [];
    }
}
