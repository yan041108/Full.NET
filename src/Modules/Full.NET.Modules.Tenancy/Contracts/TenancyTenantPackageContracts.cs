namespace Full.NET.Modules.Tenancy.Contracts;

/// <summary>Host 作用域租户套餐目录 API 的权限与契约。</summary>
/// <remarks>权限码字符串发布后不可改名或删除；新增权限只能追加到本类末尾，避免破坏既有角色分配与策略缓存。</remarks>
public static class TenancyTenantPackagePermissions
{
    /// <summary>分页查询套餐目录与详情。</summary>
    public const string Read = "tenancy.tenant_packages.read";

    /// <summary>创建 Host 租户套餐。</summary>
    public const string Create = "tenancy.tenant_packages.create";

    /// <summary>更新 Host 租户套餐显示信息。</summary>
    public const string Update = "tenancy.tenant_packages.update";

    /// <summary>禁用 Host 租户套餐。</summary>
    public const string Disable = "tenancy.tenant_packages.disable";

    /// <summary>迁移 061 前遗留的粗粒度写权限；不再进入可分配目录。</summary>
    public const string Write = "tenancy.tenant_packages.write";
}

/// <summary>租户套餐摘要；编码创建后不可变。</summary>
/// <remarks>
/// 字段顺序与命名为稳定机器码的一部分；发布后不可改名或删除，新增字段只能追加到末尾。
/// </remarks>
/// <param name="Id">套餐稳定标识。</param>
/// <param name="Code">稳定套餐编码；在 Host 作用域内唯一且创建后不可变。</param>
/// <param name="Name">套餐显示名称。</param>
/// <param name="Description">套餐说明文本；可省略。</param>
/// <param name="IsActive">是否处于活动状态；禁用套餐不可再分配。</param>
/// <param name="Version">乐观并发版本；写操作须回传以避免覆盖并发变更。</param>
/// <param name="AssignedTenantCount">当前绑定该套餐的租户数，包含已停用但仍保留绑定的租户。</param>
public sealed record TenantPackageSummary(
    Guid Id,
    string Code,
    string Name,
    string? Description,
    bool IsActive,
    int Version,
    int AssignedTenantCount = 0);

/// <summary>创建 Host 租户套餐请求。</summary>
/// <remarks>
/// 字段顺序与命名为稳定机器码的一部分；发布后不可改名或删除，新增字段只能追加到末尾。
/// </remarks>
/// <param name="Code">稳定套餐编码；须在 Host 作用域内保持唯一。</param>
/// <param name="Name">套餐显示名称。</param>
/// <param name="Description">套餐说明文本；可省略。</param>
/// <param name="RequestId">可选的非空请求标识。同一操作人重发同一次创建时须保持不变。</param>
public sealed record CreateHostTenantPackageRequest(
    string Code,
    string Name,
    string? Description,
    Guid? RequestId = null);

/// <summary>更新 Host 租户套餐显示信息请求。</summary>
/// <remarks>
/// 字段顺序与命名为稳定机器码的一部分；发布后不可改名或删除，新增字段只能追加到末尾。
/// </remarks>
/// <param name="Name">更新后的套餐显示名称。</param>
/// <param name="Description">更新后的套餐说明文本；可省略。</param>
/// <param name="Version">调用方看到的当前版本；服务端据此拒绝并发覆盖。</param>
/// <param name="RequestId">可选的非空请求标识。同一操作人重发同一次更新时须保持不变。</param>
public sealed record UpdateHostTenantPackageRequest(
    string Name,
    string? Description,
    int Version,
    Guid? RequestId = null);
