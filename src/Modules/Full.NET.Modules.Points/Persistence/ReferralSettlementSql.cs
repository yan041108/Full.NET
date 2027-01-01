using Full.NET.Data.Abstractions;
using Full.NET.Modules.Points.Contracts;

namespace Full.NET.Modules.Points.Persistence;

internal sealed record ReferralSettlementRow(int Qualified, long InviterIssued, long RecipientIssued,
    DateTimeOffset VerifiedAtUtc, DateTimeOffset SettledAtUtc)
{
    internal ReferralSettlementReceipt Receipt() => new(Qualified == 1, InviterIssued, RecipientIssued, VerifiedAtUtc, SettledAtUtc);
}

internal static class ReferralSettlementSql
{
    internal static readonly SqlStatement Find = new("points.referral_settlement_find", """
        SELECT Qualified, InviterIssued, RecipientIssued, VerifiedAtUtc, SettledAtUtc
        FROM fn_points_referral_settlement
        WHERE TenantId = @TenantId AND ProductCode = @ProductCode AND Id = @Id
        """, SqlDataScope.TenantRequired, SqlTenantBinding.CurrentTenantId);

    internal static readonly SqlStatement Insert = new("points.referral_settlement_insert", """
        INSERT INTO fn_points_referral_settlement
            (Id, TenantId, ProductCode, Qualified, InviterIssued, RecipientIssued, InviterGrantId, RecipientGrantId, VerifiedAtUtc, SettledAtUtc)
        VALUES (@Id, @TenantId, @ProductCode, @Qualified, @InviterIssued, @RecipientIssued,
            @InviterGrantId, @RecipientGrantId, @VerifiedAtUtc, @SettledAtUtc)
        """, SqlDataScope.TenantRequired, SqlTenantBinding.CurrentTenantId);

    internal static readonly SqlStatement Close = new("points.referral_settlement_close", """
        UPDATE fn_points_referral_commitment SET Status = @Status,
            ReleasedAtUtc = CASE WHEN InviterPoints > @InviterIssued OR RecipientPoints > @RecipientIssued THEN @SettledAtUtc ELSE NULL END
        WHERE TenantId = @TenantId AND ProductCode = @ProductCode AND ProgramId = @ProgramId
            AND Id = @Id AND Status = 'Reserved' AND HoldUntilUtc <= @VerifiedAtUtc
        """, SqlDataScope.TenantRequired, SqlTenantBinding.CurrentTenantId);
}
