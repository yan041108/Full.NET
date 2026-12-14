using Full.NET.Abstractions.Messaging;
using Full.NET.Abstractions.Results;
using Full.NET.Abstractions.Time;
using Full.NET.Data.Abstractions;
using Full.NET.Modules.Tenancy.Contracts;
using Full.NET.Modules.Tenancy.Features.ManageHostTenants;
using Full.NET.Modules.Tenancy.Persistence;

namespace Full.NET.Modules.Tenancy.Features.ManageTenantLifecycle;

/// <summary>在共享生命周期写入门闩内暂停、恢复或关闭租户。</summary>
/// <remarks>先核对版本和开通状态，再判断是否已达目标状态；停用路径不得停止最后一个活动租户。</remarks>
internal sealed class TenantLifecycleManagementService(
    IQueryExecutor queryExecutor,
    ICommandExecutor commandExecutor,
    ICommandTransaction transaction,
    HostTenantQueryService tenantQueries,
    TenantCommercialReactivateGate commercialReactivateGate,
    IClock clock,
    TenantLifecycleWriteGuard guard)
{
    /// <summary>暂停已开通的活动租户。</summary>
    /// <param name="tenantId">Host 管理操作选定的目标租户。</param>
    /// <param name="request">包含最后读取版本的暂停请求。</param>
    /// <param name="cancellationToken">操作取消令牌。</param>
    /// <returns>暂停后的租户摘要；版本过期、状态不允许或将停止最后一个活动租户时返回失败。</returns>
    public Task<Result<TenantSummary>> SuspendAsync(Guid tenantId, SuspendTenantRequest request, CancellationToken cancellationToken = default) =>
        transaction.ExecuteResultAsync(token => TransitionAsync(tenantId, request.Version, TenantLifecycleStatuses.Suspended, token), cancellationToken);

    /// <summary>恢复已暂停的租户；实际恢复前重新验证商业条件。</summary>
    /// <param name="tenantId">Host 管理操作选定的目标租户。</param>
    /// <param name="request">包含最后读取版本的恢复请求。</param>
    /// <param name="cancellationToken">操作取消令牌。</param>
    /// <returns>恢复后的租户摘要；版本过期、状态不允许或商业条件未满足时返回失败。</returns>
    public Task<Result<TenantSummary>> ReactivateAsync(Guid tenantId, ReactivateTenantRequest request, CancellationToken cancellationToken = default) =>
        transaction.ExecuteResultAsync(token => TransitionAsync(tenantId, request.Version, TenantLifecycleStatuses.Active, token), cancellationToken);

    /// <summary>关闭活动或暂停的租户；关闭后不能通过恢复操作重新启用。</summary>
    /// <param name="tenantId">Host 管理操作选定的目标租户。</param>
    /// <param name="request">包含最后读取版本的关闭请求。</param>
    /// <param name="cancellationToken">操作取消令牌。</param>
    /// <returns>关闭后的租户摘要；版本过期、状态不允许或将停止最后一个活动租户时返回失败。</returns>
    public Task<Result<TenantSummary>> CloseAsync(Guid tenantId, CloseTenantRequest request, CancellationToken cancellationToken = default) =>
        transaction.ExecuteResultAsync(token => TransitionAsync(tenantId, request.Version, TenantLifecycleStatuses.Closed, token), cancellationToken);

    // 先取得跨入口门闩，再读权威状态及数量，直到状态写入与结果读取完成才提交。
    private async Task<Result<TenantSummary>> TransitionAsync(Guid tenantId, int version, string target, CancellationToken token)
    {
        if (version <= 0) return Result<TenantSummary>.Failure(new Error(ValidationErrorCodes.Failed, "A positive version is required.", ErrorType.Validation));
        await guard.EnterAsync(token).ConfigureAwait(false);
        var result = await tenantQueries.GetByIdAsync(tenantId, token).ConfigureAwait(false);
        if (!result.IsSuccess) return result;
        var tenant = result.Value!;
        if (tenant.Version != version) return VersionConflict();
        if (tenant.ProvisioningStatus != TenantProvisioningStatuses.Completed) return LifecycleStatusInvalid();
        if (tenant.LifecycleStatus == target && tenant.IsActive == (target == TenantLifecycleStatuses.Active)) return result;
        if (tenant.LifecycleStatus is not (TenantLifecycleStatuses.Active or TenantLifecycleStatuses.Suspended)) return LifecycleStatusInvalid();
        if (target == TenantLifecycleStatuses.Active)
        {
            if (tenant.LifecycleStatus != TenantLifecycleStatuses.Suspended || tenant.ProvisioningStatus != TenantProvisioningStatuses.Completed)
                return LifecycleStatusInvalid();
            var commercial = await commercialReactivateGate.ValidateAsync(tenant, token).ConfigureAwait(false);
            if (!commercial.IsSuccess) return Result<TenantSummary>.Failure(commercial.Error!);
        }
        else
        {
            if (target == TenantLifecycleStatuses.Suspended && tenant.LifecycleStatus != TenantLifecycleStatuses.Active)
                return LifecycleStatusInvalid();
            if (tenant.IsActive && await queryExecutor.QuerySingleOrDefaultAsync<long>(TenantSql.CountActiveTenants,
                cancellationToken: token).ConfigureAwait(false) <= 1)
                return Result<TenantSummary>.Failure(new Error(TenancyErrorCodes.LastActiveTenant,
                    "The last active tenant cannot be stopped.", ErrorType.BusinessRule));
        }
        var affected = await commandExecutor.ExecuteAsync(TenantSql.UpdateLifecycleStatus, TenancySqlParameters.Create(
            ("TenantId", tenantId), ("LifecycleStatus", target), ("IsActive", target == TenantLifecycleStatuses.Active),
            ("UpdatedAtUtc", clock.UtcNow), ("Version", version)), token).ConfigureAwait(false);
        return await CompleteWriteAsync(tenantId, affected, token).ConfigureAwait(false);
    }

    private async Task<Result<TenantSummary>> CompleteWriteAsync(
        Guid tenantId,
        int affected,
        CancellationToken cancellationToken)
    {
        if (affected != 1)
        {
            var exists = await queryExecutor.QuerySingleOrDefaultAsync<TenantResolutionRecord>(
                    TenantSql.FindById,
                    TenancySqlParameters.Create(("TenantId", tenantId)),
                    cancellationToken)
                .ConfigureAwait(false);
            if (exists is null)
            {
                return NotFound();
            }

            return VersionConflict();
        }

        return await tenantQueries.GetByIdAsync(tenantId, cancellationToken)
            .ConfigureAwait(false);
    }

    private static Result<TenantSummary> NotFound() =>
        Result<TenantSummary>.Failure(new Error(
            TenancyErrorCodes.NotFound,
            "The tenant was not found.",
            ErrorType.NotFound));

    private static Result<TenantSummary> VersionConflict() =>
        Result<TenantSummary>.Failure(new Error(
            TenancyErrorCodes.VersionConflict,
            "The tenant record was updated concurrently.",
            ErrorType.Conflict));

    private static Result<TenantSummary> LifecycleStatusInvalid() =>
        Result<TenantSummary>.Failure(new Error(
            TenancyErrorCodes.LifecycleStatusInvalid,
            "The tenant lifecycle status does not allow this operation.",
            ErrorType.BusinessRule));
}
