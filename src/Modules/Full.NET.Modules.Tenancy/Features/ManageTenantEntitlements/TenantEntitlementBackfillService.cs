using Full.NET.Abstractions.Results;
using Full.NET.Abstractions.Time;
using Full.NET.Data.Abstractions;
using Full.NET.Modules.Tenancy.Contracts;
using Full.NET.Modules.Tenancy.Features.ManageTenantEntitlements.Persistence;
using Microsoft.Extensions.Options;

namespace Full.NET.Modules.Tenancy.Features.ManageTenantEntitlements;

/// <summary>为扫描时无生效权益绑定的活跃租户，按租户独立回填兼容权益。</summary>
internal sealed class TenantEntitlementBackfillService(
    IQueryExecutor queryExecutor,
    IClock clock,
    TenantEntitlementManagementService management,
    IOptions<TenancyCommercialOptions> commercialOptions)
{
    /// <summary>扫描候选租户；写入模式下使用配置的兼容权益逐租户创建绑定。</summary>
    /// <param name="dryRun">为 true 时仅扫描候选，不解析兼容权益目录，也不写入。</param>
    /// <param name="cancellationToken">请求取消令牌。</param>
    /// <returns>成功时返回候选集合和成功写入数；有候选但找不到兼容权益目录时返回失败。</returns>
    /// <remarks>没有覆盖整个回填批次的事务；取消或后续失败不会撤销已成功的绑定。</remarks>
    public async Task<Result<TenantEntitlementBackfillResponse>> ReconcileAsync(
        bool dryRun,
        CancellationToken cancellationToken = default)
    {
        var tenants = await queryExecutor.QueryAsync<TenantEntitlementBackfillCandidate>(
                TenantEntitlementSql.ListTenantsWithoutActiveBinding,
                Tenancy.Persistence.TenancySqlParameters.Create(
                    ("LifecycleStatus", TenantLifecycleStatuses.Active),
                    ("NowUtc", clock.UtcNow)),
                cancellationToken)
            .ConfigureAwait(false);
        var candidates = tenants.ToList();
        if (dryRun || candidates.Count == 0)
        {
            return Result<TenantEntitlementBackfillResponse>.Success(
                new TenantEntitlementBackfillResponse(
                    candidates.Count,
                    0,
                    dryRun,
                    candidates.Select(row => row.TenantId).ToList()));
        }

        var catalog = await ResolveCompatibilityCatalogAsync(cancellationToken).ConfigureAwait(false);
        if (catalog is null)
        {
            return Result<TenantEntitlementBackfillResponse>.Failure(new Error(
                TenancyErrorCodes.EntitlementBindingNotFound,
                "No compatibility entitlement catalog entry is configured for backfill.",
                ErrorType.NotFound));
        }

        var applied = 0;
        var now = clock.UtcNow;
        foreach (var candidate in candidates)
        {
            var binding = await management.CreateBindingAsync(
                    candidate.TenantId,
                    new CreateTenantEntitlementBindingRequest(
                        catalog.Id,
                        now,
                        null,
                        null),
                    cancellationToken)
                .ConfigureAwait(false);
            if (binding.IsSuccess)
            {
                applied += 1;
            }
        }

        return Result<TenantEntitlementBackfillResponse>.Success(
            new TenantEntitlementBackfillResponse(
                candidates.Count,
                applied,
                false,
                candidates.Select(row => row.TenantId).ToList()));
    }

    private async Task<TenantEntitlementCatalogRecord?> ResolveCompatibilityCatalogAsync(
        CancellationToken cancellationToken)
    {
        var configuredCode = commercialOptions.Value.CompatibilityBackfillEntitlementCode?.Trim();
        if (!string.IsNullOrEmpty(configuredCode))
        {
            return await queryExecutor.QuerySingleOrDefaultAsync<TenantEntitlementCatalogRecord>(
                    TenantEntitlementSql.FindCatalogByCode,
                    Tenancy.Persistence.TenancySqlParameters.Create(("Code", configuredCode)),
                    cancellationToken)
                .ConfigureAwait(false);
        }

        var catalog = await queryExecutor.QueryAsync<TenantEntitlementCatalogRecord>(
                TenantEntitlementSql.ListCatalog,
                Tenancy.Persistence.TenancySqlParameters.Create(),
                cancellationToken)
            .ConfigureAwait(false);
        return catalog.FirstOrDefault(entry =>
            entry.IsActive
            && string.Equals(
                entry.Code,
                TenantEntitlementCatalogCodes.CompatibilityBaseline,
                StringComparison.OrdinalIgnoreCase));
    }
}

internal sealed record TenantEntitlementBackfillCandidate(Guid TenantId);
