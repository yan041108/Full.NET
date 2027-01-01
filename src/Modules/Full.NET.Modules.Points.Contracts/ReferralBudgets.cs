using MemoryPack;

namespace Full.NET.Modules.Points.Contracts;

/// <summary>只携带原单定位信息。金额、归属和额度由增长原件确定。</summary>
[MemoryPackable]
public partial record ReferralBudgetRequested(Guid TenantId, string ProductCode, Guid BindingId)
{
    /// <summary>推广归属已写入，积分待受理。</summary>
    public const string Type = "fullnet.points.referral_budget.requested";
}

/// <summary>一笔直接邀请的双边预算申请。积分服务冻结两个额度，分别保留发放依据。</summary>
public sealed record ReferralCommitment(Guid Id, Guid TenantId, string ProductCode, Guid ProgramId, Guid CampaignId,
    Guid InviterId, Guid RecipientId, Guid InviterParticipantId, int AdmissionVersion, int ActivityDay,
    DateTimeOffset HoldUntilUtc, long InviterPoints, long RecipientPoints, long InviterBudget, long RecipientBudget);

/// <summary>在积分事务外从增长模块取得已经落库的原申请。</summary>
public interface IReferralCommitmentSource
{
    /// <summary>按当前租户、产品和绑定标识读取不可变申请。</summary>
    Task<ReferralCommitment?> ReadAsync(string productCode, Guid bindingId, CancellationToken token);
}

/// <summary>查询积分侧的实际预占结果，仅核对原申请。未处理返回空，内容变化返回 Conflict。</summary>
public interface IReferralBudgetReader
{
    /// <summary>按已核实的完整申请读取受理状态。</summary>
    Task<string?> StatusAsync(ReferralCommitment commitment, CancellationToken token);

    /// <summary>仅在原单参数一致时返回实际发放和释放所用的回执。</summary>
    Task<ReferralSettlementReceipt?> SettlementAsync(ReferralCommitment commitment, CancellationToken token);

    /// <summary>读取还原到相同预占原件的累计分次核销毛额。</summary>
    Task<ReferralInstallmentProgress?> InstallmentsAsync(ReferralCommitment commitment, CancellationToken token);
}
