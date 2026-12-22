namespace Full.NET.Modules.Identity.Contracts;

/// <summary>
/// 为 Identity 用例提供活动租户存在性校验与种子枚举，避免 Identity 实现反向依赖 Tenancy 契约或直读租户表。
/// </summary>
public interface IIdentityActiveTenantDirectory
{
    /// <summary>
    /// 判断指定租户是否存在且处于活动状态。
    /// </summary>
    /// <param name="tenantId">目标租户标识。</param>
    /// <param name="cancellationToken">请求取消令牌。</param>
    /// <returns>租户存在且活动时返回 <see langword="true"/>；否则返回 <see langword="false"/>。</returns>
    Task<bool> IsActiveTenantAsync(
        Guid tenantId,
        CancellationToken cancellationToken = default);

    /// <summary>
    /// 枚举当前活动租户，供 Migrator Baseline 种子在可信 Host 上下文写入成员关系。
    /// </summary>
    /// <param name="cancellationToken">请求取消令牌。</param>
    /// <returns>按 Identifier、Id 排序的活动租户最小投影。</returns>
    Task<IReadOnlyList<IdentityActiveTenantDirectoryEntry>> ListActiveTenantsAsync(
        CancellationToken cancellationToken = default);
}

/// <summary>活动租户目录的最小种子投影。</summary>
/// <param name="Id">稳定租户标识。</param>
/// <param name="Identifier">稳定租户编码。</param>
/// <param name="Name">租户显示名称。</param>
public sealed record IdentityActiveTenantDirectoryEntry(Guid Id, string Identifier, string Name);
