using Full.NET.Data.Abstractions;

namespace Full.NET.Modules.Points.Persistence;

internal sealed record ReferralAppealFundRow(long BudgetLimit, long Issued);
internal sealed record ReferralAppealPaymentRow(Guid Id, Guid BindingId, int InviterEntitled, int RecipientEntitled,
    int InviterPoints, int RecipientPoints, string Status, DateTimeOffset? PaidAtUtc);

internal static class ReferralAppealSql
{
    internal static readonly SqlStatement Fund = new("points.referral_appeal_fund_find", """
        SELECT BudgetLimit, Issued FROM fn_points_referral_appeal_fund
        WHERE TenantId = @TenantId AND ProductCode = @ProductCode AND ProgramId = @ProgramId AND CampaignId = @CampaignId
        """, SqlDataScope.TenantRequired, SqlTenantBinding.CurrentTenantId);

    internal static readonly SqlStatement OpenFund = new("points.referral_appeal_fund_open", """
        INSERT INTO fn_points_referral_appeal_fund
            (Id, TenantId, ProductCode, ProgramId, CampaignId, BudgetLimit, Issued, UpdatedById, UpdatedAtUtc)
        VALUES (@Id, @TenantId, @ProductCode, @ProgramId, @CampaignId, @BudgetLimit, 0, @ActorId, @Now)
        """, SqlDataScope.TenantRequired, SqlTenantBinding.CurrentTenantId);

    internal static readonly SqlStatement IncreaseFund = new("points.referral_appeal_fund_increase", """
        UPDATE fn_points_referral_appeal_fund SET BudgetLimit = @BudgetLimit, UpdatedById = @ActorId, UpdatedAtUtc = @Now
        WHERE TenantId = @TenantId AND ProductCode = @ProductCode AND ProgramId = @ProgramId AND CampaignId = @CampaignId
            AND BudgetLimit = @PreviousLimit AND BudgetLimit < @BudgetLimit
        """, SqlDataScope.TenantRequired, SqlTenantBinding.CurrentTenantId);

    internal static readonly SqlStatement Spend = new("points.referral_appeal_fund_spend", """
        UPDATE fn_points_referral_appeal_fund SET Issued = Issued + @Amount
        WHERE TenantId = @TenantId AND ProductCode = @ProductCode AND ProgramId = @ProgramId AND CampaignId = @CampaignId
            AND Issued = @PreviousIssued AND Issued <= BudgetLimit - @Amount
        """, SqlDataScope.TenantRequired, SqlTenantBinding.CurrentTenantId);

    internal static readonly SqlStatement BaseCampaign = new("points.referral_appeal_fund_campaign", """
        SELECT COUNT(*) FROM fn_points_referral_commitment
        WHERE TenantId = @TenantId AND ProductCode = @ProductCode AND ProgramId = @ProgramId AND CampaignId = @CampaignId
        """, SqlDataScope.TenantRequired, SqlTenantBinding.CurrentTenantId);

    internal static readonly SqlStatement Payment = new("points.referral_appeal_payment_find", """
        SELECT Id, BindingId, InviterEntitled, RecipientEntitled, InviterPoints, RecipientPoints, Status, PaidAtUtc
        FROM fn_points_referral_appeal
        WHERE TenantId = @TenantId AND ProductCode = @ProductCode AND Id = @Id AND BindingId = @BindingId
            AND ProgramId = @ProgramId AND CampaignId = @CampaignId
        """, SqlDataScope.TenantRequired, SqlTenantBinding.CurrentTenantId);

    internal static readonly SqlStatement Record = new("points.referral_appeal_payment_record", """
        INSERT INTO fn_points_referral_appeal
            (Id, TenantId, ProductCode, BindingId, ProgramId, CampaignId, InviterEntitled, RecipientEntitled,
                InviterPoints, RecipientPoints, Status, DecidedAtUtc)
        VALUES (@Id, @TenantId, @ProductCode, @BindingId, @ProgramId, @CampaignId, @InviterEntitled, @RecipientEntitled,
                @InviterPoints, @RecipientPoints, 'PendingBudget', @DecidedAtUtc)
        """, SqlDataScope.TenantRequired, SqlTenantBinding.CurrentTenantId);

    internal static readonly SqlStatement Paid = new("points.referral_appeal_payment_paid", """
        UPDATE fn_points_referral_appeal SET Status = @Status, PaidAtUtc = @PaidAtUtc
        WHERE TenantId = @TenantId AND ProductCode = @ProductCode AND Id = @Id AND BindingId = @BindingId
            AND ProgramId = @ProgramId AND CampaignId = @CampaignId AND Status = 'PendingBudget'
        """, SqlDataScope.TenantRequired, SqlTenantBinding.CurrentTenantId);

    internal static readonly SqlStatement Backlog = new("points.referral_appeal_payment_backlog", """
        SELECT COUNT(*) FROM fn_points_referral_appeal
        WHERE TenantId = @TenantId AND ProductCode = @ProductCode AND ProgramId = @ProgramId AND CampaignId = @CampaignId
            AND Status = 'PendingBudget'
        """, SqlDataScope.TenantRequired, SqlTenantBinding.CurrentTenantId);

    private const string Ready = """
        SELECT a.Id FROM fn_points_referral_appeal a INNER JOIN fn_points_referral_appeal_fund b
            ON b.TenantId = a.TenantId AND b.ProductCode = a.ProductCode AND b.ProgramId = a.ProgramId AND b.CampaignId = a.CampaignId
        WHERE a.TenantId = @TenantId AND a.ProductCode = @ProductCode AND a.Status = 'PendingBudget'
            AND (a.RetryAfterUtc IS NULL OR a.RetryAfterUtc <= @Now)
            AND b.BudgetLimit - b.Issued >= a.InviterPoints + a.RecipientPoints
        ORDER BY a.DecidedAtUtc, a.Id
        """;

    internal static readonly SqlStatement ReadyFetch = new("points.referral_appeal_payment_fetch",
        Ready + " OFFSET 0 ROWS FETCH NEXT 25 ROWS ONLY", SqlDataScope.TenantRequired, SqlTenantBinding.CurrentTenantId);
    internal static readonly SqlStatement ReadyLimit = new("points.referral_appeal_payment_limit", Ready + " LIMIT 25", SqlDataScope.TenantRequired, SqlTenantBinding.CurrentTenantId);

    internal static readonly SqlStatement Defer = new("points.referral_appeal_payment_defer", """
        UPDATE fn_points_referral_appeal SET RetryAfterUtc = @RetryAfterUtc
        WHERE TenantId = @TenantId AND ProductCode = @ProductCode AND Id = @Id AND Status = 'PendingBudget'
            AND (RetryAfterUtc IS NULL OR RetryAfterUtc <= @Now)
        """, SqlDataScope.TenantRequired, SqlTenantBinding.CurrentTenantId);

    internal static readonly SqlStatement OpenWindows = new("points.referral_appeal_open_windows", """
        SELECT COUNT(*) FROM fn_points_referral_commitment c INNER JOIN fn_points_referral_settlement s
            ON s.TenantId = c.TenantId AND s.ProductCode = c.ProductCode AND s.Id = c.Id
        WHERE c.TenantId = @TenantId AND c.ProductCode = @ProductCode AND c.ProgramId = @ProgramId AND c.HoldUntilUtc > @AppealCutoff
        """, SqlDataScope.TenantRequired, SqlTenantBinding.CurrentTenantId);

    internal static readonly SqlStatement ClosedAppeals = new("points.referral_appeal_archive_paid", """
        SELECT COUNT(*) FROM fn_points_referral_appeal
        WHERE TenantId = @TenantId AND ProductCode = @ProductCode AND ProgramId = @ProgramId
            AND Id IN @AppealIds AND Status IN ('Paid', 'NoDifference')
        """, SqlDataScope.TenantRequired, SqlTenantBinding.CurrentTenantId);

    internal static readonly SqlStatement LedgerIssued = new("points.referral_appeal_fund_ledger", """
        SELECT COALESCE(SUM(r.Amount), 0) FROM fn_points_referral_appeal a JOIN fn_points_grant_request r
            ON r.TenantId = a.TenantId AND r.ProductCode = a.ProductCode AND r.ProgramId = a.ProgramId AND r.OriginalId = a.Id
        WHERE a.TenantId = @TenantId AND a.ProductCode = @ProductCode AND a.ProgramId = @ProgramId AND a.CampaignId = @CampaignId
            AND a.Status = 'Paid' AND r.OperationKind = 'ReferralAppeal' AND r.Status = 'Approved'
        """, SqlDataScope.TenantRequired, SqlTenantBinding.CurrentTenantId);

    internal static readonly SqlStatement FundIssued = new("points.referral_appeal_fund_reconcile", """
        SELECT COALESCE(SUM(InviterPoints + RecipientPoints), 0) FROM fn_points_referral_appeal
        WHERE TenantId = @TenantId AND ProductCode = @ProductCode AND ProgramId = @ProgramId AND CampaignId = @CampaignId
            AND Status = 'Paid'
        """, SqlDataScope.TenantRequired, SqlTenantBinding.CurrentTenantId);
}
