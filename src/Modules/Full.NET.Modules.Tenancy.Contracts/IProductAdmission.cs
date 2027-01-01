namespace Full.NET.Modules.Tenancy.Contracts;

/// <summary>按可信租户及产品入口限定业务范围，未登记或映射不唯一时拒绝准入。</summary>
public interface IProductAdmission
{
    /// <summary>解析已完成身份验证的实际请求。应用标识必须来自认证主体。</summary>
    /// <param name="host">由宿主完成代理规范化的访问站点。</param>
    /// <param name="clientId">认证主体绑定的应用标识。</param>
    /// <param name="userId">当前操作者标识。</param>
    /// <returns>当前有效授权，拒绝时为空。</returns>
    ProductAdmission? Resolve(string host, string? clientId, Guid userId);

    /// <summary>仅枚举允许执行本地维护的产品，不授予用户访问权限。</summary>
    IReadOnlyList<ProductAdmission> MaintenanceScopes();
}

/// <summary>部署方明确开通的租户产品范围和授权版本。</summary>
/// <param name="TenantId">运营租户。</param>
/// <param name="ProductCode">产品稳定编码。</param>
/// <param name="Version">开通记录版本，变更授权时递增。</param>
/// <param name="Users">获准使用产品的账号集合，仍须核验有效成员关系。</param>
public sealed record ProductAdmission(Guid TenantId, string ProductCode, int Version, IReadOnlySet<Guid> Users);
