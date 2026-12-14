using Full.NET.Abstractions.Results;
using Full.NET.Data.Abstractions;
using Full.NET.Modules.Tenancy.Contracts;
using Full.NET.Modules.Tenancy.Features.ManageTenantEntitlements.Persistence;

namespace Full.NET.Modules.Tenancy.Features.ManageTenantEntitlements;

/// <summary>读取 Host 管理端的权益目录、租户绑定与全局执行阶段，不作运行时权益判定。</summary>
internal sealed class TenantEntitlementQueryService(IQueryExecutor queryExecutor)
{
    /// <summary>按稳定编码读取全部目录条目，包括停用条目。</summary>
    /// <param name="cancellationToken">查询取消令牌。</param>
    /// <returns>目录条目列表；没有记录时返回空列表。</returns>
    public async Task<Result<IReadOnlyList<TenantEntitlementCatalogResponse>>> ListCatalogAsync(
        CancellationToken cancellationToken = default)
    {
        var rows = await queryExecutor.QueryAsync<TenantEntitlementCatalogRecord>(
                TenantEntitlementSql.ListCatalog,
                cancellationToken: cancellationToken)
            .ConfigureAwait(false);
        var items = rows.Select(MapCatalog).ToArray();
        return Result<IReadOnlyList<TenantEntitlementCatalogResponse>>.Success(items);
    }

    /// <summary>列出指定租户的绑定，不按当前时间过滤。</summary>
    /// <param name="tenantId">Host 管理操作指定的目标租户。</param>
    /// <param name="cancellationToken">查询取消令牌。</param>
    /// <returns>按生效起始时间倒序返回绑定；没有绑定时返回空列表，不据此判断租户是否存在。</returns>
    public async Task<Result<IReadOnlyList<TenantEntitlementBindingResponse>>> ListBindingsAsync(
        Guid tenantId,
        CancellationToken cancellationToken = default)
    {
        var rows = await queryExecutor.QueryAsync<TenantEntitlementBindingRecord>(
                TenantEntitlementSql.ListBindings,
                Tenancy.Persistence.TenancySqlParameters.Create(("TenantId", tenantId)),
                cancellationToken)
            .ConfigureAwait(false);
        var items = rows.Select(MapBinding).ToArray();
        return Result<IReadOnlyList<TenantEntitlementBindingResponse>>.Success(items);
    }

    /// <summary>读取全局权益执行阶段及其乐观并发版本。</summary>
    /// <param name="cancellationToken">查询取消令牌。</param>
    /// <returns>已保存的阶段与版本；设置不存在时返回失败，不推定默认阶段。</returns>
    public async Task<Result<TenantEntitlementEnforcementResponse>> GetEnforcementPhaseAsync(
        CancellationToken cancellationToken = default)
    {
        var row = await queryExecutor.QuerySingleOrDefaultAsync<TenantEntitlementEnforcementRecord>(
                TenantEntitlementSql.GetEnforcementPhase,
                Tenancy.Persistence.TenancySqlParameters.Create(
                    ("SettingsId", TenancySettingsConstants.SettingsId)),
                cancellationToken)
            .ConfigureAwait(false);
        if (row is null)
        {
            return Result<TenantEntitlementEnforcementResponse>.Failure(new Error(
                TenancyErrorCodes.SettingsNotFound,
                "Tenancy settings were not found.",
                ErrorType.NotFound));
        }

        return Result<TenantEntitlementEnforcementResponse>.Success(
            new TenantEntitlementEnforcementResponse(row.EntitlementEnforcementPhase, row.Version));
    }

    private static TenantEntitlementCatalogResponse MapCatalog(TenantEntitlementCatalogRecord row) =>
        new(row.Id, row.Code, row.Name, row.Description, row.EntitlementType, row.IsActive, row.Version);

    private static TenantEntitlementBindingResponse MapBinding(TenantEntitlementBindingRecord row) =>
        new(row.Id, row.TenantId, row.EntitlementId, row.EntitlementCode, row.EntitlementName,
            row.EffectiveFromUtc, row.EffectiveToUtc, row.SourcePackageId, row.Version);
}
