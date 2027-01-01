using MemoryPack;

namespace Full.NET.Modules.Points.Contracts;

/// <summary>指向原产品内已独立裁决的补差原件。</summary>
[MemoryPackable]
public sealed partial record ReferralAppealApproved(Guid TenantId, string ProductCode, Guid AppealId)
{
    public const string Type = "fullnet.points.referral_appeal.approved";
}

/// <summary>裁决固定两侧累计应得额。积分侧按原核销额计算正差额。</summary>
public sealed record ReferralAppealAward(ReferralCommitment Commitment, Guid AppealId,
    int InviterEntitled, int RecipientEntitled, DateTimeOffset DecidedAtUtc);

/// <summary>补差专户的实际处理结果。金额为抵扣欠分前的发放额。</summary>
public sealed record ReferralAppealPayment(string Status, int InviterPoints, int RecipientPoints, DateTimeOffset? PaidAtUtc);

public interface IReferralAppealSource
{
    Task<ReferralAppealAward?> ReadApprovedAsync(string productCode, Guid appealId, CancellationToken token);

    /// <summary>按主键分页提供仍需在原计划核账的已受理工单，每页最多 100 笔。</summary>
    Task<IReadOnlyList<Guid>> ReadArchiveAppealsAsync(string productCode, Guid programId, Guid? afterId, CancellationToken token);
}

public interface IReferralAppealReader
{
    Task<ReferralAppealPayment?> ReadPaymentAsync(ReferralCommitment commitment, Guid appealId, CancellationToken token);
}
