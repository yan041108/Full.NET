using Full.NET.Abstractions.Results;
using global::MemoryPack;

namespace Full.NET.Modules.Identity.Contracts;

/// <summary>Identity 消费方机构单元投影集成事件的稳定消息类型。</summary>
/// <remarks>字符串常量发布后不可改名或删除；新增常量只能追加，已发布常量不得调整顺序。</remarks>
public static class IdentityOrganizationUnitProjectionIntegrationEventTypes
{
    /// <summary>租户机构单元状态已提交变更。</summary>
    public const string UnitChanged = "fullnet.organization.unit.changed";
}

/// <summary>机构单元投影对账 Host 权限码。</summary>
/// <remarks>权限码字符串发布后不可改名或删除；新增权限只能追加，已发布权限码不得调整顺序。</remarks>
public static class IdentityOrganizationUnitProjectionPermissions
{
    /// <summary>执行 dry-run 对账并读取差异报告。</summary>
    public const string ReconcileDryRun =
        "identity.organization_unit_projections.reconcile_dry_run";

    /// <summary>执行 apply 对账并写入 Identity 本地投影。</summary>
    public const string ReconcileApply =
        "identity.organization_unit_projections.reconcile_apply";
}

/// <summary>机构单元投影对账模式稳定机器码。</summary>
/// <remarks>字符串常量发布后不可改名或删除；新增常量只能追加，已发布常量不得调整顺序。</remarks>
public static class IdentityOrganizationUnitProjectionReconciliationModes
{
    /// <summary>只读对账，不写入投影表。</summary>
    public const string DryRun = "dry-run";

    /// <summary>尝试回填缺失投影或更新落后投影，不删除本地投影。</summary>
    public const string Apply = "apply";
}

/// <summary>表示租户机构单元创建、更新或禁用已与业务状态原子提交。</summary>
/// <remarks>字段顺序发布后不可调整；新增字段只能追加到末尾，以保持线格式兼容。 该事件经 MemoryPack 序列化后投递，字段顺序直接影响线格式。</remarks>
/// <param name="TenantId">所属租户标识。</param>
/// <param name="UnitId">机构单元稳定标识。</param>
/// <param name="Name">变更后的机构单元名称。</param>
/// <param name="IsActive">变更后是否处于活动状态。</param>
/// <param name="Version">机构单元单调递增版本号。</param>
/// <param name="ChangedAtUtc">变更提交时间（UTC）。</param>
[MemoryPackable]
public partial record IdentityOrganizationUnitChangedIntegrationEvent(
    Guid TenantId,
    Guid UnitId,
    string Name,
    bool IsActive,
    long Version,
    DateTimeOffset ChangedAtUtc);

/// <summary>机构单元投影回填与对账所需的最小只读快照。</summary>
/// <remarks>字段顺序发布后不可调整；新增字段只能追加到末尾，以保持线格式兼容。</remarks>
/// <param name="UnitId">机构单元稳定标识。</param>
/// <param name="Name">机构单元名称。</param>
/// <param name="IsActive">是否处于活动状态。</param>
/// <param name="Version">机构单元单调递增版本号。</param>
/// <param name="ChangedAtUtc">最近一次变更提交时间（UTC）。</param>
public sealed record IdentityOrganizationUnitProjectionSnapshot(
    Guid UnitId,
    string Name,
    bool IsActive,
    long Version,
    DateTimeOffset ChangedAtUtc);

/// <summary>按 UnitId 递增的 keyset 分页结果。</summary>
/// <remarks>字段顺序发布后不可调整；新增字段只能追加到末尾，以保持线格式兼容。</remarks>
/// <param name="Items">当前页的机构单元快照集合。</param>
/// <param name="NextAfterUnitId">有后续页时为本页最后一个机构单元标识；下一页从该标识之后读取，否则为 <see langword="null"/>。</param>
/// <param name="HasMore">是否仍有后续页。</param>
public sealed record IdentityOrganizationUnitProjectionPage(
    IReadOnlyList<IdentityOrganizationUnitProjectionSnapshot> Items,
    Guid? NextAfterUnitId,
    bool HasMore);

/// <summary>单页机构单元投影对账请求；仅接受 keyset 游标，不接受页码或偏移量。</summary>
/// <remarks>字段顺序发布后不可调整；新增字段只能追加到末尾，以保持线格式兼容。</remarks>
/// <param name="TenantId">目标租户标识。</param>
/// <param name="AfterUnitId">当前页起点游标；首页传 <see langword="null"/>。</param>
/// <param name="PageSize">单页行数，必须在 1 到 100 之间，超出范围将拒绝请求。</param>
/// <param name="Mode">对账模式机器码；参见 <see cref="IdentityOrganizationUnitProjectionReconciliationModes"/>。</param>
public sealed record ReconcileOrganizationUnitProjectionRequest(
    Guid TenantId,
    Guid? AfterUnitId,
    int PageSize,
    string Mode);

/// <summary>单页机构单元投影对账结果。</summary>
/// <remarks>
/// 只比较本页源快照对应的本地投影，不扫描仅存在于本地的行。
/// 写入器仅允许源版本递增，因此同版本的内容差异可以上报，但不会被当前写入器覆盖。
/// 字段顺序发布后不可调整。
/// </remarks>
/// <param name="TenantId">目标租户标识。</param>
/// <param name="Scanned">本页扫描的源端快照行数。</param>
/// <param name="Missing">Identity 侧缺失、需要回填的投影行数。</param>
/// <param name="Stale">本地版本落后或同版本下名称、启用状态不一致的行数。</param>
/// <param name="Extra">本地版本领先于本页源快照的行数；不回退版本，也不删除这些行。</param>
/// <param name="Applied">apply 模式下已交给写入器处理的差异数，不是数据库受影响行数；dry-run 下为 0。</param>
/// <param name="NextAfterUnitId">下一页起点游标；不存在更多页时为 <see langword="null"/>。</param>
/// <param name="HasMore">是否仍有后续页。</param>
/// <param name="IsComplete">源端分页已到达末尾；不表示全部差异均已消除。</param>
public sealed record ReconcileOrganizationUnitProjectionResponse(
    Guid TenantId,
    int Scanned,
    int Missing,
    int Stale,
    int Extra,
    int Applied,
    Guid? NextAfterUnitId,
    bool HasMore,
    bool IsComplete);

/// <summary>Organization 向 Identity 投影提供的批量只读目录端口。</summary>
public interface IIdentityOrganizationUnitProjectionSource
{
    /// <summary>
    /// 按租户 keyset 列出机构单元投影快照。
    /// </summary>
    /// <param name="tenantId">目标租户标识。</param>
    /// <param name="afterUnitId">当前页起点游标；首页传 <see langword="null"/>。</param>
    /// <param name="pageSize">单页行数；调用方应使用受控上限。</param>
    /// <param name="cancellationToken">请求取消令牌。</param>
    /// <returns>按源库的 UnitId 顺序返回当前页及后续游标；无匹配记录时返回成功的空页。</returns>
    /// <remarks>继续分页时应保持目标租户不变，并原样回传上一页的游标。</remarks>
    Task<Result<IdentityOrganizationUnitProjectionPage>> ListAsync(
        Guid tenantId,
        Guid? afterUnitId,
        int pageSize,
        CancellationToken cancellationToken = default);
}
