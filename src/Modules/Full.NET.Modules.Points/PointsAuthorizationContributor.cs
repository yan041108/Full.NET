using Full.NET.Modules.Identity.Contracts;

namespace Full.NET.Modules.Points;

internal static class PointsPermissions
{
    internal const string ListPrograms = "points.programs.read";
    internal const string CreateProgram = "points.programs.create";
    internal const string ActivateProgram = "points.budgets.approve";
    internal const string PauseProgram = "points.programs.pause";
    internal const string ClearProgram = "points.programs.clear";
    internal const string ArchiveProgram = "points.programs.archive";
    internal const string ListRequests = "points.requests.read";
    internal const string CreateGrant = "points.grants.create";
    internal const string CreateAdjustment = "points.adjustments.create";
    internal const string ReviewGrant = "points.grants.approve";
    internal const string ReviewAdjustment = "points.adjustments.approve";
    internal const string CreateReconciliation = "points.accounts.reconcile";
    internal const string ReadReferralAppealFund = "points.referral_appeal_funds.read";
    internal const string IncreaseReferralAppealFund = "points.referral_appeal_funds.increase";
    internal const string GetMyAccount = "points.wallets.read";
    internal const string ListMyEntries = GetMyAccount;
    internal const string ListMyBatches = GetMyAccount;
}

/// <summary>积分权限只适用于租户，个人钱包与运营操作分离。</summary>
internal sealed class PointsAuthorizationContributor : IAuthorizationCatalogContributor
{
    public AuthorizationModuleDefinition Module { get; } = new("points", "积分", 155);

    public IReadOnlyCollection<PermissionDefinition> Permissions { get; } =
    [
        new(PointsPermissions.ListPrograms, "查看积分计划", AuthorizationScope.Tenant),
        new(PointsPermissions.CreateProgram, "新建预算申请", AuthorizationScope.Tenant),
        new(PointsPermissions.ActivateProgram, "批准或恢复预算", AuthorizationScope.Tenant),
        new(PointsPermissions.PauseProgram, "暂停计划", AuthorizationScope.Tenant),
        new(PointsPermissions.ClearProgram, "转入清算", AuthorizationScope.Tenant),
        new(PointsPermissions.ArchiveProgram, "归档计划", AuthorizationScope.Tenant),
        new(PointsPermissions.ListRequests, "查询待审申请", AuthorizationScope.Tenant),
        new(PointsPermissions.CreateGrant, "申请发分", AuthorizationScope.Tenant),
        new(PointsPermissions.CreateAdjustment, "申请冲正或修复", AuthorizationScope.Tenant),
        new(PointsPermissions.ReviewGrant, "复核发分", AuthorizationScope.Tenant),
        new(PointsPermissions.ReviewAdjustment, "复核冲正或修复", AuthorizationScope.Tenant),
        new(PointsPermissions.CreateReconciliation, "核对账实差异", AuthorizationScope.Tenant),
        new(PointsPermissions.ReadReferralAppealFund, "查询推广申诉补差专户", AuthorizationScope.Tenant),
        new(PointsPermissions.IncreaseReferralAppealFund, "提高推广申诉补差专户限额", AuthorizationScope.Tenant),
        new(PointsPermissions.GetMyAccount, "查看本人积分", AuthorizationScope.Tenant),
    ];

    public IReadOnlyCollection<NavigationDefinition> Navigation { get; } =
    [
        new("points-programs", null, "points-programs", "/points/programs", "points-programs",
            "积分管理", "Points", "coins", 155, PointsPermissions.ListPrograms)
    ];

    public IReadOnlyCollection<AuthorizationActionDefinition> Actions { get; } =
    [
        new(PointsPermissions.CreateProgram, "points-programs", PointsPermissions.CreateProgram, "新建预算申请", "programs-create", 10),
        new(PointsPermissions.ActivateProgram, "points-programs", PointsPermissions.ActivateProgram, "批准或恢复预算", "budgets-approve", 20),
        new(PointsPermissions.PauseProgram, "points-programs", PointsPermissions.PauseProgram, "暂停计划", "programs-pause", 30),
        new(PointsPermissions.ClearProgram, "points-programs", PointsPermissions.ClearProgram, "转入清算", "programs-clear", 40),
        new(PointsPermissions.ArchiveProgram, "points-programs", PointsPermissions.ArchiveProgram, "归档计划", "programs-archive", 50),
        new(PointsPermissions.ListRequests, "points-programs", PointsPermissions.ListRequests, "查询待审申请", "requests-read", 60),
        new(PointsPermissions.CreateGrant, "points-programs", PointsPermissions.CreateGrant, "申请发分", "grants-create", 70),
        new(PointsPermissions.CreateAdjustment, "points-programs", PointsPermissions.CreateAdjustment, "申请冲正或修复", "adjustments-create", 80),
        new(PointsPermissions.ReviewGrant, "points-programs", PointsPermissions.ReviewGrant, "复核发分", "grants-approve", 90),
        new(PointsPermissions.ReviewAdjustment, "points-programs", PointsPermissions.ReviewAdjustment, "复核冲正或修复", "adjustments-approve", 100),
        new(PointsPermissions.CreateReconciliation, "points-programs", PointsPermissions.CreateReconciliation, "核对账实差异", "accounts-reconcile", 110),
        new(PointsPermissions.ReadReferralAppealFund, "points-programs", PointsPermissions.ReadReferralAppealFund, "查询推广申诉补差专户", "referral-appeal-fund-read", 120),
        new(PointsPermissions.IncreaseReferralAppealFund, "points-programs", PointsPermissions.IncreaseReferralAppealFund, "提高推广申诉补差专户限额", "referral-appeal-fund-increase", 130),
    ];
}
