using Full.NET.Data.Abstractions;

namespace Full.NET.Modules.Growth.Persistence;

internal static class ReferralCommitmentSql
{
    internal static readonly SqlStatement Read = new("growth.referral_commitment_read", """
        SELECT Id, TenantId, ProductCode, ProgramId, CampaignId, InviterId, RecipientId, InviterParticipantId,
            AdmissionVersion, ActivityDay, HoldUntilUtc, InviterPoints, RecipientPoints, InviterBudget, RecipientBudget
        FROM fn_growth_referral_commitment
        WHERE TenantId = @TenantId AND ProductCode = @ProductCode AND Id = @Id
        """, SqlDataScope.TenantRequired, SqlTenantBinding.CurrentTenantId);

    internal static readonly SqlStatement Insert = new("growth.referral_commitment_insert", """
        INSERT INTO fn_growth_referral_commitment
            (Id, TenantId, ProductCode, ProgramId, CampaignId, InviterId, RecipientId, InviterParticipantId,
             AdmissionVersion, ActivityDay, HoldUntilUtc, InviterPoints, RecipientPoints, InviterBudget, RecipientBudget)
        VALUES (@Id, @TenantId, @ProductCode, @ProgramId, @CampaignId, @InviterId, @RecipientId, @InviterParticipantId,
             @AdmissionVersion, @ActivityDay, @HoldUntilUtc, @InviterPoints, @RecipientPoints, @InviterBudget, @RecipientBudget)
        """, SqlDataScope.TenantRequired, SqlTenantBinding.CurrentTenantId);
}
