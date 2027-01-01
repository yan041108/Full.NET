using Full.NET.Data.Abstractions;

namespace Full.NET.Modules.Points.Persistence;

// 聚合的物理数值类型因提供程序而异，按列转换为 64 位整数。
internal sealed class ReferralBudgetTotals
{
    public long Inviter { get; init; }
    public long Recipient { get; init; }
    public long Conflicts { get; init; }
}

internal sealed class ReferralQuota
{
    public long Daily { get; init; }
    public long Monthly { get; init; }
}

/// <summary>按原申请核对已预占与已发放额度。预占成功的原单保留日、月名额记录。</summary>
internal static class ReferralBudgetSql
{
    internal static readonly SqlStatement Status = new(
        "points.referral_budget_status", """
        SELECT CASE WHEN ProgramId = @ProgramId AND CampaignId = @CampaignId
            AND InviterId = @InviterId AND RecipientId = @RecipientId AND InviterParticipantId = @InviterParticipantId
            AND AdmissionVersion = @AdmissionVersion AND ActivityDay = @ActivityDay AND HoldUntilUtc = @HoldUntilUtc
            AND InviterPoints = @InviterPoints AND RecipientPoints = @RecipientPoints
            AND InviterBudget = @InviterBudget AND RecipientBudget = @RecipientBudget
            THEN Status ELSE 'Conflict' END FROM fn_points_referral_commitment
        WHERE TenantId = @TenantId AND ProductCode = @ProductCode AND Id = @Id
        """, SqlDataScope.TenantRequired, SqlTenantBinding.CurrentTenantId);

    internal static readonly SqlStatement Insert = new(
        "points.referral_budget_insert", """
        INSERT INTO fn_points_referral_commitment
            (Id, TenantId, ProductCode, ProgramId, CampaignId, InviterId, RecipientId, InviterParticipantId, AdmissionVersion, ActivityDay, HoldUntilUtc, InviterPoints, RecipientPoints, InviterBudget, RecipientBudget, Status)
        VALUES (@Id, @TenantId, @ProductCode, @ProgramId, @CampaignId, @InviterId, @RecipientId, @InviterParticipantId, @AdmissionVersion, @ActivityDay, @HoldUntilUtc, @InviterPoints, @RecipientPoints, @InviterBudget, @RecipientBudget, @Status)
        """, SqlDataScope.TenantRequired, SqlTenantBinding.CurrentTenantId);

    internal static readonly SqlStatement Campaign = new(
        "points.referral_budget_campaign", """
        SELECT COALESCE(SUM(CASE WHEN c.Status = 'Reserved' THEN c.InviterPoints WHEN c.Status = 'Settled' THEN s.InviterIssued ELSE 0 END), 0) AS Inviter,
            COALESCE(SUM(CASE WHEN c.Status = 'Reserved' THEN c.RecipientPoints WHEN c.Status = 'Settled' THEN s.RecipientIssued ELSE 0 END), 0) AS Recipient,
            COALESCE(SUM(CASE WHEN c.ProgramId <> @ProgramId OR c.InviterBudget <> @InviterBudget OR c.RecipientBudget <> @RecipientBudget
                OR c.InviterPoints <> @InviterPoints OR c.RecipientPoints <> @RecipientPoints
                OR (c.Status = 'Settled' AND (s.Id IS NULL OR s.InviterIssued <= 0 OR s.RecipientIssued <= 0
                    OR s.InviterIssued > c.InviterPoints OR s.RecipientIssued > c.RecipientPoints)) THEN 1 ELSE 0 END), 0) AS Conflicts
        FROM fn_points_referral_commitment c
        LEFT JOIN fn_points_referral_settlement s ON s.TenantId = c.TenantId AND s.ProductCode = c.ProductCode AND s.Id = c.Id
        WHERE c.TenantId = @TenantId AND c.ProductCode = @ProductCode AND c.CampaignId = @CampaignId AND c.Status <> 'Unavailable'
        """, SqlDataScope.TenantRequired, SqlTenantBinding.CurrentTenantId);

    internal static readonly SqlStatement Quota = new(
        "points.referral_budget_quota", """
        SELECT COALESCE(SUM(CASE WHEN ActivityDay = @ActivityDay THEN 1 ELSE 0 END), 0) AS Daily, COUNT(*) AS Monthly
        FROM fn_points_referral_commitment
        WHERE TenantId = @TenantId AND ProductCode = @ProductCode AND InviterParticipantId = @InviterParticipantId
            AND ActivityDay > @MonthStart AND ActivityDay <= @MonthEnd AND Status IN ('Reserved', 'Released', 'Settled')
        """, SqlDataScope.TenantRequired, SqlTenantBinding.CurrentTenantId);

    internal static readonly SqlStatement Unsettled = new(
        "points.referral_budget_unsettled", """
        SELECT COUNT(*) FROM fn_points_referral_commitment
        WHERE TenantId = @TenantId AND ProductCode = @ProductCode AND ProgramId = @ProgramId AND Status = 'Reserved'
        """, SqlDataScope.TenantRequired, SqlTenantBinding.CurrentTenantId);

    internal static readonly SqlStatement Reserved = new(
        "points.referral_budget_reserved", """
        SELECT COALESCE(SUM(c.InviterPoints + c.RecipientPoints - COALESCE(p.Paid, 0)), 0)
        FROM fn_points_referral_commitment c
        LEFT JOIN (
            SELECT BindingId, SUM(InviterPaid + RecipientPaid) AS Paid
            FROM fn_points_referral_installment
            WHERE TenantId = @TenantId AND ProductCode = @ProductCode AND ProgramId = @ProgramId GROUP BY BindingId
        ) p ON p.BindingId = c.Id
        WHERE c.TenantId = @TenantId AND c.ProductCode = @ProductCode AND c.ProgramId = @ProgramId AND c.Status = 'Reserved'
        """, SqlDataScope.TenantRequired, SqlTenantBinding.CurrentTenantId);
}
