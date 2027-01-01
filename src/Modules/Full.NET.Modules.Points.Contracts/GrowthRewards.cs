using MemoryPack;

namespace Full.NET.Modules.Points.Contracts;

/// <summary>积分模块拥有的增长任务专用请求与回执，独立运营发放不进入该路由。</summary>
public static class GrowthRewardEvents
{
    /// <summary>增长任务日及奖励已在 Growth 持久化，等待积分计划受理。</summary>
    public const string Requested = "fullnet.points.growth_reward.requested";

    /// <summary>积分账户事务已确定预占或最终结果。</summary>
    public const string Changed = "fullnet.points.growth_reward.changed";
}

/// <summary>固定增长任务事实。增长任务主键即跨模块奖励键，不使用传输消息编号去重。</summary>
/// <param name="TenantId">受理租户。</param>
/// <param name="ProductCode">已验证的产品。</param>
/// <param name="ProgramId">发生时积分计划。</param>
/// <param name="UserId">参与者账号。</param>
/// <param name="TaskCode">业务类型，决定原件查询路径。</param>
/// <param name="RewardId">增长任务主键。</param>
/// <param name="AdmissionVersion">发生时准入版本。</param>
/// <param name="ActivityDate">活动日，按年月日八位整数表示。</param>
/// <param name="Amount">原件核定分值。</param>
[MemoryPackable]
public partial record GrowthReward(Guid TenantId, string ProductCode, Guid ProgramId, Guid UserId,
    Guid RewardId, int AdmissionVersion, int ActivityDate, int Amount, string TaskCode);

/// <summary>积分申请结果。终态优先于预占，乱序重放不能回退状态。</summary>
/// <param name="TenantId">申请所属租户。</param>
/// <param name="ProductCode">申请所属产品。</param>
/// <param name="ProgramId">原积分计划。</param>
/// <param name="UserId">原受益人。</param>
/// <param name="TaskCode">业务类型，决定原件查询路径。</param>
/// <param name="RewardId">增长任务主键。</param>
/// <param name="GrantId">积分受理凭证。</param>
/// <param name="Amount">原申请分值。</param>
/// <param name="Status">受理状态或终态。</param>
[MemoryPackable]
public partial record GrowthReceipt(Guid TenantId, string ProductCode, Guid ProgramId, Guid UserId,
    Guid RewardId, Guid GrantId, long Amount, string Status, string TaskCode);

/// <summary>经独立复核且不可变的每日任务活动预算。零额度只用于升级前未核定上限的版本。</summary>
/// <param name="CampaignId">活动版本标识。</param>
/// <param name="BudgetLimit">全活动允许发放的最高积分。</param>
public sealed record CampaignApproval(Guid CampaignId, long BudgetLimit);

/// <summary>从原件取回的计奖凭据，不接受消息自行指定预算。</summary>
/// <param name="Original">已核对的奖励原件。</param>
/// <param name="Campaign">每日任务所属活动，签到和首次激活为空。</param>
public sealed record VerifiedGrowthReward(GrowthReward Original, CampaignApproval? Campaign);

/// <summary>按已验证的活动范围核算实际占用，冲突时不显示剩余额度。</summary>
/// <param name="Reserved">待审批金额。</param>
/// <param name="Issued">已批准金额。</param>
/// <param name="Conflicts">活动额度快照不一致的申请数。</param>
public sealed record CampaignSpend(long Reserved, long Issued, long Conflicts);

/// <summary>按当前租户和已授权的产品、计划读取活动用量。</summary>
public interface ICampaignSpendReader
{
    /// <summary>从积分申请的最新审批状态统计活动预算。</summary>
    /// <param name="productCode">受信产品。</param>
    /// <param name="programId">原活动计划。</param>
    /// <param name="campaign">冻结的活动与审批上限。</param>
    /// <param name="token">取消令牌。</param>
    /// <returns>原件维度的实际占用。</returns>
    Task<CampaignSpend> ReadAsync(string productCode, Guid programId, CampaignApproval campaign, CancellationToken token);
}

/// <summary>由奖励申请方提供的只读凭证查询。在积分事务开始前校验真实来源。</summary>
public interface IGrowthRewardSource
{
    /// <summary>按当前租户及增长任务标识验证完整快照。</summary>
    /// <param name="reward">待核实的申请。</param>
    /// <param name="token">取消令牌。</param>
    /// <returns>持久化凭证和消息一致时返回奖励依据，否则为空。</returns>
    Task<VerifiedGrowthReward?> VerifyAsync(GrowthReward reward, CancellationToken token);
}

/// <summary>当前计划及其受理状态。暂停期间保留个人日历和未决结果。</summary>
/// <param name="Id">当前计划标识。</param>
/// <param name="Accepting">计划和准入版本均允许新申请时为真。</param>
/// <param name="Version">计划当前版本，用于拒绝已清算计划的迟到写入。</param>
public sealed record CurrentPointsProgram(Guid Id, bool Accepting, int Version);

/// <summary>计划清算前，增长模块在自身事务中核对未决原件并停止接收旧版本写入。</summary>
public interface IGrowthSettlement
{
    /// <summary>只接收积分模块已核实的计划及其版本，重复调用不得降低已关闭版本。</summary>
    /// <param name="productCode">当前租户授权的产品编码。</param>
    /// <param name="programId">待清算或归档的原计划。</param>
    /// <param name="version">已核实的暂停或清算版本。</param>
    /// <param name="token">取消令牌。</param>
    /// <returns>没有未决奖励且旧版本已停止写入时返回真。</returns>
    Task<bool> TrySealAsync(string productCode, Guid programId, int version, CancellationToken token);
}

/// <summary>仅匹配真实申请时返回凭证，业务键冲突不透露他人的积分记录。</summary>
/// <param name="Conflict">已存在不同内容的申请或范围无效。</param>
/// <param name="Receipt">完整匹配的积分原单回执，未受理或冲突时为空。</param>
public sealed record GrowthLookup(bool Conflict, GrowthReceipt? Receipt);

/// <summary>限定增长原单的核查范围。历史计划只允许查证。</summary>
public enum RewardProgramScope
{
    /// <summary>当前激活或暂停的计划。</summary>
    Current,
    /// <summary>已清算或归档的原计划。</summary>
    Historical
}

/// <summary>向已获准的调用方提供计划范围及增长任务凭证核验，不暴露运营数据。</summary>
public interface IPointsProgramReader
{
    /// <summary>按当前租户查询计划和受理状态。</summary>
    /// <param name="productCode">来自准入契约的产品编码。</param>
    /// <param name="admissionVersion">已核实的授权版本。</param>
    /// <param name="token">取消令牌。</param>
    /// <returns>当前计划，未开通时为空。</returns>
    Task<CurrentPointsProgram?> GetCurrentAsync(string productCode, int admissionVersion, CancellationToken token);

    /// <summary>按当前租户和已授权产品确定原计划是否可核查。</summary>
    /// <param name="productCode">来自准入契约的产品编码。</param>
    /// <param name="programId">待核查原计划标识。</param>
    /// <param name="token">取消令牌。</param>
    /// <returns>草稿、不属于本产品或状态异常时为空。</returns>
    Task<RewardProgramScope?> GetRewardScopeAsync(string productCode, Guid programId, CancellationToken token);

    /// <summary>在增长事务外按原件查询当前处理结果，不创建或修改积分申请。</summary>
    /// <param name="reward">增长模块保存的原件。</param>
    /// <param name="token">取消令牌。</param>
    /// <returns>区分未受理、内容冲突和已受理的核验结果。</returns>
    Task<GrowthLookup> InspectAsync(GrowthReward reward, CancellationToken token);

    /// <summary>在回执落地前验证其对应的积分原单和真实状态。</summary>
    /// <param name="receipt">收到的增长任务回执。</param>
    /// <param name="token">取消令牌。</param>
    /// <returns>回执与积分凭证一致或为其有效历史状态时返回真。</returns>
    Task<bool> VerifyAsync(GrowthReceipt receipt, CancellationToken token);
}
