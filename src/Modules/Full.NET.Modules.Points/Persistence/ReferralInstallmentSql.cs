using Full.NET.Data.Abstractions;
using Full.NET.Modules.Points.Contracts;

namespace Full.NET.Modules.Points.Persistence;

internal sealed class ReferralInstallmentTotals
{
    public long InviterIssued { get; init; }
    public long RecipientIssued { get; init; }

    internal ReferralInstallmentProgress Progress() => new(InviterIssued, RecipientIssued);
}

internal sealed record ReferralInstallmentRow(int InviterTarget, int RecipientTarget, DateTimeOffset VerifiedAtUtc);

internal static class ReferralInstallmentSql
{
    internal static readonly SqlStatement Totals = new("points.referral_installment_totals", """
        SELECT COALESCE(SUM(InviterPaid), 0) AS InviterIssued, COALESCE(SUM(RecipientPaid), 0) AS RecipientIssued
        FROM fn_points_referral_installment
        WHERE TenantId = @TenantId AND ProductCode = @ProductCode AND ProgramId = @ProgramId AND BindingId = @BindingId
        """, SqlDataScope.TenantRequired, SqlTenantBinding.CurrentTenantId);

    internal static readonly SqlStatement Read = new("points.referral_installment_read", """
        SELECT InviterTarget, RecipientTarget, VerifiedAtUtc FROM fn_points_referral_installment
        WHERE TenantId = @TenantId AND ProductCode = @ProductCode AND ProgramId = @ProgramId AND BindingId = @BindingId AND Id = @Id
        """, SqlDataScope.TenantRequired, SqlTenantBinding.CurrentTenantId);

    internal static readonly SqlStatement Insert = new("points.referral_installment_insert", """
        INSERT INTO fn_points_referral_installment (Id, TenantId, ProductCode, ProgramId, BindingId, InviterTarget, RecipientTarget,
            InviterPaid, RecipientPaid, InviterGrantId, RecipientGrantId, VerifiedAtUtc, PaidAtUtc)
        VALUES (@Id, @TenantId, @ProductCode, @ProgramId, @BindingId, @InviterTarget, @RecipientTarget,
            @InviterPaid, @RecipientPaid, @InviterGrantId, @RecipientGrantId, @VerifiedAtUtc, @PaidAtUtc)
        """, SqlDataScope.TenantRequired, SqlTenantBinding.CurrentTenantId);
}
