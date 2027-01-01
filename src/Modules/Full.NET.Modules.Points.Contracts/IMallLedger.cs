namespace Full.NET.Modules.Points.Contracts;

/// <summary>由商城核实的当前租户会员及产品，钱包查询与订单处理共用。</summary>
/// <param name="TenantId">可信租户标识。</param>
/// <param name="ProductCode">受信产品编码。</param>
/// <param name="UserId">订单本人。</param>
/// <param name="AdmissionVersion">产品准入版本。</param>
/// <param name="StillAdmitted">仅重读本地准入状态，不在积分事务里访问外部服务。</param>
public sealed record MallWallet(Guid TenantId, string ProductCode, Guid UserId, int AdmissionVersion, Func<bool> StillAdmitted);

/// <summary>从已落库的商城订单还原，不接受客户端提供结算依据。</summary>
/// <param name="Owner">订单钱包。</param>
/// <param name="ProgramId">原积分计划。</param>
/// <param name="OrderId">不可变订单标识。</param>
/// <param name="Amount">原单成交总积分。</param>
public sealed record MallCharge(MallWallet Owner, Guid ProgramId, Guid OrderId, long Amount);

/// <summary>商城与积分之间的独立事务边界。冲突与未知结果必须保持占用并按原键重试。</summary>
public interface IMallLedger
{
    /// <summary>查询原计划当前可用余额。</summary>
    /// <param name="owner">已核实的钱包本人。</param>
    /// <param name="programId">积分计划。</param>
    /// <param name="token">取消令牌。</param>
    /// <returns>十进制积分，钱包受限时为空。</returns>
    Task<string?> AvailableAsync(MallWallet owner, Guid programId, CancellationToken token);

    /// <summary>只读核对原单金额、账号与已落账凭证。查无记录不代表冻结或履约已失败。</summary>
    /// <param name="charge">原成交事实。</param>
    /// <param name="evidenceId">原交付或取消凭证。</param>
    /// <param name="refundId">适用时传入商城已持久化的独立撤销或申诉凭证。</param>
    /// <param name="token">取消令牌。</param>
    /// <returns>当前账本状态，查无原单返回 Missing，事实不符返回 Mismatch。</returns>
    Task<string> InspectAsync(MallCharge charge, Guid evidenceId, Guid? refundId, CancellationToken token);

    /// <summary>按原单冻结或恢复受理结论。</summary>
    /// <param name="charge">固定成交事实。</param>
    /// <param name="token">取消令牌。</param>
    /// <returns>仅确定拒绝时返回 false，其余失败抛出异常等待原键恢复。</returns>
    Task<bool> FreezeAsync(MallCharge charge, CancellationToken token);

    /// <summary>商城已排他登记取消。拒绝迟到的冻结，或按原批次释放已有冻结，结果未知时抛出异常。</summary>
    /// <param name="charge">原成交事实。</param>
    /// <param name="evidenceId">取消生效后不可再用于交付的订单凭证。</param>
    /// <param name="token">取消令牌。</param>
    Task CancelAsync(MallCharge charge, Guid evidenceId, CancellationToken token);

    /// <summary>已持久化数字权益或仓库履约承诺的订单按凭证确认，重复确认不再次扣分。</summary>
    /// <param name="charge">原成交事实。</param>
    /// <param name="evidenceId">可回查的权益或履约承诺凭证。</param>
    /// <param name="token">取消令牌。</param>
    Task ConfirmAsync(MallCharge charge, Guid evidenceId, CancellationToken token);

    /// <summary>已撤销的未读权益按原扣分单整笔退分，重复请求必须使用同一售后凭证。</summary>
    /// <param name="charge">原成交事实。</param>
    /// <param name="deliveryId">原扣分对应的交付凭证。</param>
    /// <param name="revocationId">独立的权益撤销凭证。</param>
    /// <param name="token">取消令牌。</param>
    Task RefundAsync(MallCharge charge, Guid deliveryId, Guid revocationId, CancellationToken token);
}
