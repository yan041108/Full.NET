using Full.NET.Data.Abstractions;

namespace Full.NET.Modules.Growth.Persistence;

internal sealed record ReferralProgressRow(DateTimeOffset ThroughUtc, int InviterTarget, int RecipientTarget);
internal sealed record ReferralInstallmentSeal(int InviterTarget, int RecipientTarget, DateTimeOffset VerifiedAtUtc);

internal static class ReferralInstallmentSql
{
    private const string Due = """
        SELECT c.Id, c.RecipientId, r.ParticipantId, c.AdmissionVersion, r.RegisteredAtUtc, c.HoldUntilUtc,
            c.InviterPoints AS InviterCap, c.RecipientPoints AS RecipientCap
        FROM fn_growth_referral_commitment c
        JOIN fn_growth_referral r ON r.TenantId = c.TenantId AND r.ProductCode = c.ProductCode
            AND r.Id = c.Id AND r.UserId = c.RecipientId AND r.SourceId IS NOT NULL AND r.BoundAtUtc IS NOT NULL
        LEFT JOIN fn_growth_referral_progress p ON p.TenantId = c.TenantId AND p.ProductCode = c.ProductCode AND p.Id = c.Id
        WHERE c.TenantId = @TenantId AND c.ProductCode = @ProductCode AND c.AdmissionVersion = @AdmissionVersion
            AND r.RegisteredAtUtc <= @ThroughUtc AND (p.Id IS NULL OR p.ThroughUtc < @ThroughUtc)
            AND NOT EXISTS (
                SELECT 1 FROM fn_growth_referral_observation o
                WHERE o.TenantId = @TenantId AND o.ProductCode = @ProductCode AND o.Id = c.Id)
        ORDER BY CASE WHEN p.Id IS NULL THEN 0 ELSE 1 END, p.ThroughUtc, c.HoldUntilUtc, c.Id
        """;

    internal static readonly SqlStatement DueFetch = new("growth.referral_progress_fetch", Due + " OFFSET 0 ROWS FETCH NEXT 25 ROWS ONLY", SqlDataScope.TenantRequired, SqlTenantBinding.CurrentTenantId);
    internal static readonly SqlStatement DueLimit = new("growth.referral_progress_limit", Due + " LIMIT 25", SqlDataScope.TenantRequired, SqlTenantBinding.CurrentTenantId);

    internal static readonly SqlStatement ReadProgress = new("growth.referral_progress_read", """
        SELECT ThroughUtc, InviterTarget, RecipientTarget FROM fn_growth_referral_progress
        WHERE TenantId = @TenantId AND ProductCode = @ProductCode AND Id = @Id
        """, SqlDataScope.TenantRequired, SqlTenantBinding.CurrentTenantId);

    internal static readonly SqlStatement InsertProgress = new("growth.referral_progress_insert", """
        INSERT INTO fn_growth_referral_progress (Id, TenantId, ProductCode, ThroughUtc, InviterTarget, RecipientTarget)
        VALUES (@Id, @TenantId, @ProductCode, @ThroughUtc, @InviterTarget, @RecipientTarget)
        """, SqlDataScope.TenantRequired, SqlTenantBinding.CurrentTenantId);

    internal static readonly SqlStatement Advance = new("growth.referral_progress_advance", """
        UPDATE fn_growth_referral_progress SET ThroughUtc = @ThroughUtc, InviterTarget = @InviterTarget, RecipientTarget = @RecipientTarget
        WHERE TenantId = @TenantId AND ProductCode = @ProductCode AND Id = @Id
            AND ThroughUtc = @PreviousThroughUtc AND ThroughUtc < @ThroughUtc
        """, SqlDataScope.TenantRequired, SqlTenantBinding.CurrentTenantId);

    internal static readonly SqlStatement Read = new("growth.referral_installment_read", """
        SELECT InviterTarget, RecipientTarget, VerifiedAtUtc FROM fn_growth_referral_installment
        WHERE TenantId = @TenantId AND ProductCode = @ProductCode AND Id = @Id AND BindingId = @BindingId
        """, SqlDataScope.TenantRequired, SqlTenantBinding.CurrentTenantId);

    internal static readonly SqlStatement Insert = new("growth.referral_installment_insert", """
        INSERT INTO fn_growth_referral_installment (Id, TenantId, ProductCode, BindingId,
            InviterTarget, RecipientTarget, ThroughUtc, VerifiedAtUtc, EvidenceJson)
        VALUES (@Id, @TenantId, @ProductCode, @BindingId, @InviterTarget, @RecipientTarget, @ThroughUtc, @VerifiedAtUtc, @EvidenceJson)
        """, SqlDataScope.TenantRequired, SqlTenantBinding.CurrentTenantId);

    internal static readonly SqlStatement FlagRisk = new("growth.referral_review_product_flag", """
        INSERT INTO fn_growth_referral_review (Id, TenantId, ProductCode, Status, Reason, FlaggedAtUtc)
        VALUES (@Id, @TenantId, @ProductCode, 'Pending', @Reason, @FlaggedAtUtc)
        """, SqlDataScope.TenantRequired, SqlTenantBinding.CurrentTenantId);
}
