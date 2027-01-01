using Full.NET.Abstractions.Ids;
using Full.NET.Abstractions.Messaging;
using Full.NET.Abstractions.Results;
using Full.NET.Abstractions.Tenancy;
using Full.NET.Abstractions.Time;
using Full.NET.Data.Abstractions;
using Full.NET.Modules.Notifications.Configuration;
using Full.NET.Modules.Notifications.Contracts;
using Full.NET.Modules.Notifications.Features;
using Full.NET.Modules.Notifications.Persistence;
using Full.NET.Modules.Notifications.Providers.DingTalk;
using Full.NET.Modules.Notifications.Providers.Smtp;
using Full.NET.Modules.Workflow.Contracts;
using Microsoft.Extensions.Options;

namespace Full.NET.Modules.Notifications.Features.ManageDingTalkApprovalSync;

/// <summary>
/// 钉钉审批镜像同步服务；Full.NET Workflow 保持流程权威，本服务只维护可观测镜像与补偿出站。
/// </summary>
internal sealed partial class DingTalkApprovalSyncService(
    IQueryExecutor queryExecutor,
    ICommandExecutor commandExecutor,
    ICommandTransaction transaction,
    ICurrentTenant currentTenant,
    IClock clock,
    IIdGenerator idGenerator,
    INotificationSecretResolver secretResolver,
    DingTalkAccessTokenCache tokenCache,
    IDingTalkTransport transport,
    IOptions<DingTalkApprovalSyncOptions> options,
    IOptions<DatabaseOptions> databaseOptions,
    DingTalkApprovalPollCursor? pollCursor = null,
    IWorkflowInstanceReadAccess? workflowReadAccess = null)
{
    private const string CreationUnconfirmed = "creation_unconfirmed";
    private const string ReconciliationPending = "creation_reconciliation_pending";
    private const string SecretMissing = "secret_missing";
    private const string TokenUnavailable = "token_unavailable";

    private readonly DingTalkApprovalPollCursor _pollCursor = pollCursor ?? new();
    private readonly DingTalkApprovalSyncOptions _options = options.Value;

    public async Task<Result<PagedResult<DingTalkApprovalSyncResponse>>> ListAsync(
        int page,
        int pageSize,
        CancellationToken cancellationToken)
    {
        var scope = NotificationInboxScope.Resolve(currentTenant);
        page = Math.Max(page, 1);
        pageSize = Math.Clamp(pageSize, 1, 100);
        var offset = (long)(page - 1) * pageSize;
        var total = await queryExecutor.QuerySingleOrDefaultAsync<long>(
                DingTalkApprovalSyncSql.CountForScope,
                NotificationPlatformSqlParameters.Create(("TenantScopeKey", scope.TenantScopeKey)),
                cancellationToken)
            .ConfigureAwait(false);
        var statement = SqlStatementSelector.SelectReference(databaseOptions.Value.Provider,
            DingTalkApprovalSyncSql.ListForScopeSqlServer, DingTalkApprovalSyncSql.ListForScopeMySql,
            distributedReference: DingTalkApprovalSyncSql.ListForScopeMySql);
        var rows = await queryExecutor.QueryAsync<DingTalkApprovalSyncRecord>(
                statement,
                NotificationPlatformSqlParameters.Create(
                    ("TenantScopeKey", scope.TenantScopeKey),
                    ("Offset", offset),
                    ("PageSize", pageSize)),
                cancellationToken)
            .ConfigureAwait(false);
        return Result<PagedResult<DingTalkApprovalSyncResponse>>.Success(
            new PagedResult<DingTalkApprovalSyncResponse>(
                rows.Select(Map).ToArray(),
                page,
                pageSize,
                total));
    }

    public async Task<Result<DingTalkApprovalSyncResponse>> GetByIdAsync(
        Guid syncId,
        CancellationToken cancellationToken)
    {
        var record = await FindScopedAsync(syncId, cancellationToken).ConfigureAwait(false);
        return record is null
            ? NotFound()
            : Result<DingTalkApprovalSyncResponse>.Success(Map(record));
    }

    public async Task<Result<DingTalkApprovalSyncResponse>> CreateAsync(
        Guid actorUserId,
        CreateDingTalkApprovalSyncRequest request,
        CancellationToken cancellationToken)
    {
        if (!_options.Enabled || workflowReadAccess is null)
        {
            return Result<DingTalkApprovalSyncResponse>.Failure(Disabled());
        }

        var originatorUserId = request.OriginatorUserId?.Trim();
        var title = request.Title?.Trim();
        var summary = NormalizeSummary(request.Summary);
        if (request.WorkflowInstanceId == Guid.Empty
            || string.IsNullOrEmpty(originatorUserId)
            || !DingTalkNotificationProviderAdapter.IsValidDingTalkUserId(originatorUserId)
            || request.DeptId <= 0
            || string.IsNullOrEmpty(title)
            || title.Length > 256
            || summary is { Length: > 2000 })
        {
            return Result<DingTalkApprovalSyncResponse>.Failure(ValidationFailed());
        }

        // 由工作流在消息中心事务之外按当前作用域校验实例与操作者的关系。
        var access = await workflowReadAccess.CheckReadAccessAsync(request.WorkflowInstanceId, actorUserId, cancellationToken)
            .ConfigureAwait(false);
        if (!access.IsSuccess)
        {
            return Result<DingTalkApprovalSyncResponse>.Failure(access.Error!);
        }

        var normalized = request with { OriginatorUserId = originatorUserId, Title = title, Summary = summary };
        var scope = NotificationInboxScope.Resolve(currentTenant);
        var existing = await FindByWorkflowInstanceAsync(scope, normalized.WorkflowInstanceId, cancellationToken)
            .ConfigureAwait(false);
        if (existing is not null)
        {
            return ResolveRegistrationReplay(existing, normalized);
        }

        try
        {
            return await transaction.ExecuteResultAsync(
                token => CreateCoreAsync(scope, actorUserId, normalized, token),
                cancellationToken).ConfigureAwait(false);
        }
        catch (DataCommandException exception) when (exception.Kind == DataCommandFailureKind.UniqueConstraint)
        {
            // 事务回滚后读取获胜记录，避免沿用失败事务或把其他唯一键冲突当成重提。
            var winner = await FindByWorkflowInstanceAsync(scope, normalized.WorkflowInstanceId, cancellationToken)
                .ConfigureAwait(false);
            if (winner is null)
            {
                throw;
            }

            return ResolveRegistrationReplay(winner, normalized);
        }
    }

    public async Task<int> ProcessPendingAsync(CancellationToken cancellationToken)
    {
        await _pollCursor.Gate.WaitAsync(cancellationToken).ConfigureAwait(false);
        try
        {
            return await ProcessPendingCoreAsync(cancellationToken).ConfigureAwait(false);
        }
        finally
        {
            _pollCursor.Gate.Release();
        }
    }

    private async Task<int> ProcessPendingCoreAsync(CancellationToken cancellationToken)
    {
        if (!_options.Enabled)
        {
            return 0;
        }

        var statement = SqlStatementSelector.SelectReference(databaseOptions.Value.Provider,
            DingTalkApprovalSyncSql.ListPollCandidates, DingTalkApprovalSyncSql.ListPollCandidatesMySql,
            distributedReference: DingTalkApprovalSyncSql.ListPollCandidatesMySql);
        var rows = await queryExecutor.QueryAsync<DingTalkApprovalSyncRecord>(
                statement,
                NotificationPlatformSqlParameters.Create(
                    ("PendingOutbound", DingTalkApprovalSyncStatusKeys.PendingOutbound),
                    ("Running", DingTalkApprovalSyncStatusKeys.Running),
                    ("BatchSize", 20),
                    ("HasCursor", _pollCursor.Id is null ? 0 : 1),
                    ("AfterCreatedAtUtc", _pollCursor.CreatedAtUtc),
                    ("AfterId", _pollCursor.Id)),
                cancellationToken)
            .ConfigureAwait(false);
        var processed = 0;
        foreach (var row in rows)
        {
            cancellationToken.ThrowIfCancellationRequested();
            if (await ProcessRecordAsync(row, cancellationToken).ConfigureAwait(false))
            {
                processed++;
            }
        }

        _pollCursor.Id = rows.Count == 20 ? rows[^1].Id : null;
        if (rows.Count > 0) _pollCursor.CreatedAtUtc = rows[^1].CreatedAtUtc;
        return processed;
    }

    private Task<DingTalkApprovalSyncRecord?> FindByWorkflowInstanceAsync(
        NotificationInboxScope scope,
        Guid workflowInstanceId,
        CancellationToken cancellationToken) =>
        queryExecutor.QuerySingleOrDefaultAsync<DingTalkApprovalSyncRecord>(
            DingTalkApprovalSyncSql.FindByWorkflowInstance,
            NotificationPlatformSqlParameters.Create(
                ("TenantScopeKey", scope.TenantScopeKey),
                ("WorkflowInstanceId", workflowInstanceId)),
            cancellationToken);

    private Result<DingTalkApprovalSyncResponse> ResolveRegistrationReplay(
        DingTalkApprovalSyncRecord existing,
        CreateDingTalkApprovalSyncRequest request)
    {
        if (existing.OriginatorUserId == request.OriginatorUserId
            && existing.DeptId == request.DeptId
            && existing.Title == request.Title
            && NormalizeSummary(existing.Summary) == request.Summary)
        {
            return Result<DingTalkApprovalSyncResponse>.Success(Map(existing));
        }

        return Result<DingTalkApprovalSyncResponse>.Failure(new Error(
            NotificationsErrorCodes.ApprovalRegistrationConflict,
            "The workflow instance already has a mirror with different registration details.",
            ErrorType.Conflict));
    }

    private static string? NormalizeSummary(string? summary) =>
        string.IsNullOrWhiteSpace(summary) ? null : summary.Trim();

    private async Task<Result<DingTalkApprovalSyncResponse>> CreateCoreAsync(
        NotificationInboxScope scope,
        Guid actorUserId,
        CreateDingTalkApprovalSyncRequest request,
        CancellationToken cancellationToken)
    {
        var now = clock.UtcNow;
        var id = idGenerator.NewId();
        var idempotencyKey = $"{request.WorkflowInstanceId:N}";
        await commandExecutor.ExecuteAsync(
                DingTalkApprovalSyncSql.Insert,
                NotificationPlatformSqlParameters.Create(
                    ("Id", id),
                    ("TenantScopeKey", scope.TenantScopeKey),
                    ("WorkflowInstanceId", request.WorkflowInstanceId),
                    ("IdempotencyKey", idempotencyKey),
                    ("DingTalkProcessInstanceId", null),
                    ("ProcessCode", _options.ProcessCode),
                    ("OriginatorUserId", request.OriginatorUserId),
                    ("DeptId", request.DeptId),
                    ("Title", request.Title),
                    ("Summary", request.Summary),
                    ("StatusKey", DingTalkApprovalSyncStatusKeys.PendingOutbound),
                    ("ExternalStatusKey", null),
                    ("ExternalResultKey", null),
                    ("LastErrorCode", null),
                    ("LastSyncedAtUtc", null),
                    ("CreatedAtUtc", now),
                    ("UpdatedAtUtc", null),
                    ("CreatedByUserId", actorUserId)),
                cancellationToken)
            .ConfigureAwait(false);
        var created = await FindScopedAsync(id, cancellationToken).ConfigureAwait(false);
        return created is null
            ? Result<DingTalkApprovalSyncResponse>.Failure(ValidationFailed())
            : Result<DingTalkApprovalSyncResponse>.Success(Map(created));
    }

    public async Task<Result<DingTalkApprovalSyncResponse>> RetryAsync(
        Guid syncId,
        CancellationToken cancellationToken)
    {
        var record = await FindScopedAsync(syncId, cancellationToken).ConfigureAwait(false);
        if (record is null)
        {
            return NotFound();
        }

        if (!CanSubmitOutbound(record))
        {
            return Result<DingTalkApprovalSyncResponse>.Failure(new Error(
                NotificationsErrorCodes.DeliveryRetryConflict,
                "The approval sync record cannot be retried in its current state.",
                ErrorType.Conflict));
        }

        await ProcessRecordAsync(record, cancellationToken).ConfigureAwait(false);
        var refreshed = await FindScopedAsync(syncId, cancellationToken).ConfigureAwait(false);
        return refreshed is null
            ? NotFound()
            : Result<DingTalkApprovalSyncResponse>.Success(Map(refreshed));
    }

    public async Task<Result<DingTalkApprovalSyncCallbackAcceptedResponse>> ApplyCallbackAsync(
        VerifiedDingTalkApprovalSyncCallback callback,
        CancellationToken cancellationToken)
    {
        var mappedStatus = MapExternalStatus(callback.ExternalStatusKey);
        if (mappedStatus is null || !IsValidMirrorResult(callback.ExternalResultKey))
            return Result<DingTalkApprovalSyncCallbackAcceptedResponse>.Failure(ValidationFailed());

        var record = await FindBoundMirrorAsync(callback.ProcessInstanceId, cancellationToken).ConfigureAwait(false);
        if (record is null)
            return Result<DingTalkApprovalSyncCallbackAcceptedResponse>.Failure(NotFound().Error!);

        // 重复、迟到或并发输掉的回调仍返回已保存状态，避免将旧事件当成需再次投递的失败。
        var status = record.StatusKey;
        if (status == DingTalkApprovalSyncStatusKeys.Running && mappedStatus != status)
        {
            if (await TryApplyMirrorTerminalAsync(record, mappedStatus, callback.ExternalStatusKey,
                    callback.ExternalResultKey, cancellationToken).ConfigureAwait(false))
            {
                status = mappedStatus;
            }
            else
            {
                var current = await FindBoundMirrorAsync(callback.ProcessInstanceId, cancellationToken).ConfigureAwait(false);
                if (current is null)
                    return Result<DingTalkApprovalSyncCallbackAcceptedResponse>.Failure(NotFound().Error!);
                status = current.StatusKey;
            }
        }

        return Result<DingTalkApprovalSyncCallbackAcceptedResponse>.Success(
            new DingTalkApprovalSyncCallbackAcceptedResponse(record.Id, status));
    }

    private Task<DingTalkApprovalSyncRecord?> FindBoundMirrorAsync(string processInstanceId, CancellationToken cancellationToken) =>
        queryExecutor.QuerySingleOrDefaultAsync<DingTalkApprovalSyncRecord>(
            DingTalkApprovalSyncSql.FindByProcessInstanceId,
            NotificationPlatformSqlParameters.Create(("DingTalkProcessInstanceId", processInstanceId)),
            cancellationToken);

    private async Task<bool> ProcessRecordAsync(
        DingTalkApprovalSyncRecord record,
        CancellationToken cancellationToken)
    {
        var outbound = CanSubmitOutbound(record);
        if (!_options.Enabled || (!outbound && record.StatusKey != DingTalkApprovalSyncStatusKeys.Running))
        {
            return false;
        }

        var now = clock.UtcNow;
        try
        {
            var appSecret = await secretResolver
                .ResolveAsync(Providers.DingTalk.DingTalkNotificationProviderAdapter.ProviderTypeKeyValue, _options.AppSecretReference, cancellationToken)
                .ConfigureAwait(false);
            if (string.IsNullOrEmpty(appSecret))
            {
                await MarkFailedAsync(record, SecretMissing, now, cancellationToken)
                    .ConfigureAwait(false);
                return false;
            }

            var accessToken = await tokenCache
                .GetOrRefreshAsync(_options.AppKey, appSecret, cancellationToken)
                .ConfigureAwait(false);
            if (outbound)
            {
                return await SubmitOutboundAsync(record, accessToken, cancellationToken).ConfigureAwait(false);
            }

            if (string.IsNullOrWhiteSpace(record.DingTalkProcessInstanceId))
            {
                return false;
            }

            var snapshot = await transport
                .GetProcessInstanceAsync(accessToken, record.DingTalkProcessInstanceId, cancellationToken)
                .ConfigureAwait(false);
            var mappedStatus = MapExternalStatus(snapshot.Status);
            if (snapshot.ProcessInstanceId != record.DingTalkProcessInstanceId || mappedStatus is null
                || mappedStatus == record.StatusKey || !IsValidMirrorResult(snapshot.Result))
            {
                return false;
            }

            return await TryApplyMirrorTerminalAsync(record, mappedStatus, snapshot.Status, snapshot.Result, cancellationToken)
                .ConfigureAwait(false);
        }
        catch (DingTalkTransportException)
        {
            await MarkFailedAsync(record, outbound ? TokenUnavailable : "transport_failed", now, cancellationToken)
                .ConfigureAwait(false);
            return false;
        }
    }

    private async Task<bool> SubmitOutboundAsync(
        DingTalkApprovalSyncRecord record,
        string accessToken,
        CancellationToken cancellationToken)
    {
        // 占用记录先独立提交。进程退出或回执丢失时保留原标记，后续轮询与人工重试都不能再次创建。
        var correlationField = _options.ReconciliationFieldName;
        var hasCorrelation = !string.IsNullOrEmpty(correlationField);
        var claimedCode = hasCorrelation ? ReconciliationPending : CreationUnconfirmed;
        if (!await UpdateOutboundAsync(record, null, claimedCode, cancellationToken).ConfigureAwait(false))
            return false;

        try
        {
            var processInstanceId = await transport.CreateProcessInstanceAsync(
                    accessToken,
                    new DingTalkCreateProcessInstanceCommand(record.OriginatorUserId, record.ProcessCode,
                        record.DeptId, _options.AgentId, record.Title, record.Summary, record.IdempotencyKey,
                        hasCorrelation ? correlationField : null, hasCorrelation ? record.Id.ToString("N") : null),
                    cancellationToken)
                .ConfigureAwait(false);
            var snapshot = new DingTalkProcessInstanceSnapshot(processInstanceId, "RUNNING", null, null);
            return await UpdateOutboundAsync(record, snapshot, null, CancellationToken.None, claimedCode).ConfigureAwait(false);
        }
        catch (DingTalkTransportException)
        {
            return false;
        }
    }

    private async Task<bool> UpdateOutboundAsync(
        DingTalkApprovalSyncRecord record, DingTalkProcessInstanceSnapshot? snapshot, string? error,
        CancellationToken cancellationToken, string? claimCode = null)
    {
        var created = snapshot is not null;
        var now = clock.UtcNow;
        return await commandExecutor.ExecuteAsync(
            DingTalkApprovalSyncSql.UpdateOutboundState,
            NotificationPlatformSqlParameters.Create(
                ("Id", record.Id),
                ("TenantScopeKey", record.TenantScopeKey),
                ("ExpectedStatusKey", created ? DingTalkApprovalSyncStatusKeys.OutboundFailed : record.StatusKey),
                ("ExpectedErrorCode", created ? claimCode : record.LastErrorCode),
                ("DingTalkProcessInstanceId", snapshot?.ProcessInstanceId),
                ("StatusKey", snapshot is null ? DingTalkApprovalSyncStatusKeys.OutboundFailed : MapExternalStatus(snapshot.Status)),
                ("ExternalStatusKey", snapshot?.Status),
                ("ExternalResultKey", snapshot?.Result),
                ("LastErrorCode", error),
                ("LastSyncedAtUtc", created ? now : null),
                ("UpdatedAtUtc", now)),
            cancellationToken).ConfigureAwait(false) == 1;
    }

    private static bool CanSubmitOutbound(DingTalkApprovalSyncRecord record) =>
        record.DingTalkProcessInstanceId is null && (record.StatusKey switch
        {
            DingTalkApprovalSyncStatusKeys.PendingOutbound => record.LastErrorCode is null,
            DingTalkApprovalSyncStatusKeys.OutboundFailed => record.LastErrorCode is SecretMissing or TokenUnavailable,
            _ => false,
        });

    private async Task MarkFailedAsync(
        DingTalkApprovalSyncRecord record,
        string errorCode,
        DateTimeOffset now,
        CancellationToken cancellationToken)
    {
        if (CanSubmitOutbound(record))
        {
            await UpdateOutboundAsync(record, null, errorCode, cancellationToken).ConfigureAwait(false);
            return;
        }

        await commandExecutor.ExecuteAsync(
                DingTalkApprovalSyncSql.RecordMirrorPollFailure,
                NotificationPlatformSqlParameters.Create(
                    ("Id", record.Id),
                    ("TenantScopeKey", record.TenantScopeKey),
                    ("DingTalkProcessInstanceId", record.DingTalkProcessInstanceId),
                    ("Running", DingTalkApprovalSyncStatusKeys.Running),
                    ("LastErrorCode", errorCode),
                    ("Now", now)),
                cancellationToken)
            .ConfigureAwait(false);
    }

    private async Task<bool> TryApplyMirrorTerminalAsync(
        DingTalkApprovalSyncRecord record, string status, string externalStatus, string? externalResult,
        CancellationToken cancellationToken)
    {
        return await commandExecutor.ExecuteAsync(
            DingTalkApprovalSyncSql.UpdateMirrorState,
            NotificationPlatformSqlParameters.Create(
                ("Id", record.Id),
                ("TenantScopeKey", record.TenantScopeKey),
                ("DingTalkProcessInstanceId", record.DingTalkProcessInstanceId),
                ("Running", DingTalkApprovalSyncStatusKeys.Running),
                ("StatusKey", status),
                ("ExternalStatusKey", externalStatus),
                ("ExternalResultKey", externalResult),
                ("Now", clock.UtcNow)),
            cancellationToken).ConfigureAwait(false) == 1;
    }

    private static bool IsValidMirrorResult(string? result) =>
        result is null || (result.Length <= 32 && result.All(value => value is >= ' ' and <= '~'));

    private async Task<DingTalkApprovalSyncRecord?> FindScopedAsync(
        Guid syncId,
        CancellationToken cancellationToken)
    {
        var scope = NotificationInboxScope.Resolve(currentTenant);
        return await queryExecutor.QuerySingleOrDefaultAsync<DingTalkApprovalSyncRecord>(
                DingTalkApprovalSyncSql.FindById,
                NotificationPlatformSqlParameters.Create(
                    ("Id", syncId),
                    ("TenantScopeKey", scope.TenantScopeKey)),
                cancellationToken)
            .ConfigureAwait(false);
    }

    internal static string? MapExternalStatus(string externalStatus) =>
        externalStatus switch
        {
            "RUNNING" => DingTalkApprovalSyncStatusKeys.Running,
            "COMPLETED" => DingTalkApprovalSyncStatusKeys.Completed,
            "TERMINATED" => DingTalkApprovalSyncStatusKeys.Terminated,
            _ => null,
        };

    private DingTalkApprovalSyncResponse Map(DingTalkApprovalSyncRecord record) =>
        new(
            record.Id,
            record.WorkflowInstanceId,
            record.IdempotencyKey,
            record.DingTalkProcessInstanceId,
            record.ProcessCode,
            record.OriginatorUserId,
            record.DeptId,
            record.Title,
            record.Summary,
            record.StatusKey == DingTalkApprovalSyncStatusKeys.OutboundFailed && !CanSubmitOutbound(record)
                ? DingTalkApprovalSyncStatusKeys.OutboundUnknown : record.StatusKey,
            record.ExternalStatusKey,
            record.ExternalResultKey,
            record.LastErrorCode,
            record.LastSyncedAtUtc,
            record.CreatedAtUtc,
            record.UpdatedAtUtc,
            CanReconcile(record));

    private static Result<DingTalkApprovalSyncResponse> NotFound() =>
        Result<DingTalkApprovalSyncResponse>.Failure(new Error(
            NotificationsErrorCodes.DeliveryNotFound,
            "The approval sync record was not found in the current scope.",
            ErrorType.NotFound));

    private static Error ValidationFailed() => new(
        NotificationsErrorCodes.RecipientEndpointValidationFailed,
        "The approval sync request is invalid.",
        ErrorType.Validation);

    private static Error Disabled() => new(
        NotificationsErrorCodes.ReceiptNotSupported,
        "DingTalk approval sync is not enabled.",
        ErrorType.Validation);
}
