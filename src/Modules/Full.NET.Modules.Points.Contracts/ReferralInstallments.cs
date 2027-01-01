using MemoryPack;

namespace Full.NET.Modules.Points.Contracts;

/// <summary>增长侧封存的一次累计核验。消息只定位原件。</summary>
[MemoryPackable]
public sealed partial record ReferralInstallmentRequested(Guid TenantId, string ProductCode, Guid BindingId, Guid CheckpointId)
{
    public const string Type = "fullnet.points.referral_installment.requested";
}

/// <summary>累计候选值和当前复核门禁。积分侧只核销尚未支付的正差额。</summary>
public sealed record ReferralInstallment(ReferralCommitment Commitment, Guid CheckpointId, int InviterTarget,
    int RecipientTarget, DateTimeOffset VerifiedAtUtc, string ReviewStatus);

/// <summary>原预占已经分次核销的毛额，关联实际积分批次。</summary>
public sealed record ReferralInstallmentProgress(long InviterIssued, long RecipientIssued);

public interface IReferralInstallmentSource
{
    Task<ReferralInstallment?> ReadInstallmentAsync(string productCode, Guid bindingId, Guid checkpointId, CancellationToken token);
}
