using Full.NET.Data.Abstractions;

namespace Full.NET.Modules.Growth.Persistence;

internal sealed record ReferralObservationBinding(Guid Id, Guid RecipientId, Guid ParticipantId,
    int AdmissionVersion, DateTimeOffset RegisteredAtUtc, DateTimeOffset HoldUntilUtc, long InviterCap, long RecipientCap);
internal sealed record VerifiedReferralObservation(int Qualified, int MilestoneFlags, int ActiveDays, int InviterPoints,
    int RecipientPoints, DateTimeOffset VerifiedAtUtc);

internal static class ReferralObservationSql
{
    private const string Binding = """
        SELECT c.Id, c.RecipientId, r.ParticipantId, c.AdmissionVersion, r.RegisteredAtUtc, c.HoldUntilUtc,
            c.InviterPoints AS InviterCap, c.RecipientPoints AS RecipientCap
        FROM fn_growth_referral_commitment c
        JOIN fn_growth_referral r ON r.TenantId = c.TenantId AND r.ProductCode = c.ProductCode
            AND r.Id = c.Id AND r.UserId = c.RecipientId AND r.SourceId IS NOT NULL AND r.BoundAtUtc IS NOT NULL
        WHERE c.TenantId = @TenantId AND c.ProductCode = @ProductCode
        """;

    internal static readonly SqlStatement Read = new("growth.referral_observation_binding", $"""
        {Binding} AND c.Id = @Id
        """, SqlDataScope.TenantRequired, SqlTenantBinding.CurrentTenantId);

    internal static readonly SqlStatement Own = new("growth.referral_observation_own", $"""
        {Binding} AND c.Id = @Id AND c.RecipientId = @RecipientId
        """, SqlDataScope.TenantRequired, SqlTenantBinding.CurrentTenantId);

    private const string Due = """
        AND c.AdmissionVersion = @AdmissionVersion AND c.HoldUntilUtc <= @ThroughUtc
        AND NOT EXISTS (
            SELECT 1 FROM fn_growth_referral_observation o
            WHERE o.TenantId = @TenantId AND o.ProductCode = @ProductCode AND o.Id = c.Id)
        ORDER BY c.HoldUntilUtc, c.Id
        """;

    internal static readonly SqlStatement DueFetch = new("growth.referral_observation_due_fetch", $"""
        {Binding} {Due} OFFSET 0 ROWS FETCH NEXT 25 ROWS ONLY
        """, SqlDataScope.TenantRequired, SqlTenantBinding.CurrentTenantId);

    internal static readonly SqlStatement DueLimit = new("growth.referral_observation_due_limit", $"""
        {Binding} {Due} LIMIT 25
        """, SqlDataScope.TenantRequired, SqlTenantBinding.CurrentTenantId);

    internal static readonly SqlStatement Verified = new("growth.referral_observation_verified", """
        SELECT Qualified, MilestoneFlags, ActiveDays, InviterPoints, RecipientPoints, VerifiedAtUtc
        FROM fn_growth_referral_observation
        WHERE TenantId = @TenantId AND ProductCode = @ProductCode AND Id = @Id
        """, SqlDataScope.TenantRequired, SqlTenantBinding.CurrentTenantId);

    internal static readonly SqlStatement Seal = new("growth.referral_observation_seal", """
        INSERT INTO fn_growth_referral_observation
            (Id, TenantId, ProductCode, Qualified, MilestoneFlags, ActiveDays, InviterPoints, RecipientPoints, EvidenceJson, VerifiedAtUtc)
        SELECT c.Id, c.TenantId, c.ProductCode, @Qualified, @MilestoneFlags, @ActiveDays,
            @InviterPoints, @RecipientPoints, @EvidenceJson, @VerifiedAtUtc
        FROM fn_growth_referral_commitment c
        WHERE c.TenantId = @TenantId AND c.ProductCode = @ProductCode AND c.Id = @Id
            AND c.HoldUntilUtc <= @VerifiedAtUtc AND NOT EXISTS (
                SELECT 1 FROM fn_growth_referral_observation o
                WHERE o.TenantId = @TenantId AND o.ProductCode = @ProductCode AND o.Id = @Id)
        """, SqlDataScope.TenantRequired, SqlTenantBinding.CurrentTenantId);
}
