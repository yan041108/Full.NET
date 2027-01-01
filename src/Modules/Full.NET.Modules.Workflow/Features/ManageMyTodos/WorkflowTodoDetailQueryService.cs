using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Full.NET.Abstractions.Results;
using Full.NET.Abstractions.Tenancy;
using Full.NET.Abstractions.Time;
using Full.NET.Data.Abstractions;
using Full.NET.Modules.Workflow.Contracts;
using Full.NET.Modules.Workflow.Domain;
using Full.NET.Modules.Workflow.Features.FormAttachments;
using Full.NET.Modules.Workflow.Features.ManageInstances;
using Full.NET.Modules.Workflow.Persistence;
using Full.NET.Modules.Workflow.Serialization;
using Microsoft.Extensions.Options;

namespace Full.NET.Modules.Workflow.Features.ManageMyTodos;

/// <summary>按当前可信租户和办理人读取待办详情、表单运行态及退回候选。</summary>
internal sealed partial class WorkflowTodoDetailQueryService(
    IQueryExecutor queryExecutor,
    ICurrentTenant currentTenant,
    IOptions<DatabaseOptions> databaseOptions,
    IClock clock,
    WorkflowBranchStateCoordinator branchStates)
{
    /// <summary>读取当前办理人可见的表单字段、动作和历史快照。</summary>
    public async Task<Result<WorkflowTodoDetailResponse>> GetAsync(
        Guid todoId,
        Guid actorUserId,
        CancellationToken cancellationToken = default)
    {
        var scope = WorkflowManagementScope.Resolve(currentTenant);
        var todo = await queryExecutor.QuerySingleOrDefaultAsync<WorkflowTodoRuntimeRecord>(
            WorkflowSql.FindTodoById,
            WorkflowSqlParameters.Create(("Id", todoId), ("TenantScopeKey", scope.TenantScopeKey)),
            cancellationToken).ConfigureAwait(false);
        if (todo is null)
        {
            return DetailFailure(WorkflowErrorCodes.TodoNotActive, ErrorType.NotFound);
        }

        if (todo.AssigneeUserId != actorUserId)
        {
            return DetailFailure(WorkflowErrorCodes.TodoForbidden, ErrorType.Forbidden);
        }

        var instance = await queryExecutor.QuerySingleOrDefaultAsync<WorkflowInstanceRecord>(
            WorkflowSql.FindInstanceById,
            WorkflowSqlParameters.Create(("Id", todo.InstanceId),
                ("TenantScopeKey", scope.TenantScopeKey)), cancellationToken).ConfigureAwait(false);
        var asset = instance is null
            ? null
            : await queryExecutor.QuerySingleOrDefaultAsync<WorkflowRuntimeAssetRecord>(
                WorkflowSql.FindRuntimeAsset,
                WorkflowSqlParameters.Create(("DefinitionVersionId", instance.DefinitionVersionId),
                    ("TenantScopeKey", scope.TenantScopeKey)), cancellationToken).ConfigureAwait(false);
        var submission = await queryExecutor.QuerySingleOrDefaultAsync<WorkflowFormSubmissionRecord>(
            WorkflowSql.FindFormSubmissionByInstance,
            WorkflowSqlParameters.Create(("InstanceId", todo.InstanceId),
                ("TenantScopeKey", scope.TenantScopeKey)), cancellationToken).ConfigureAwait(false);
        submission = await branchStates.ReadAsync(todo, submission, scope.TenantScopeKey, cancellationToken).ConfigureAwait(false);
        if (todo.StatusKey != "active" && submission is not null)
        {
            var historyView = await queryExecutor.QuerySingleOrDefaultAsync<WorkflowTodoViewRecord>(WorkflowTodoViewSql.FindOwned,
                WorkflowSqlParameters.Create(("TodoId", todo.Id), ("ActorUserId", actorUserId), ("TenantScopeKey", scope.TenantScopeKey)), cancellationToken).ConfigureAwait(false);
            if (historyView is null) return DetailFailure(WorkflowErrorCodes.TodoNotActive, ErrorType.NotFound);
            submission = submission with { SubmissionJson = historyView.OutputJson ?? historyView.InputJson, Revision = historyView.OutputRevision ?? historyView.InputRevision };
        }
        if (instance is null || asset is null || submission is null)
        {
            return DetailFailure(WorkflowErrorCodes.VersionNotPublished, ErrorType.NotFound);
        }

        var schema = JsonSerializer.Deserialize(
            asset.FormSchemaJson,
            WorkflowJsonSerializerContext.Default.WorkflowFormSchema);
        var values = JsonSerializer.Deserialize(
            submission.SubmissionJson,
            WorkflowJsonSerializerContext.Default.DictionaryStringJsonElement);
        if (schema is null || values is null ||
            !WorkflowHumanActionPolicy.TryResolve(asset.CanonicalJson, todo.NodeKey, out var actions) ||
            !WorkflowNodeFieldPolicy.TryResolve(asset.CanonicalJson, todo.NodeKey, schema, out var policy))
        {
            return DetailFailure(WorkflowErrorCodes.SchemaInvalid, ErrorType.BusinessRule);
        }

        var view = policy!.CreateView(schema, values);
        if (todo.NodeTypeKey == WorkflowHumanActivityKinds.Vote)
            view = view with { FieldPolicies = view.FieldPolicies.ToDictionary(item => item.Key, _ => "readOnly", StringComparer.Ordinal) };
        var visibleSchema = JsonSerializer.SerializeToElement(
            view.Schema,
            WorkflowJsonSerializerContext.Default.WorkflowFormSchema);
        var visibleSubmission = JsonSerializer.SerializeToElement(
            view.Values,
            WorkflowJsonSerializerContext.Default.DictionaryStringJsonElement);
        var tally = todo.ApprovalModeKey is null
            ? null
            : await queryExecutor.QuerySingleOrDefaultAsync<WorkflowApprovalTallyRecord>(
                todo.ApprovalModeKey == "group" ? GroupTallyStatement : ApprovalTallyStatement,
                WorkflowSqlParameters.Create(("StepId", todo.StepId), ("InstanceId", todo.InstanceId)), cancellationToken)
                .ConfigureAwait(false);
        var supplemental = WorkflowHumanActivityKinds.IsApproval(todo.NodeTypeKey)
            ? await queryExecutor.QuerySingleOrDefaultAsync<WorkflowCountersignItemContextRecord>(WorkflowSql.FindCountersignItemByTodoId,
                WorkflowSqlParameters.Create(("TodoId", todo.Id), ("TenantScopeKey", scope.TenantScopeKey)), cancellationToken).ConfigureAwait(false) : null;
        IReadOnlyList<WorkflowApprovalGroupProgressResponse> groupProgress = [];
        if (todo.ApprovalModeKey == "group")
        {
            var rows = await queryExecutor.QueryAsync<WorkflowApprovalGroupProgressRecord>(
                SqlStatementSelector.SelectReference(databaseOptions.Value.Provider, WorkflowGroupApprovalSql.ListProgressSqlServer,
                    WorkflowGroupApprovalSql.ListProgressMySql, distributedReference: WorkflowGroupApprovalSql.ListProgressMySql),
                WorkflowSqlParameters.Create(("TodoId", todo.Id), ("StepId", todo.StepId), ("InstanceId", todo.InstanceId),
                    ("TenantScopeKey", scope.TenantScopeKey)), cancellationToken).ConfigureAwait(false);
            if (supplemental is not null && todo.StatusKey == "active")
            {
                // 补充办理人不占新席位；当前组从链的原待办读取，不能按补充人员碰巧所在的其他组推断。
                var originGroup = await queryExecutor.QuerySingleOrDefaultAsync<WorkflowApprovalGroupContextRecord>(WorkflowGroupApprovalSql.FindHistoryForTodo,
                    WorkflowSqlParameters.Create(("TodoId", supplemental.OriginTodoId), ("StepId", todo.StepId),
                        ("InstanceId", todo.InstanceId), ("TenantScopeKey", scope.TenantScopeKey)), cancellationToken).ConfigureAwait(false);
                if (originGroup is null) return DetailFailure(WorkflowErrorCodes.RevisionConflict, ErrorType.Conflict);
                rows = rows.Select(row => row with { CurrentGroup = row.Id == originGroup.Id ? 1 : 0 }).ToArray();
            }
            if (rows.Count is < 2 or > 8 || rows.Any(row => (row.ModeKey == "system"
                ? row.SlotCount != 0 || row.RequiredApprovalCount != 0 || row.StatusKey != "approved" || row.CurrentGroup != 0
                : row.SlotCount is < 1 or > 20 || row.RequiredApprovalCount < 1 || row.RequiredApprovalCount > row.SlotCount) ||
                row.ApprovedCount < 0 || row.RejectedCount < 0 || row.PendingCount < 0 || row.CancelledCount < 0 ||
                row.ApprovedCount + row.RejectedCount + row.PendingCount + row.CancelledCount != row.SlotCount))
                return DetailFailure(WorkflowErrorCodes.SchemaInvalid, ErrorType.BusinessRule);
            groupProgress = rows.Select(row => new WorkflowApprovalGroupProgressResponse(row.Id, row.GroupKey, row.GroupName,
                row.SequenceNo, row.ModeKey, row.RequiredApprovalCount, row.SlotCount, (int)row.ApprovedCount,
                (int)row.RejectedCount, (int)row.PendingCount, (int)row.CancelledCount, row.StatusKey, row.CurrentGroup == 1)).ToArray();
        }
        WorkflowTaskProgressResponse? taskProgress = null;
        if (todo.NodeTypeKey == WorkflowHumanActivityKinds.Task)
        {
            var task = await queryExecutor.QuerySingleOrDefaultAsync<WorkflowTaskContextRecord>(WorkflowTaskSql.FindHistoryForTodo,
                WorkflowSqlParameters.Create(("TodoId", todo.Id), ("TaskId", todo.StepId), ("InstanceId", todo.InstanceId),
                    ("ActorUserId", actorUserId), ("TenantScopeKey", scope.TenantScopeKey)), cancellationToken).ConfigureAwait(false);
            var counts = task is null ? null : await queryExecutor.QuerySingleOrDefaultAsync<WorkflowTaskTallyRecord>(
                SqlStatementSelector.SelectReference(databaseOptions.Value.Provider, WorkflowTaskSql.TallySqlServer,
                    WorkflowTaskSql.TallyMySql, distributedReference: WorkflowTaskSql.TallyMySql),
                WorkflowSqlParameters.Create(("TaskId", todo.StepId), ("InstanceId", todo.InstanceId)), cancellationToken).ConfigureAwait(false);
            if (task is null || new WorkflowTaskPolicy(task.CompletionModeKey).RequiredCompletions(task.MemberCount) != task.RequiredCompletionCount ||
                task.RequiredCompletionCount < 1 || counts is null || counts.CompletedCount < 0 || counts.PendingCount < 0 || counts.CancelledCount < 0 ||
                counts.CompletedCount + counts.PendingCount + counts.CancelledCount != task.MemberCount)
                return DetailFailure(WorkflowErrorCodes.SchemaInvalid, ErrorType.BusinessRule);
            taskProgress = new(task.CompletionModeKey, task.MemberCount, task.RequiredCompletionCount,
                (int)counts.CompletedCount, (int)counts.PendingCount, (int)counts.CancelledCount);
        }
        WorkflowClaimProgressResponse? claim = null;
        if (todo.NodeTypeKey == WorkflowHumanActivityKinds.Claim)
        {
            var pool = await queryExecutor.QuerySingleOrDefaultAsync<WorkflowClaimPoolRecord>(WorkflowClaimSql.FindPool,
                WorkflowSqlParameters.Create(("PoolId", todo.StepId), ("TenantScopeKey", scope.TenantScopeKey)), cancellationToken).ConfigureAwait(false);
            if (pool is null || pool.InstanceId != todo.InstanceId) return DetailFailure(WorkflowErrorCodes.SchemaInvalid, ErrorType.BusinessRule);
            var cycle = await queryExecutor.QuerySingleOrDefaultAsync<int>(WorkflowClaimSql.FindHistoryCycle,
                WorkflowSqlParameters.Create(("PoolId", pool.Id), ("InstanceId", todo.InstanceId), ("TodoId", todo.Id),
                    ("ActorUserId", actorUserId), ("TenantScopeKey", scope.TenantScopeKey)), cancellationToken).ConfigureAwait(false);
            if (cycle is < 1 or > WorkflowClaimPolicy.MaximumClaimCycles) return DetailFailure(WorkflowErrorCodes.SchemaInvalid, ErrorType.BusinessRule);
            claim = new(pool.StatusKey, pool.Revision, cycle, todo.StatusKey == "active" && pool.StatusKey == "claimed" &&
                pool.CurrentTodoId == todo.Id && pool.CurrentAssigneeUserId == actorUserId && pool.AllowRelease && cycle < WorkflowClaimPolicy.MaximumClaimCycles);
        }
        WorkflowVoteDetail? vote = null;
        if (todo.NodeTypeKey == WorkflowHumanActivityKinds.Vote)
        {
            var voteDetail = await ReadVoteDetailAsync(todo, instance, asset, scope, actorUserId, cancellationToken).ConfigureAwait(false);
            if (!voteDetail.IsSuccess) return Result<WorkflowTodoDetailResponse>.Failure(voteDetail.Error!);
            vote = voteDetail.Value;
        }
        var isApproval = WorkflowHumanActivityKinds.IsApproval(todo.NodeTypeKey);
        var delegation = await queryExecutor.QuerySingleOrDefaultAsync<WorkflowTodoDelegationRecord>(WorkflowTodoDelegationSql.FindForProxy,
            WorkflowSqlParameters.Create(("TodoId", todo.Id), ("TenantScopeKey", scope.TenantScopeKey)), cancellationToken).ConfigureAwait(false);
        var allowedActions = actions!.Actions.Where(action => (action != "release" || claim?.AllowRelease == true) &&
            (supplemental is null || action is "approve" or "reject" or "remind") &&
            (delegation is null || action is "approve" or "reject" or "complete" or "vote" or "remind")).Order(StringComparer.Ordinal).ToArray();
        var labels = allowedActions.Where(actions.ActionLabels.ContainsKey)
            .ToDictionary(key => key, key => actions.ActionLabels[key], StringComparer.Ordinal);
        if (vote?.Form.AllowAbstain == true && allowedActions.Contains("vote", StringComparer.Ordinal) &&
            actions.ActionLabels.TryGetValue("abstain", out var abstainLabel)) labels.Add("abstain", abstainLabel);
        return Result<WorkflowTodoDetailResponse>.Success(new(
            todo.Id, todo.InstanceId, todo.StepId, todo.AssigneeUserId,
            todo.StatusKey, todo.Revision, asset.FormVersionId,
            visibleSchema, visibleSubmission, view.FieldPolicies,
            submission.Revision)
        {
            AttachmentNames = await WorkflowAttachmentNameReader.ReadAsync(todo.InstanceId, scope, view.Schema, view.Values, queryExecutor, cancellationToken).ConfigureAwait(false),
            ActivityKindKey = todo.NodeTypeKey,
            TaskProgress = taskProgress,
            VoteForm = vote?.Form,
            VoteProgress = vote?.Progress,
            ClaimProgress = claim,
            ApprovalGroups = groupProgress,
            AllowedActions = allowedActions,
            ActionLabels = labels.Count == 0 ? null : labels,
            SignRequired = actions.SignRequired,
            CommentRequired = actions.CommentRequired,
            ApprovalModeKey = isApproval ? todo.ApprovalModeKey ?? "single" : "none",
            RequiredApprovalCount = isApproval ? todo.RequiredApprovalCount ?? 1 : 0,
            ApprovedCount = isApproval ? (int)(tally?.ApprovedCount ?? 0) : 0,
            RejectedCount = isApproval ? (int)(tally?.RejectedCount ?? 0) : 0,
            PendingCount = isApproval ? (int)(tally?.PendingCount ?? 1) : 0,
        });
    }

    public async Task<Result<WorkflowTodoRuntimeResponse>> GetRuntimeAsync(
        Guid todoId,
        Guid actorUserId,
        CancellationToken cancellationToken)
    {
        var result = await GetAsync(todoId, actorUserId, cancellationToken).ConfigureAwait(false);
        if (!result.IsSuccess)
        {
            return Result<WorkflowTodoRuntimeResponse>.Failure(result.Error!);
        }

        var detail = result.Value!;
        var scope = WorkflowManagementScope.Resolve(currentTenant);
        var version = await queryExecutor.QuerySingleOrDefaultAsync<WorkflowFormVersionRecord>(WorkflowSql.FindFormVersionById,
            WorkflowSqlParameters.Create(("Id", detail.FormVersionId), ("TenantScopeKey", scope.TenantScopeKey)), cancellationToken).ConfigureAwait(false);
        JsonElement? webRender = null;
        if (version is not null)
        {
            using var json = JsonDocument.Parse(version.WebRenderSchemaJson);
            if (json.RootElement.TryGetProperty("widgetList", out _))
            {
                var bindings = await WorkflowDesignerRelease.ReadBindingsAsync(queryExecutor, detail.FormVersionId, scope, cancellationToken).ConfigureAwait(false);
                if (!WorkflowDesignerRelease.Matches(bindings)) return Result<WorkflowTodoRuntimeResponse>.Failure(new Error(WorkflowErrorCodes.FormExtensionForbidden, "The published renderer is unavailable.", ErrorType.Conflict));
                webRender = WorkflowDesignerAsset.CreateRuntimeView(version.WebRenderSchemaJson, detail.FieldPolicies);
                if (webRender is null) return Result<WorkflowTodoRuntimeResponse>.Failure(new Error(WorkflowErrorCodes.FormExtensionForbidden, "The form contains dependencies outside the authorized field view.", ErrorType.Validation));
                webRender = WorkflowDesignerRelease.AttachAuthorizedBindings(webRender.Value, bindings!, detail.FieldPolicies);
            }
        }
        return Result<WorkflowTodoRuntimeResponse>.Success(new(
            detail.Id, detail.InstanceId, detail.StepId, detail.AssigneeUserId,
            detail.StatusKey, detail.Revision, detail.FormVersionId,
            HashUtf8(detail.FormSchema.GetRawText()), detail.FormSchema,
            detail.Submission, detail.FieldPolicies, detail.SubmissionRevision)
        {
            AttachmentNames = detail.AttachmentNames,
            WebRenderJson = webRender,
            ApprovalGroups = detail.ApprovalGroups,
            AllowedActions = detail.AllowedActions,
            ActionLabels = detail.ActionLabels,
            SignRequired = detail.SignRequired,
            CommentRequired = detail.CommentRequired,
            ActivityKindKey = detail.ActivityKindKey,
            TaskProgress = detail.TaskProgress,
            VoteForm = detail.VoteForm,
            VoteProgress = detail.VoteProgress,
            ClaimProgress = detail.ClaimProgress,
            ApprovalModeKey = detail.ApprovalModeKey,
            RequiredApprovalCount = detail.RequiredApprovalCount,
            ApprovedCount = detail.ApprovedCount,
            RejectedCount = detail.RejectedCount,
            PendingCount = detail.PendingCount,
        });
    }

    /// <summary>列出当前办理人可以选择的历史人工审批退回目标。</summary>
    /// <param name="todoId">当前活动待办标识。</param>
    /// <param name="actorUserId">当前认证用户标识。</param>
    /// <param name="page">从一开始的页码。</param>
    /// <param name="pageSize">单页候选数，限制为 1～100。</param>
    /// <param name="cancellationToken">取消当前异步操作的令牌。</param>
    /// <returns>按最近完成顺序排列的合法退回目标，或稳定业务错误。</returns>
    public async Task<Result<IReadOnlyList<WorkflowTodoReturnTargetResponse>>> ListReturnTargetsAsync(
        Guid todoId,
        Guid actorUserId,
        int page,
        int pageSize,
        CancellationToken cancellationToken = default)
    {
        var configuredError = await GetConfiguredActionErrorAsync(queryExecutor, currentTenant, todoId, actorUserId, "return", cancellationToken).ConfigureAwait(false);
        if (configuredError is not null) return Result<IReadOnlyList<WorkflowTodoReturnTargetResponse>>.Failure(configuredError);
        page = Math.Max(page, 1);
        pageSize = Math.Clamp(pageSize, 1, 100);
        var offset = (long)(page - 1) * pageSize;
        var scope = WorkflowManagementScope.Resolve(currentTenant);
        var todo = await queryExecutor.QuerySingleOrDefaultAsync<WorkflowTodoRuntimeRecord>(
            WorkflowSql.FindTodoById,
            WorkflowSqlParameters.Create(("Id", todoId), ("TenantScopeKey", scope.TenantScopeKey)),
            cancellationToken).ConfigureAwait(false);
        if (todo is null)
        {
            return ReturnTargetsFailure(WorkflowErrorCodes.TodoNotActive, ErrorType.NotFound);
        }

        if (todo.AssigneeUserId != actorUserId)
        {
            return ReturnTargetsFailure(WorkflowErrorCodes.TodoForbidden, ErrorType.Forbidden);
        }

        var instance = await queryExecutor.QuerySingleOrDefaultAsync<WorkflowInstanceRecord>(
            WorkflowSql.FindInstanceById,
            WorkflowSqlParameters.Create(("Id", todo.InstanceId),
                ("TenantScopeKey", scope.TenantScopeKey)), cancellationToken).ConfigureAwait(false);
        if (todo.StatusKey != "active" || instance?.StatusKey != "active")
        {
            return ReturnTargetsFailure(WorkflowErrorCodes.InvalidTransition, ErrorType.Conflict);
        }

        var state = await new WorkflowReturnScopeReader(queryExecutor, databaseOptions).ReadAsync(instance, todo.StepId, cancellationToken).ConfigureAwait(false);
        var asset = await queryExecutor.QuerySingleOrDefaultAsync<WorkflowRuntimeAssetRecord>(WorkflowSql.FindRuntimeAsset,
            WorkflowSqlParameters.Create(("DefinitionVersionId", instance.DefinitionVersionId), ("TenantScopeKey", scope.TenantScopeKey)), cancellationToken).ConfigureAwait(false);
        var definition = asset is null ? null : JsonSerializer.Deserialize(asset.CanonicalJson, WorkflowJsonSerializerContext.Default.WorkflowDefinitionDraft);
        var schema = asset is null ? null : JsonSerializer.Deserialize(asset.FormSchemaJson, WorkflowJsonSerializerContext.Default.WorkflowFormSchema);
        if (state is null || definition is null || schema is null || !WorkflowRuntimePlan.TryCreate(definition, schema, out var plan))
            return Result<IReadOnlyList<WorkflowTodoReturnTargetResponse>>.Success([]);
        var allowed = state.Bindings.Select(binding => binding.StepId).Distinct()
            .Where(id => state.TrySelect(instance, plan!, todo.StepId, id, out _)).ToArray();
        if (allowed.Length == 0 || offset > int.MaxValue) return Result<IReadOnlyList<WorkflowTodoReturnTargetResponse>>.Success([]);
        var statement = SqlStatementSelector.SelectReference(databaseOptions.Value.Provider, WorkflowSql.ListTodoReturnTargetsSqlServer,
            WorkflowSql.ListTodoReturnTargetsMySql, distributedReference: WorkflowSql.ListTodoReturnTargetsMySql);
        var rows = await queryExecutor.QueryAsync<WorkflowTodoReturnTargetRecord>(statement,
            WorkflowSqlParameters.Create(("InstanceId", instance.Id), ("TenantScopeKey", scope.TenantScopeKey),
                ("AncestorStepIds", allowed), ("Offset", 0L), ("PageSize", WorkflowDefinitionCompiler.MaximumNodes)), cancellationToken).ConfigureAwait(false);
        return Result<IReadOnlyList<WorkflowTodoReturnTargetResponse>>.Success(rows.Where(row => allowed.Contains(row.StepId))
            .Skip((int)offset).Take(pageSize).Select(row => new WorkflowTodoReturnTargetResponse(row.StepId, row.NodeKey, row.AssigneeUserId, row.CompletedAtUtc)).ToArray());
    }

    /// <summary>按可信作用域复核办理人与发布时的动作策略，供查询和命令共同使用。</summary>
    internal static async Task<Error?> GetConfiguredActionErrorAsync(IQueryExecutor queryExecutor, ICurrentTenant currentTenant, Guid todoId, Guid actorId, string actionKey, CancellationToken token)
    {
        var scope = WorkflowManagementScope.Resolve(currentTenant);
        var todo = await queryExecutor.QuerySingleOrDefaultAsync<WorkflowTodoRuntimeRecord>(WorkflowSql.FindTodoById,
            WorkflowSqlParameters.Create(("Id", todoId), ("TenantScopeKey", scope.TenantScopeKey)), token).ConfigureAwait(false);
        if (todo is null) return new Error(WorkflowErrorCodes.TodoNotActive, "The workflow todo was not found.", ErrorType.NotFound);
        if (todo.AssigneeUserId != actorId) return new Error(WorkflowErrorCodes.TodoForbidden, "The workflow todo belongs to another actor.", ErrorType.Forbidden);
        if (actionKey is not ("approve" or "reject" or "remind") && await queryExecutor.QuerySingleOrDefaultAsync<WorkflowCountersignItemContextRecord>(
            WorkflowSql.FindCountersignItemByTodoId, WorkflowSqlParameters.Create(("TodoId", todo.Id), ("TenantScopeKey", scope.TenantScopeKey)), token).ConfigureAwait(false) is not null)
            return new(WorkflowErrorCodes.TodoActionForbidden, "A supplemental signer cannot manage the original activity.", ErrorType.Forbidden);
        if (actionKey is not ("approve" or "reject" or "complete" or "vote" or "remind") &&
            await queryExecutor.QuerySingleOrDefaultAsync<WorkflowTodoDelegationRecord>(WorkflowTodoDelegationSql.FindForProxy,
                WorkflowSqlParameters.Create(("TodoId", todo.Id), ("TenantScopeKey", scope.TenantScopeKey)), token).ConfigureAwait(false) is not null)
            return new(WorkflowErrorCodes.TodoActionForbidden, "A proxy cannot manage the original activity.", ErrorType.Forbidden);
        var instance = await queryExecutor.QuerySingleOrDefaultAsync<WorkflowInstanceRecord>(WorkflowSql.FindInstanceById,
            WorkflowSqlParameters.Create(("Id", todo.InstanceId), ("TenantScopeKey", scope.TenantScopeKey)), token).ConfigureAwait(false);
        var asset = instance is null ? null : await queryExecutor.QuerySingleOrDefaultAsync<WorkflowRuntimeAssetRecord>(WorkflowSql.FindRuntimeAsset,
            WorkflowSqlParameters.Create(("DefinitionVersionId", instance.DefinitionVersionId), ("TenantScopeKey", scope.TenantScopeKey)), token).ConfigureAwait(false);
        if (asset is null || !WorkflowHumanActionPolicy.TryResolve(asset.CanonicalJson, todo.NodeKey, out var policy))
            return new Error(WorkflowErrorCodes.SchemaInvalid, "The node action policy is unavailable.", ErrorType.Validation);
        return policy!.Actions.Contains(actionKey) ? null : new Error(WorkflowErrorCodes.TodoActionForbidden, "The published node does not allow this action.", ErrorType.Forbidden);
    }

    private static string HashUtf8(string value) =>
        Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(value)));

    private SqlStatement ApprovalTallyStatement =>
        SqlStatementSelector.SelectReference(databaseOptions.Value.Provider, WorkflowSql.FindApprovalTallyByStepSqlServer,
            WorkflowSql.FindApprovalTallyByStepMySql, distributedReference: WorkflowSql.FindApprovalTallyByStepMySql);

    private SqlStatement GroupTallyStatement => SqlStatementSelector.SelectReference(databaseOptions.Value.Provider, WorkflowGroupApprovalSql.TallyGroupsSqlServer,
        WorkflowGroupApprovalSql.TallyGroupsMySql, distributedReference: WorkflowGroupApprovalSql.TallyGroupsMySql);

    private static Result<WorkflowTodoDetailResponse> DetailFailure(string code, ErrorType type) =>
        Result<WorkflowTodoDetailResponse>.Failure(
            new Error(code, "The workflow todo detail operation failed.", type));

    /// <summary>构造合法退回目标查询的稳定错误结果。</summary>
    /// <param name="code">稳定错误码。</param>
    /// <param name="type">错误分类。</param>
    /// <returns>失败结果。</returns>
    private static Result<IReadOnlyList<WorkflowTodoReturnTargetResponse>> ReturnTargetsFailure(
        string code,
        ErrorType type) =>
        Result<IReadOnlyList<WorkflowTodoReturnTargetResponse>>.Failure(
            new Error(code, "The workflow todo return target query failed.", type));
}
