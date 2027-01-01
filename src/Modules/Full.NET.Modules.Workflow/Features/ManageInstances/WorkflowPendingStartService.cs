using System.Text.Json;
using System.Text.Json.Serialization;
using Full.NET.Abstractions.Results;
using Full.NET.Abstractions.Tenancy;
using Full.NET.Abstractions.Time;
using Full.NET.Data.Abstractions;
using Full.NET.Modules.Tenancy.Contracts;
using Full.NET.Modules.Workflow.Contracts;
using Full.NET.Modules.Workflow.Domain;
using Full.NET.Modules.Workflow.Persistence;

namespace Full.NET.Modules.Workflow.Features.ManageInstances;

/// <summary>仅投影确认所需的绑定，不公开父表单、附件、组织来源和其他发起人。</summary>
internal sealed record WorkflowPendingStart(Guid ItemId, Guid ParentInstanceId, Guid CallId, Guid DefinitionVersionId,
    string NodeKey, string NodeName, int SequenceNo, long Revision, DateTimeOffset CreatedAtUtc);
internal sealed record WorkflowPendingStartPage(IReadOnlyList<WorkflowPendingStart> Items, int Page, bool HasMore);

/// <summary>启动输入完全取自服务器固定项。调用人只能确认当前项及选择子版本明确要求的办理人。</summary>
[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
internal sealed record ConfirmWorkflowSubprocessRequest(Guid ParentInstanceId, Guid CallId, Guid DefinitionVersionId,
    long ExpectedRevision, IReadOnlyDictionary<string, IReadOnlyList<Guid>>? AssigneeSelections = null);

/// <summary>手动发起和后台自动发起共享同一创建事务、父锁与子项关联。查询结果不能代替提交时的复核。</summary>
internal sealed class WorkflowPendingStartService(IQueryExecutor query, ICurrentTenant tenant, IClock clock,
    IActiveTenantContextResolver tenants, ITenantFeatureEntitlementPort entitlements, WorkflowInstanceManagementService instances)
{
    public async Task<Result<WorkflowPendingStartPage>> ListAsync(Guid actor, int page, CancellationToken token)
    {
        if (page is < 1 or > 1000000 || actor == Guid.Empty)
            return Result<WorkflowPendingStartPage>.Failure(new(WorkflowErrorCodes.SchemaInvalid, "Invalid page.", ErrorType.Validation));
        var scope = WorkflowManagementScope.Resolve(tenant);
        if (await WorkflowTenantFeatureEntitlementGate.TryGetDenialAsync(scope, entitlements, token).ConfigureAwait(false) is { } denial)
            return WorkflowTenantFeatureEntitlementGate.Deny<WorkflowPendingStartPage>(denial);
        const int size = 20;
        var rows = await query.QueryAsync<WorkflowSubprocessItemRecord>(WorkflowSubprocessSql.ListMyPendingStarts,
            WorkflowSqlParameters.Create(("TenantScopeKey", scope.TenantScopeKey), ("ActorUserId", actor), ("Now", clock.UtcNow),
                ("FirstRow", (page - 1) * size + 1), ("LastRow", page * size + 1)), token).ConfigureAwait(false);
        var items = new List<WorkflowPendingStart>();
        foreach (var item in rows.Take(size))
        {
            var pending = await DescribeAsync(item, scope, actor, token).ConfigureAwait(false);
            if (pending is not null) items.Add(pending);
        }
        // 自动启动和协作撤权可能使本页没有可见项，后续页仍可继续查询。
        return Result<WorkflowPendingStartPage>.Success(new(items, page, rows.Count > size));
    }

    public async Task<Result<WorkflowInstanceResponse>> ConfirmAsync(Guid itemId, Guid actor, ConfirmWorkflowSubprocessRequest request,
        CancellationToken token)
    {
        static Result<WorkflowInstanceResponse> Missing() => Result<WorkflowInstanceResponse>.Failure(new(
            "workflow.subprocess.start_unavailable", "The pending child start is unavailable.", ErrorType.NotFound));
        var scope = WorkflowManagementScope.Resolve(tenant);
        if (actor == Guid.Empty || itemId == Guid.Empty || request.ParentInstanceId == Guid.Empty || request.CallId == Guid.Empty ||
            request.DefinitionVersionId == Guid.Empty || request.ExpectedRevision <= 0) return Missing();
        var item = await query.QuerySingleOrDefaultAsync<WorkflowSubprocessItemRecord>(WorkflowSubprocessSql.FindItem,
            WorkflowSqlParameters.Create(("Id", itemId), ("CallId", request.CallId), ("InstanceId", request.ParentInstanceId),
                ("TenantScopeKey", scope.TenantScopeKey)), token).ConfigureAwait(false);
        if (item is null || item.Revision != request.ExpectedRevision ||
            await DescribeAsync(item, scope, actor, token).ConfigureAwait(false) is not { } pending ||
            pending.DefinitionVersionId != request.DefinitionVersionId) return Missing();
        using var input = JsonDocument.Parse(item.InputJson);
        var start = new StartWorkflowInstanceRequest(pending.DefinitionVersionId, WorkflowChildStartContext.BusinessType,
            item.Id.ToString("D"), input.RootElement.Clone(), "workflow-child-" + item.Id.ToString("N"), AssigneeSelections: request.AssigneeSelections);
        return await instances.StartAsync(actor, start, token,
            childContext: new(item.InstanceId, item.CallId, item.Id, item.InputHash, item.Revision)).ConfigureAwait(false);
    }

    private async Task<WorkflowPendingStart?> DescribeAsync(WorkflowSubprocessItemRecord item, WorkflowManagementScope scope,
        Guid actor, CancellationToken token)
    {
        if (item.StarterUserId != actor || item.TenantScopeKey != scope.TenantScopeKey || item.StatusKey != "pending" ||
            item.ChildInstanceId is not null || item.InputHash != WorkflowSubprocessBindings.Hash(item.InputJson)) return null;
        var call = await query.QuerySingleOrDefaultAsync<WorkflowSubprocessCallRecord>(WorkflowSubprocessSql.Find,
            WorkflowSqlParameters.Create(("Id", item.CallId), ("InstanceId", item.InstanceId), ("TenantScopeKey", scope.TenantScopeKey)),
            token).ConfigureAwait(false);
        if (call is null || call.StatusKey is not ("requested" or "running") || call.CancellationRequested || call.ErrorCode is not null) return null;
        try
        {
            using var config = JsonDocument.Parse(call.PolicyJson);
            if (!WorkflowSubprocessPolicy.TryRead(config.RootElement, null, out var policy) || !policy.ManualStart ||
                policy.DefinitionVersionId != call.ChildDefinitionVersionId ||
                !await WorkflowCollaborationRuntimeGate.AllowsAsync(item.InstanceId, scope, actor, clock.UtcNow, query, token, tenants: tenants).ConfigureAwait(false))
                return null;
            var name = config.RootElement.TryGetProperty("nodeName", out var title) && title.ValueKind == JsonValueKind.String
                ? title.GetString() : null;
            return new(item.Id, item.InstanceId, item.CallId, call.ChildDefinitionVersionId, call.NodeKey,
                string.IsNullOrWhiteSpace(name) ? call.NodeKey : name, item.SequenceNo, item.Revision, item.CreatedAtUtc);
        }
        catch (JsonException) { return null; }
    }
}
