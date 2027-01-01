using Full.NET.Modules.Points.Persistence;
using static Full.NET.Modules.Points.Persistence.PointsStore;

namespace Full.NET.Modules.Points.Features;

internal sealed partial class PointsService
{
    // 同一分摊的所有明细保留相同的冲正来源。后续奖励抵扣和退分分别补充批次、售后凭证。
    private sealed record Recovery(Guid BatchId, Guid HoldId, Guid ReversalId, long DebtDelta,
        Guid? OffsetBatchId = null, long OffsetDelta = 0, Guid? ProofId = null);

    private Task AppendRecoveryAsync(AccountRow account, Guid ledgerId, Recovery item, CancellationToken token) =>
        store.WriteAsync(RecoverySql.Insert, Parameters(account.ProductCode, ("Id", ledgerId),
            ("ProgramId", account.ProgramId), ("UserId", account.UserId), ("BatchId", item.BatchId),
            ("HoldId", item.HoldId), ("ReversalId", item.ReversalId), ("OffsetBatchId", item.OffsetBatchId),
            ("ProofId", item.ProofId), ("DebtDelta", item.DebtDelta), ("OffsetDelta", item.OffsetDelta)), token);

    // 整单冲正必须能逐分解释原发放额。冻结未决、尚有抵扣未返还、已冲正或已到期时均不推断差额。
    private async Task<(long Amount, IReadOnlyList<SpentRow> Parts)> ReversalBasisAsync(
        BatchRow batch, Guid requestId, CancellationToken token)
    {
        if (batch.ExpiresAtUtc <= clock.UtcNow || batch.Remaining < 0)
            return (0, []);
        var grant = await store.OneAsync<RequestRow>(PointsSql.RequestById, Parameters(batch.ProductCode,
            ("ProgramId", batch.ProgramId), ("Id", batch.GrantId)), token).ConfigureAwait(false);
        if (grant is null || grant.UserId != batch.UserId || grant.Status != "Approved" || !IsGrant(grant.OperationKind)
            || grant.Amount < batch.Remaining)
            return (0, []);
        var key = Parameters(batch.ProductCode, ("ProgramId", batch.ProgramId), ("UserId", batch.UserId),
            ("GrantId", batch.GrantId), ("RequestId", requestId));
        if (await store.OneAsync<long>(RecoverySql.Reversed, key, token).ConfigureAwait(false) != 0)
            return (0, []);
        var parts = await store.ListAsync<SpentRow>(RecoverySql.Consumed, Parameters(batch.ProductCode,
            ("ProgramId", batch.ProgramId), ("UserId", batch.UserId), ("BatchId", batch.Id)), token).ConfigureAwait(false);
        var left = grant.Amount - batch.Remaining;
        foreach (var part in parts)
        {
            if (part.Amount <= 0 || part.Amount > left)
                return (0, []);
            left -= part.Amount;
        }
        return left == 0 ? (grant.Amount, parts) : (0, []);
    }

    private async Task ReverseAsync(AccountRow account, BatchRow batch, IReadOnlyList<SpentRow> parts,
        Guid reversal, Guid actor, CancellationToken token)
    {
        account = await PostAsync(account, reversal, actor, "Reverse", -batch.Remaining, 0, token).ConfigureAwait(false);
        if (batch.Remaining != 0)
            await CloseAsync(batch, token).ConfigureAwait(false);
        foreach (var part in parts)
            account = await PostAsync(account, reversal, actor, "Debt", 0, 0, token,
                recovery: new(batch.Id, part.HoldId, reversal, part.Amount)).ConfigureAwait(false);
    }

    /// <summary>核准发放按冲正单、冻结单及批次稳定排序抵扣。预算按完整发放额核销。</summary>
    private async Task IssueAsync(AccountRow account, BatchRow batch, Guid? actor, CancellationToken token)
    {
        var rows = await store.ListAsync<DebtRow>(RecoverySql.Open, Parameters(account.ProductCode,
            ("ProgramId", account.ProgramId), ("UserId", account.UserId)), token).ConfigureAwait(false);
        var remaining = batch.Remaining;
        foreach (var row in rows)
        {
            var offset = Math.Min(remaining, row.Amount);
            account = await PostAsync(account, batch.GrantId, actor, "DebtOffset", -offset, 0, token,
                recovery: new(row.BatchId, row.HoldId, row.ReversalId, -offset, batch.Id, offset)).ConfigureAwait(false);
            remaining -= offset;
            if (remaining == 0)
                break;
        }
        await store.InsertAsync(batch with { Remaining = remaining }, token).ConfigureAwait(false);
    }

    /// <summary>原单整退时先清未收回的份额，再按抵扣来源逐笔返还。过期的来源只记过期，不获得新的有效期。</summary>
    private async Task ClearAsync(AccountRow account, Guid proof, IReadOnlyList<DebtRow> debts,
        IReadOnlyList<OffsetRow> offsets, DateTimeOffset now, CancellationToken token)
    {
        foreach (var debt in debts)
        {
            if (debt.Amount > 0)
                account = await PostAsync(account, proof, null, "DebtCleared", 0, 0, token,
                    recovery: new(debt.BatchId, debt.HoldId, debt.ReversalId, -debt.Amount, ProofId: proof)).ConfigureAwait(false);
            foreach (var offset in offsets.Where(x => x.BatchId == debt.BatchId && x.ReversalId == debt.ReversalId))
            {
                var valid = offset.ExpiresAtUtc > now;
                account = await PostAsync(account, proof, null, "OffsetReturned", valid ? offset.Amount : 0, 0, token,
                    expired: valid ? 0 : offset.Amount, recovery: new(debt.BatchId, debt.HoldId, debt.ReversalId, 0,
                        offset.OffsetBatchId, -offset.Amount, proof)).ConfigureAwait(false);
                // 同一抵扣来源可覆盖多份分摊，也可能同时是本次退分的普通批次。账户版本写入后逐次累加。
                if (valid)
                    await store.WriteAsync(RecoverySql.Restore, Parameters(account.ProductCode, ("ProgramId", account.ProgramId),
                        ("UserId", account.UserId), ("BatchId", offset.OffsetBatchId), ("Amount", offset.Amount),
                        ("NowUtc", now)), token).ConfigureAwait(false);
            }
        }
    }
}
