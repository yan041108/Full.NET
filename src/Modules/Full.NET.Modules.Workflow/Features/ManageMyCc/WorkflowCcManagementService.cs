using System.Text.Json;
using Full.NET.Modules.Workflow.Serialization;
using Full.NET.Abstractions.Messaging;
using Full.NET.Abstractions.Results;
using Full.NET.Abstractions.Tenancy;
using Full.NET.Abstractions.Time;
using Full.NET.Data.Abstractions;
using Full.NET.Modules.Workflow.Contracts;
using Full.NET.Modules.Workflow.Domain;
using Full.NET.Modules.Workflow.Persistence;
using Microsoft.Extensions.Options;

namespace Full.NET.Modules.Workflow.Features.ManageMyCc;

/// <summary>在可信租户和当前用户双边界内查询并标记工作流抄送记录。</summary>
/// <param name="queryExecutor">受控查询执行器。</param>
/// <param name="commandExecutor">显式 SQL 命令执行器。</param>
/// <param name="currentTenant">可信当前租户上下文。</param>
/// <param name="clock">统一 UTC 时钟。</param>
/// <param name="databaseOptions">数据库提供程序配置。</param>
internal sealed class WorkflowCcManagementService(
    IQueryExecutor queryExecutor,
    ICommandExecutor commandExecutor,
    ICurrentTenant currentTenant,
    IClock clock,
    IOptions<DatabaseOptions> databaseOptions, ICommandTransaction transaction, IActiveTenantContextResolver tenants)
{
    /// <summary>抄送查询不改变已读状态。按首次知会快照与固定发布版本的交集投影，协作撤权立即生效。</summary>
    public async Task<Result<WorkflowCcDetailResponse>> GetMineAsync(Guid ccId, Guid actorUserId, CancellationToken token)
    {
        static Result<WorkflowCcDetailResponse> Missing() => Result<WorkflowCcDetailResponse>.Failure(
            new(WorkflowErrorCodes.CcNotFound, "The workflow CC record was not found.", ErrorType.NotFound));
        var scope = WorkflowManagementScope.Resolve(currentTenant);
        var owned = await queryExecutor.QuerySingleOrDefaultAsync<WorkflowCcRecord>(WorkflowSql.FindOwnCcById,
            WorkflowSqlParameters.Create(("Id", ccId), ("RecipientUserId", actorUserId), ("TenantScopeKey", scope.TenantScopeKey)), token).ConfigureAwait(false);
        if (owned is null || !await WorkflowCollaborationRuntimeGate.AllowsAsync(owned.InstanceId, scope, actorUserId, clock.UtcNow,
                queryExecutor, token, tenants: tenants).ConfigureAwait(false)) return Missing();
        var fields = new List<WorkflowCcFieldResponse>();
        Result<WorkflowCcDetailResponse> Detail() => Result<WorkflowCcDetailResponse>.Success(
            new(owned.Id, owned.InstanceId, owned.StepId, owned.NodeKey, fields));
        if (owned.StepId is null) return Detail();
        var row = await queryExecutor.QuerySingleOrDefaultAsync<WorkflowAssigneeSnapshotRecord>(WorkflowSql.FindOwnCcSnapshot,
            WorkflowSqlParameters.Create(("Id", ccId), ("InstanceId", owned.InstanceId), ("RecipientUserId", actorUserId),
                ("TenantScopeKey", scope.TenantScopeKey)), token).ConfigureAwait(false);
        if (row is null) return Detail();
        var recipients = WorkflowCcDelivery.Read(row.AssigneeSnapshotJson, row.AssigneeSnapshotHash);
        if (recipients?.MemberUserIds?.Contains(actorUserId) != true) return Missing();
        if (recipients.CcDelivery is not { } delivery) return Detail();
        if (delivery.InstanceId != owned.InstanceId || delivery.StepId != owned.StepId ||
            delivery.NodeKey != owned.NodeKey || delivery.View?.Values is not { } values) return Missing();
        var asset = await queryExecutor.QuerySingleOrDefaultAsync<WorkflowRuntimeAssetRecord>(WorkflowSql.FindRuntimeAsset,
            WorkflowSqlParameters.Create(("DefinitionVersionId", delivery.DefinitionVersionId), ("TenantScopeKey", scope.TenantScopeKey)), token).ConfigureAwait(false);
        if (asset is null) return Missing();
        var draft = JsonSerializer.Deserialize(asset.CanonicalJson, WorkflowJsonSerializerContext.Default.WorkflowDefinitionDraft);
        var schema = JsonSerializer.Deserialize(asset.FormSchemaJson, WorkflowJsonSerializerContext.Default.WorkflowFormSchema);
        var node = draft?.Nodes.SingleOrDefault(item => item.NodeKey == owned.NodeKey && item.NodeTypeKey == "notify.cc");
        if (node is null || schema is null || !WorkflowCcVisibility.TryCapture(node.Config, schema, values, out var view) || view is null) return Missing();
        var allowed = WorkflowCcVisibility.ReadableFields(node.Config).ToHashSet(StringComparer.Ordinal);
        foreach (var field in schema.Sections.SelectMany(section => section.Fields).Where(item => allowed.Contains(item.FieldKey)))
            fields.Add(new(field.FieldKey, field.FieldTypeKey, view.Values.TryGetValue(field.FieldKey, out var value) ? WorkflowCcDisplayValue.Format(value) : null));
        return Detail();
    }

    /// <summary>读取当前用户抄送历史，每页最多读取 100 条，深链仍受本人范围和实时授权限制。</summary>
    /// <param name="actorUserId">可信当前用户标识。</param>
    /// <param name="cancellationToken">请求取消令牌。</param>
    /// <param name="page">从一开始的页号。</param>
    /// <param name="instanceId">可选的流程实例定位标识。</param>
    /// <returns>按到达时间倒序排列的抄送记录。</returns>
    public async Task<Result<IReadOnlyList<WorkflowCcResponse>>> ListMineAsync(
        Guid actorUserId,
        CancellationToken cancellationToken = default, int page = 1, Guid? instanceId = null)
    {
        if (page is < 1 or > 21474836 || instanceId == Guid.Empty)
            return Result<IReadOnlyList<WorkflowCcResponse>>.Failure(new(WorkflowErrorCodes.SchemaInvalid, "Invalid CC page or instance.", ErrorType.Validation));
        var scope = WorkflowManagementScope.Resolve(currentTenant);
        var statement = SqlStatementSelector.SelectReference(databaseOptions.Value.Provider, WorkflowSql.ListMyCcSqlServer,
            WorkflowSql.ListMyCcMySql, distributedReference: WorkflowSql.ListMyCcMySql);
        var rows = await queryExecutor.QueryAsync<WorkflowCcRecord>(
            statement,
            WorkflowSqlParameters.Create(
                ("TenantScopeKey", scope.TenantScopeKey),
                ("RecipientUserId", actorUserId),
                ("Take", 100), ("Offset", (page - 1) * 100),
                ("FilterInstance", instanceId.HasValue ? 1 : 0), ("InstanceId", instanceId ?? Guid.Empty)),
            cancellationToken).ConfigureAwait(false);
        var visible = new List<WorkflowCcResponse>(rows.Count);
        foreach (var row in rows)
            if (await WorkflowCollaborationRuntimeGate.AllowsAsync(row.InstanceId, scope, actorUserId, clock.UtcNow, queryExecutor,
                    cancellationToken, tenants: tenants).ConfigureAwait(false)) visible.Add(Map(row));
        return Result<IReadOnlyList<WorkflowCcResponse>>.Success(visible);
    }

    /// <summary>幂等标记当前用户自己的抄送记录为已读。</summary>
    /// <param name="ccId">抄送记录标识。</param>
    /// <param name="actorUserId">可信当前用户标识。</param>
    /// <param name="cancellationToken">请求取消令牌。</param>
    /// <returns>首次已读时间；记录越界时返回不泄露存在性的 NotFound。</returns>
    public async Task<Result<WorkflowCcReadResponse>> MarkReadAsync(
        Guid ccId,
        Guid actorUserId,
        CancellationToken cancellationToken = default)
    {
        var scope = WorkflowManagementScope.Resolve(currentTenant);
        var owned = await queryExecutor.QuerySingleOrDefaultAsync<WorkflowCcRecord>(WorkflowSql.FindOwnCcById,
            WorkflowSqlParameters.Create(("Id", ccId), ("RecipientUserId", actorUserId), ("TenantScopeKey", scope.TenantScopeKey)), cancellationToken).ConfigureAwait(false);
        if (owned is null || !await WorkflowCollaborationRuntimeGate.AllowsAsync(owned.InstanceId, scope, actorUserId, clock.UtcNow,
                queryExecutor, cancellationToken, tenants: tenants).ConfigureAwait(false)) return NotFound();
        if (owned.ReadAtUtc is { } readAt) return Result<WorkflowCcReadResponse>.Success(new(owned.Id, readAt));
        return await transaction.ExecuteResultAsync(async inner =>
        {
            if (await commandExecutor.ExecuteAsync(WorkflowSql.LockInstanceForTodoAction,
                    WorkflowSqlParameters.Create(("Id", owned.InstanceId), ("TenantScopeKey", scope.TenantScopeKey)), inner).ConfigureAwait(false) != 1 ||
                !await WorkflowCollaborationRuntimeGate.AllowsAsync(owned.InstanceId, scope, actorUserId, clock.UtcNow, queryExecutor, inner, commandExecutor).ConfigureAwait(false)) return NotFound();
            return await MarkReadCoreAsync(ccId, actorUserId, inner).ConfigureAwait(false);
        }, cancellationToken).ConfigureAwait(false);
    }

    private async Task<Result<WorkflowCcReadResponse>> MarkReadCoreAsync(Guid ccId, Guid actorUserId, CancellationToken cancellationToken)
    {
        var scope = WorkflowManagementScope.Resolve(currentTenant);
        var parameters = WorkflowSqlParameters.Create(
            ("Id", ccId),
            ("RecipientUserId", actorUserId),
            ("TenantScopeKey", scope.TenantScopeKey));
        var record = await queryExecutor.QuerySingleOrDefaultAsync<WorkflowCcRecord>(
            WorkflowSql.FindOwnCcById,
            parameters,
            cancellationToken).ConfigureAwait(false);
        if (record is null)
        {
            return NotFound();
        }

        if (record.ReadAtUtc is { } existingReadAtUtc)
        {
            return Result<WorkflowCcReadResponse>.Success(new(record.Id, existingReadAtUtc));
        }

        var readAtUtc = clock.UtcNow;
        var affected = await commandExecutor.ExecuteAsync(
            WorkflowSql.MarkOwnCcRead,
            WorkflowSqlParameters.Create(
                ("Id", ccId),
                ("RecipientUserId", actorUserId),
                ("TenantScopeKey", scope.TenantScopeKey),
                ("ReadAtUtc", readAtUtc)),
            cancellationToken).ConfigureAwait(false);
        if (affected != 1)
        {
            var replay = await queryExecutor.QuerySingleOrDefaultAsync<WorkflowCcRecord>(
                WorkflowSql.FindOwnCcById,
                parameters,
                cancellationToken).ConfigureAwait(false);
            return replay?.ReadAtUtc is { } replayReadAtUtc
                ? Result<WorkflowCcReadResponse>.Success(new(replay.Id, replayReadAtUtc))
                : NotFound();
        }

        return Result<WorkflowCcReadResponse>.Success(new(ccId, readAtUtc));
    }

    /// <summary>把持久化投影转换为不暴露接收人权威字段的 API 响应。</summary>
    /// <param name="record">当前用户已授权的持久化投影。</param>
    /// <returns>抄送 API 响应。</returns>
    private static WorkflowCcResponse Map(WorkflowCcRecord record) =>
        new(
            record.Id,
            record.InstanceId,
            record.StepId,
            record.NodeKey,
            record.BusinessType,
            record.BusinessId,
            record.BusinessTitle,
            record.CreatedAtUtc,
            record.ReadAtUtc);

    /// <summary>构造不泄露跨用户记录存在性的稳定 NotFound 结果。</summary>
    /// <returns>抄送记录不可见错误。</returns>
    private static Result<WorkflowCcReadResponse> NotFound() =>
        Result<WorkflowCcReadResponse>.Failure(new Error(
            WorkflowErrorCodes.CcNotFound,
            "The workflow CC record was not found.",
            ErrorType.NotFound));
}
