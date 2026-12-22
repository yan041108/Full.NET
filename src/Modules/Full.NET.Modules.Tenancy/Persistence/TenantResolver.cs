using Full.NET.Data.Abstractions;
using Full.NET.Abstractions.Tenancy;
using Full.NET.Hosting.Security;
using Full.NET.Modules.Tenancy.Contracts;

namespace Full.NET.Modules.Tenancy.Persistence;

/// <summary>
/// 从权威数据库解析租户准入状态和域名绑定。请求、上下文切换与工具授权共用此边界，
/// 不读取或回填 L1/L2，避免通知丢失、负缓存和迟到回填延长撤销窗口。
/// 同一 HTTP 请求内允许复用已完成的权威结果；跨请求与无 HttpContext 的后台作用域仍每次回源。
/// 查询失败及取消直接传播；已经通过检查的在途操作不在此处主动中止。
/// </summary>
internal sealed class TenantResolver(IQueryExecutor queryExecutor, HttpRequestAuthorityMemo? requestMemo = null) : ITenantResolver, IActiveTenantContextResolver
{
    private static readonly object TenantByIdMemoKeyPrefix = new();
    private static readonly object TenantByDomainMemoKeyPrefix = new();

    public async Task<IReadOnlyDictionary<Guid, TenantContext>> ResolveActiveByIdsAsync(
        IReadOnlyCollection<Guid> tenantIds, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(tenantIds); cancellationToken.ThrowIfCancellationRequested();
        if (tenantIds.Count > 256 || tenantIds.Any(id => id == Guid.Empty)) throw new ArgumentOutOfRangeException(nameof(tenantIds));
        var selected = tenantIds.Distinct().ToHashSet(); if (selected.Count == 0) return new Dictionary<Guid, TenantContext>();
        var rows = await queryExecutor.QueryAsync<TenantResolutionRecord>(TenantSql.FindActiveByIds,
            TenancySqlParameters.Create(("TenantIds", selected.ToArray())), cancellationToken).ConfigureAwait(false);
        return rows.Where(row => row.IsActive && selected.Contains(row.Id)).ToDictionary(row => row.Id,
            row => new TenantContext(row.Id, row.Identifier, row.Name));
    }

    public async Task<TenantSummary?> ResolveByDomainAsync(
        string domain,
        CancellationToken cancellationToken = default)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(domain);
        cancellationToken.ThrowIfCancellationRequested();
        var normalizedDomain = domain.Trim().TrimEnd('.').ToLowerInvariant();
        ArgumentException.ThrowIfNullOrWhiteSpace(normalizedDomain);
        var domainKey = (TenantByDomainMemoKeyPrefix, normalizedDomain);
        if (requestMemo?.TryGetValue(domainKey, out TenantSummary? cachedDomain) == true)
        {
            return ReferenceEquals(cachedDomain, TenantResolutionMemo.Missing) ? null : cachedDomain;
        }

        var row = await queryExecutor.QuerySingleOrDefaultAsync<TenantResolutionRecord>(
            TenantSql.FindByDomain,
            TenancySqlParameters.Create(("Domain", normalizedDomain)),
            cancellationToken).ConfigureAwait(false);
        var summary = row?.ToSummary();
        // 空结果也写入本请求，避免同一请求重复打到权威库；跨请求仍每次回源。
        requestMemo?.SetValue(domainKey, summary ?? TenantResolutionMemo.Missing);
        return summary;
    }

    public async Task<TenantSummary?> ResolveByIdAsync(
        Guid tenantId,
        CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();
        if (tenantId == Guid.Empty) return null;
        var idKey = (TenantByIdMemoKeyPrefix, tenantId);
        if (requestMemo?.TryGetValue(idKey, out TenantSummary? cached) == true)
        {
            return ReferenceEquals(cached, TenantResolutionMemo.Missing) ? null : cached;
        }

        var row = await queryExecutor.QuerySingleOrDefaultAsync<TenantResolutionRecord>(
            TenantSql.FindById,
            TenancySqlParameters.Create(("TenantId", tenantId)),
            cancellationToken).ConfigureAwait(false);
        var summary = row?.ToSummary();
        requestMemo?.SetValue(idKey, summary ?? TenantResolutionMemo.Missing);
        return summary;
    }

    public async Task<TenantContext?> ResolveActiveByIdAsync(
        Guid tenantId,
        CancellationToken cancellationToken = default)
    {
        var tenant = await ResolveByIdAsync(tenantId, cancellationToken).ConfigureAwait(false);
        return tenant is { IsActive: true }
            ? new TenantContext(tenant.Id, tenant.Identifier, tenant.Name)
            : null;
    }

    public async Task<IReadOnlyList<TenantSummary>> GetAvailableAsync(
        CancellationToken cancellationToken = default)
    {
        var rows = await queryExecutor.QueryAsync<TenantResolutionRecord>(
            TenantSql.GetAvailable,
            cancellationToken: cancellationToken).ConfigureAwait(false);
        return rows.Select(row => row.ToSummary()).ToArray();
    }
}
