using Full.NET.Abstractions.Tenancy;
using Full.NET.Modules.Points.Contracts;

namespace Full.NET.Modules.Points.Features;

/// <summary>商城只能对原计划及原订单结算。不将超时、并发失败或准入失效误报为余额不足。</summary>
internal sealed class MallLedger(PointsService points, ICurrentTenant tenant) : IMallLedger, IMallItemLedger
{
    private Access Resolve(MallWallet owner)
    {
        if (owner.TenantId != tenant.Id || owner.UserId == Guid.Empty || !owner.StillAdmitted())
            throw new InvalidOperationException("points.mall.denied");
        return new(owner.TenantId, owner.ProductCode, owner.AdmissionVersion, owner.UserId, owner.StillAdmitted);
    }

    public async Task<string?> AvailableAsync(MallWallet owner, Guid programId, CancellationToken token)
    {
        if (owner.TenantId != tenant.Id || owner.UserId == Guid.Empty || !owner.StillAdmitted())
            return null;
        var access = new Access(owner.TenantId, owner.ProductCode, owner.AdmissionVersion, owner.UserId, owner.StillAdmitted);
        var result = await points.WalletAsync(access, null, token).ConfigureAwait(false);
        return result.IsSuccess && result.Value is { Blocked: false } wallet && wallet.ProgramId == programId
            ? wallet.Available : null;
    }

    public Task<string> InspectAsync(MallCharge charge, Guid evidenceId, Guid? refundId, CancellationToken token) =>
        points.InspectRedemptionAsync(Resolve(charge.Owner), new(charge.ProgramId, charge.OrderId, charge.Amount),
            evidenceId, refundId, token);

    public async Task<bool> FreezeAsync(MallCharge charge, CancellationToken token)
    {
        var result = await points.FreezeAsync(Resolve(charge.Owner), new(charge.ProgramId, charge.OrderId, charge.Amount),
            token, declineInactive: true).ConfigureAwait(false);
        return result switch
        {
            { IsSuccess: true, Value.Status: "Frozen" } => true,
            { IsSuccess: true, Value.Status: "Declined" } => false,
            _ => throw new InvalidOperationException("points.mall.freeze_retry")
        };
    }

    public async Task RefundAsync(MallCharge charge, Guid deliveryId, Guid revocationId, CancellationToken token)
    {
        var result = await points.SettleAsync(Resolve(charge.Owner), new(charge.ProgramId, charge.OrderId, charge.Amount),
            RedemptionDecision.Refund, revocationId, token, deliveryId).ConfigureAwait(false);
        if (result is not { IsSuccess: true, Value.Status: "Refunded" })
            throw new InvalidOperationException("points.mall.refund_retry");
    }

    public async Task CancelAsync(MallCharge charge, Guid evidenceId, CancellationToken token)
    {
        var result = await points.SettleAsync(Resolve(charge.Owner), new(charge.ProgramId, charge.OrderId, charge.Amount),
            RedemptionDecision.CancelPending, evidenceId, token).ConfigureAwait(false);
        if (result is not { IsSuccess: true, Value.Status: "Declined" or "Released" })
            throw new InvalidOperationException("points.mall.cancel_retry");
    }

    public async Task ConfirmAsync(MallCharge charge, Guid evidenceId, CancellationToken token)
    {
        var result = await points.SettleAsync(Resolve(charge.Owner), new(charge.ProgramId, charge.OrderId, charge.Amount),
            RedemptionDecision.Confirm, evidenceId, token).ConfigureAwait(false);
        if (!result.IsSuccess)
            throw new InvalidOperationException("points.mall.confirm_retry");
    }

    public async Task ConfirmAsync(MallCharge charge, Guid evidenceId, int quantity, CancellationToken token)
    {
        var result = await points.SettleAsync(Resolve(charge.Owner), new(charge.ProgramId, charge.OrderId, charge.Amount),
            RedemptionDecision.Confirm, evidenceId, token, physicalUnits: quantity).ConfigureAwait(false);
        if (result is not { IsSuccess: true, Value.Status: "Consumed" })
            throw new InvalidOperationException("points.mall.confirm_retry");
    }

    public async Task RefundUnitAsync(MallCharge charge, Guid evidenceId, int unitNumber, Guid refundEvidenceId, CancellationToken token)
    {
        var result = await points.RefundItemAsync(Resolve(charge.Owner), new(charge.ProgramId, charge.OrderId, charge.Amount),
            evidenceId, unitNumber, refundEvidenceId, token).ConfigureAwait(false);
        if (!result.IsSuccess)
            throw new InvalidOperationException("points.mall.item_refund_retry");
    }
}
