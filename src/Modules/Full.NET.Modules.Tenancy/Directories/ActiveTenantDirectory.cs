using Full.NET.Data.Abstractions;
using Full.NET.Abstractions.Tenancy;
using Full.NET.Modules.Identity.Contracts;
using Full.NET.Modules.Tenancy.Persistence;

namespace Full.NET.Modules.Tenancy.Directories;

/// <summary>
/// 为其他模块提供活动租户存在性只读校验。
/// </summary>
internal sealed class ActiveTenantDirectory(IQueryExecutor queryExecutor)
    : IIdentityActiveTenantDirectory, ITenantActivityReadPort
{
    /// <inheritdoc />
    public async Task<bool> IsActiveTenantAsync(
        Guid tenantId,
        CancellationToken cancellationToken = default)
    {
        var tenant = await queryExecutor.QuerySingleOrDefaultAsync<TenantResolutionRecord>(
                TenantSql.FindById,
                TenancySqlParameters.Create(("TenantId", tenantId)),
                cancellationToken)
            .ConfigureAwait(false);
        return tenant is not null && tenant.IsActive;
    }

    /// <inheritdoc />
    public async Task<TenantActivityState> ReadActivityAsync(Guid tenantId, CancellationToken cancellationToken = default)
    {
        var state = await queryExecutor.QuerySingleOrDefaultAsync<int>(
            TenantSql.FindActivityById, TenancySqlParameters.Create(("TenantId", tenantId)),
            cancellationToken).ConfigureAwait(false);
        return (TenantActivityState)state;
    }

    /// <inheritdoc />
    public async Task<IReadOnlyList<IdentityActiveTenantDirectoryEntry>> ListActiveTenantsAsync(
        CancellationToken cancellationToken = default)
    {
        var rows = await queryExecutor.QueryAsync<IdentityActiveTenantDirectoryEntry>(
                TenantSql.ListActiveForIdentitySeed,
                cancellationToken: cancellationToken)
            .ConfigureAwait(false);
        return rows as IReadOnlyList<IdentityActiveTenantDirectoryEntry> ?? rows.ToArray();
    }
}
