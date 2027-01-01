namespace Full.NET.Modules.Points.Contracts;

/// <summary>实物整单扣分与按原件逐次退款。积分模块独占分摊、到期和冲正追偿的核算。</summary>
public interface IMallItemLedger
{
    /// <summary>确认整单扣分并固定件数。重复确认须具有相同交付凭证及件数。</summary>
    /// <param name="charge">原成交总额及钱包。</param>
    /// <param name="evidenceId">原仓库履约承诺。</param>
    /// <param name="quantity">等价实物成交件数。</param>
    /// <param name="token">取消令牌。</param>
    Task ConfirmAsync(MallCharge charge, Guid evidenceId, int quantity, CancellationToken token);

    /// <summary>按原分摊退一件。每件须有排他的已持久化售后凭证，重复调用须传同一个凭证。</summary>
    /// <param name="charge">原成交总额及钱包。</param>
    /// <param name="evidenceId">原扣分对应的承诺凭证。</param>
    /// <param name="unitNumber">自一开始的固定件序号。</param>
    /// <param name="refundEvidenceId">已确认拦截或质检收货的独立售后凭证。</param>
    /// <param name="token">取消令牌。</param>
    Task RefundUnitAsync(MallCharge charge, Guid evidenceId, int unitNumber, Guid refundEvidenceId, CancellationToken token);
}
