using MemoryPack;

namespace Full.NET.Modules.Points.Contracts;

/// <summary>只定位增长侧已经封存的原件，消息本身没有金额或收款人。</summary>
[MemoryPackable]
public partial record ReferralSettlementRequested(Guid TenantId, string ProductCode, Guid BindingId)
{
    /// <summary>推广观察核验待按原预占结算。</summary>
    public const string Type = "fullnet.points.referral_settlement.requested";
}

/// <summary>从增长侧权威封存读取的双边候选金额及关联预算原件。</summary>
public sealed record ReferralSettlement(ReferralCommitment Commitment, bool Qualified, long InviterPoints,
    long RecipientPoints, DateTimeOffset VerifiedAtUtc);

/// <summary>不可变的积分权威回执。双方金额以实际核销的毛额记录。</summary>
public sealed record ReferralSettlementReceipt(bool Qualified, long InviterIssued, long RecipientIssued,
    DateTimeOffset VerifiedAtUtc, DateTimeOffset SettledAtUtc);

/// <summary>积分事务外取得原件，客户端不得提交结算事实。</summary>
public interface IReferralSettlementSource
{
    /// <summary>按已核实的租户产品与直接绑定编号读取封存结果。</summary>
    Task<ReferralSettlement?> ReadSettlementAsync(string productCode, Guid bindingId, CancellationToken token);
}
