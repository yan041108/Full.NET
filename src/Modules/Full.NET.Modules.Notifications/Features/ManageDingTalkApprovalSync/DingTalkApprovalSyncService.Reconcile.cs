using System.Text.Json.Nodes;
using Full.NET.Abstractions.Observability;
using Full.NET.Abstractions.Results;
using Full.NET.Modules.Notifications.Contracts;
using Full.NET.Modules.Notifications.Persistence;
using Full.NET.Modules.Notifications.Providers.DingTalk;

namespace Full.NET.Modules.Notifications.Features.ManageDingTalkApprovalSync;

internal sealed partial class DingTalkApprovalSyncService
{
    private bool CanReconcile(DingTalkApprovalSyncRecord record) =>
        _options.Enabled && !string.IsNullOrEmpty(_options.ReconciliationFieldName)
        && record.StatusKey == DingTalkApprovalSyncStatusKeys.OutboundFailed
        && record.LastErrorCode == ReconciliationPending
        && record.DingTalkProcessInstanceId is null;

    /// <summary>核对远端记录后回填已有的实例。远端查询在事务外执行，绑定及审计在同一事务提交。</summary>
    public async Task<Result<DingTalkApprovalSyncResponse>> ReconcileAsync(
        Guid actor, Guid syncId, ReconcileDingTalkApprovalSyncRequest request, CancellationToken cancellationToken)
    {
        var remoteId = request.ProcessInstanceId?.Trim();
        var evidence = request.EvidenceReference?.Trim();
        if (actor == Guid.Empty || remoteId is not { Length: >= 1 and <= 128 }
            || !remoteId.All(character => character is >= '!' and <= '~')
            || evidence is not { Length: >= 1 and <= 160 }
            || !evidence.All(character => char.IsAsciiLetterOrDigit(character) || character is '-' or '_' or ':' or '/' or '.' or '#'))
        {
            return Result<DingTalkApprovalSyncResponse>.Failure(new Error(
                NotificationsErrorCodes.ApprovalReconciliationInvalid,
                "The approval instance identifier or evidence reference is invalid.", ErrorType.Validation));
        }

        var record = await FindScopedAsync(syncId, cancellationToken).ConfigureAwait(false);
        if (record is null)
            return NotFound();

        if (record.DingTalkProcessInstanceId == remoteId)
            return Result<DingTalkApprovalSyncResponse>.Success(Map(record));

        if (!CanReconcile(record))
            return ReconciliationConflict();

        DingTalkProcessInstanceSnapshot snapshot;
        try
        {
            var secret = await secretResolver.ResolveAsync(DingTalkNotificationProviderAdapter.ProviderTypeKeyValue,
                _options.AppSecretReference, cancellationToken).ConfigureAwait(false);
            if (string.IsNullOrEmpty(secret))
                return LookupUnavailable();

            var accessToken = await tokenCache.GetOrRefreshAsync(_options.AppKey, secret, cancellationToken).ConfigureAwait(false);
            snapshot = await transport.GetProcessInstanceAsync(accessToken, remoteId, cancellationToken,
                _options.ReconciliationFieldName).ConfigureAwait(false);
        }
        catch (DingTalkTransportException exception)
        {
            return exception.FailureKind == DingTalkTransportFailureKind.Permanent
                ? ReconciliationConflict() : LookupUnavailable();
        }

        // 实例号和人工证据不能替代关联凭据。发起人和唯一镜像标识均以钉钉详情为准。
        if (snapshot.ProcessInstanceId != remoteId || snapshot.OriginatorUserId != record.OriginatorUserId
            || snapshot.CorrelationValue != record.Id.ToString("N")
            || MapExternalStatus(snapshot.Status) is null
            || !IsValidMirrorResult(snapshot.Result))
        {
            return ReconciliationConflict();
        }

        return await transaction.ExecuteResultAsync(token => BindReconciledAsync(actor, syncId, snapshot, evidence, token),
            cancellationToken).ConfigureAwait(false);
    }

    private async Task<Result<DingTalkApprovalSyncResponse>> BindReconciledAsync(
        Guid actor, Guid syncId, DingTalkProcessInstanceSnapshot snapshot, string evidence, CancellationToken cancellationToken)
    {
        var current = await FindScopedAsync(syncId, cancellationToken).ConfigureAwait(false);
        if (current is null)
            return NotFound();

        if (current.DingTalkProcessInstanceId == snapshot.ProcessInstanceId)
            return Result<DingTalkApprovalSyncResponse>.Success(Map(current));

        if (!CanReconcile(current) || current.OriginatorUserId != snapshot.OriginatorUserId)
            return ReconciliationConflict();

        var alreadyBound = await queryExecutor.QuerySingleOrDefaultAsync<DingTalkApprovalSyncRecord>(
            DingTalkApprovalSyncSql.FindByProcessInstanceId,
            NotificationPlatformSqlParameters.Create(("DingTalkProcessInstanceId", snapshot.ProcessInstanceId)),
            cancellationToken).ConfigureAwait(false);
        if (alreadyBound is not null)
            return ReconciliationConflict();

        if (!await UpdateOutboundAsync(current, snapshot, null, cancellationToken, ReconciliationPending).ConfigureAwait(false))
        {
            var replay = await FindScopedAsync(syncId, cancellationToken).ConfigureAwait(false);
            return replay is not null && replay.DingTalkProcessInstanceId == snapshot.ProcessInstanceId
                ? Result<DingTalkApprovalSyncResponse>.Success(Map(replay))
                : ReconciliationConflict();
        }

        var scope = NotificationInboxScope.Resolve(currentTenant);
        await commandExecutor.ExecuteAsync(
            scope.IsHost ? NotificationPlatformSql.InsertDomainAuditHost : NotificationPlatformSql.InsertDomainAuditTenant,
            NotificationPlatformSqlParameters.Create(
                ("CorrelationJson", LogCorrelationContext.Capture().ToJson()),
                ("Id", idGenerator.NewId()),
                ("OperationKey", "dingtalk_approval_sync.reconcile"),
                ("ActorUserId", actor),
                ("ResourceTypeKey", "dingtalk_approval_sync"),
                ("ResourceId", syncId),
                ("OutcomeKey", "succeeded"),
                ("DetailJson", new JsonObject
                {
                    ["processInstanceId"] = snapshot.ProcessInstanceId,
                    ["evidenceReference"] = evidence,
                }.ToJsonString()),
                ("CreatedAtUtc", clock.UtcNow)),
            cancellationToken).ConfigureAwait(false);

        var updated = await FindScopedAsync(syncId, cancellationToken).ConfigureAwait(false);
        return updated is null ? NotFound() : Result<DingTalkApprovalSyncResponse>.Success(Map(updated));
    }

    private static Result<DingTalkApprovalSyncResponse> ReconciliationConflict() =>
        Result<DingTalkApprovalSyncResponse>.Failure(new Error(NotificationsErrorCodes.ApprovalReconciliationConflict,
            "The approval sync state or provider evidence does not allow reconciliation.", ErrorType.Conflict));

    private static Result<DingTalkApprovalSyncResponse> LookupUnavailable() =>
        Result<DingTalkApprovalSyncResponse>.Failure(new Error(NotificationsErrorCodes.ApprovalLookupUnavailable,
            "The approval instance could not be verified with DingTalk.", ErrorType.ServiceUnavailable));
}
