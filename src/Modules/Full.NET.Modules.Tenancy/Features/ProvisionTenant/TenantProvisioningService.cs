using Full.NET.Abstractions.Messaging;
using Full.NET.Abstractions.Results;
using Full.NET.Abstractions.Time;
using Full.NET.Data.Abstractions;
using Full.NET.Modules.Identity.Contracts;
using Full.NET.Modules.Tenancy.Contracts;
using Full.NET.Modules.Tenancy.Features.ManageHostTenants;
using Full.NET.Modules.Tenancy.Persistence;

namespace Full.NET.Modules.Tenancy.Features.ProvisionTenant;

/// <summary>
/// 在 Tenancy 本地事务登记租户及配额，收到 Identity 初始化确认后开放租户准入。
/// </summary>
internal sealed class TenantProvisioningService(
    ICommandDispatcher dispatcher,
    ITenantDefaultRoleInitializer identity,
    HostTenantQueryService queries,
    ICommandExecutor commands,
    IClock clock)
    : ITenantProvisioningService
{
    /// <summary>
    /// 执行租户开通编排；返回开通后的 TenantSummary（包含新生成 ID）。
    /// </summary>
    /// <param name="request">开通请求，包含标识、名称、域名与套餐 ID。</param>
    /// <param name="cancellationToken">业务取消令牌；未完成的默认角色步骤保留供重试。</param>
    public async Task<Result<TenantSummary>> ProvisionAsync(
        ProvisionTenantRequest request,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(request);

        var result = await dispatcher.SendAsync<ProvisionTenantCommand, TenantSummary>(
                new ProvisionTenantCommand(
                    request.Identifier,
                    request.Name,
                    request.Domain,
                    request.TenantPackageId),
                cancellationToken)
            .ConfigureAwait(false);


        return result.IsSuccess
            ? await CompleteIdentityAsync(result.Value!, cancellationToken).ConfigureAwait(false)
            : result;
    }

    public async Task<Result<TenantSummary>> ResumeIdentityAsync(Guid tenantId, CancellationToken cancellationToken = default)
    {
        var existing = await queries.GetByIdAsync(tenantId, cancellationToken).ConfigureAwait(false);
        if (!existing.IsSuccess || existing.Value!.ProvisioningStatus == TenantProvisioningStatuses.Completed)
            return existing;
        return await CompleteIdentityAsync(existing.Value, cancellationToken).ConfigureAwait(false);
    }

    private async Task<Result<TenantSummary>> CompleteIdentityAsync(TenantSummary tenant, CancellationToken cancellationToken)
    {
        if (tenant.ProvisioningStatus != TenantProvisioningStatuses.InProgress
            || tenant.ProvisioningStep != TenantProvisioningSteps.InitializingIdentity)
            return LifecycleConflict();
        // 两个模块分别提交。失败时租户保留在未开放状态，平台可按实际进度重试。
        var roles = await identity.EnsureRolesAsync(tenant.Id, cancellationToken).ConfigureAwait(false);
        if (!roles.IsSuccess) return Result<TenantSummary>.Failure(roles.Error!);
        await commands.ExecuteAsync(TenantSql.CompleteIdentityProvisioning,
            TenancySqlParameters.Create(("TenantId", tenant.Id), ("UpdatedAtUtc", clock.UtcNow)), cancellationToken).ConfigureAwait(false);
        var resumed = await queries.GetByIdAsync(tenant.Id, cancellationToken).ConfigureAwait(false);
        return !resumed.IsSuccess || resumed.Value!.ProvisioningStatus == TenantProvisioningStatuses.Completed
            ? resumed : LifecycleConflict();
    }

    private static Result<TenantSummary> LifecycleConflict() =>
        Result<TenantSummary>.Failure(new Error(TenancyErrorCodes.LifecycleStatusInvalid,
            "The tenant is not waiting for identity initialization.", ErrorType.Conflict));
}
