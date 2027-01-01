using Full.NET.Abstractions.Results;
using Full.NET.Modules.Points.Persistence;
using static Full.NET.Modules.Points.Persistence.PointsStore;

namespace Full.NET.Modules.Points.Features;

/// <summary>来自受信订单的不可变原件。受益人为准入上下文中的钱包本人，不能由客户端提交。</summary>
internal sealed record Redemption(Guid ProgramId, Guid OrderId, long Amount);
internal enum RedemptionDecision { Confirm, Release, Refund, CancelPending }

internal sealed partial class PointsService
{
    private Task<HoldRow?> FindHoldAsync(Access owner, Guid order, CancellationToken token) =>
        store.OneAsync<HoldRow>(RedemptionSql.Find, Parameters(owner.Product, ("OrderId", order)), token);

    private static bool Matches(HoldRow row, Access owner, Redemption request) =>
        row.TenantId == owner.TenantId && row.UserId == owner.Actor && row.ProgramId == request.ProgramId
        && row.OrderId == request.OrderId && row.ProductCode == owner.Product && row.Amount == request.Amount;

    /// <summary>查单只返回原钱包的当前结论。未找到不等同于已释放或确定未扣款。</summary>
    internal async Task<Result<Receipt>> RedemptionAsync(Access owner, Guid order, CancellationToken token)
    {
        var row = await FindHoldAsync(owner, order, token).ConfigureAwait(false);
        return row is not null && row.TenantId == owner.TenantId && row.ProductCode == owner.Product
            && row.UserId == owner.Actor && owner.StillAdmitted() ? Done(row.Id, row.Status) : Missing<Receipt>();
    }

    /// <summary>仅核对已持久化的原单与凭证，不向商城暴露钱包标识、流水或分摊。</summary>
    internal async Task<string> InspectRedemptionAsync(Access owner, Redemption request, Guid evidenceId,
        Guid? refundId, CancellationToken token)
    {
        var row = await FindHoldAsync(owner, request.OrderId, token).ConfigureAwait(false);
        if (row is null)
            return "Missing";
        if (!Matches(row, owner, request) || evidenceId == Guid.Empty)
            return "Mismatch";
        async Task<bool> HasProofAsync(string kind, Guid expected)
        {
            var proof = await store.OneAsync<ProofRow>(RedemptionSql.Evidence,
                Parameters(owner.Product, ("HoldId", row.Id), ("Kind", kind)), token).ConfigureAwait(false);
            return proof?.EvidenceId == expected;
        }
        if (row.Status is "Consumed" or "Refunded" && !await HasProofAsync("Consumed", evidenceId).ConfigureAwait(false))
            return "Mismatch";
        if (row.Status == "Released" && !await HasProofAsync("Released", evidenceId).ConfigureAwait(false))
            return "Mismatch";
        if (row.Status == "Refunded" && (refundId is not { } refund || refund == Guid.Empty
            || !await HasProofAsync("Refunded", refund).ConfigureAwait(false)))
            return "Mismatch";
        return owner.StillAdmitted() ? row.Status : "Mismatch";
    }

    /// <summary>原单只受理一次。余额不足也要固化拒绝结论，防止后续入账让延迟重投重新生效。</summary>
    internal Task<Result<Receipt>> FreezeAsync(Access owner, Redemption request, CancellationToken token, bool declineInactive = false) =>
        AtomicAsync<Receipt>(owner.StillAdmitted, async ct =>
        {
            if (request.OrderId == Guid.Empty || request.ProgramId == Guid.Empty || request.Amount <= 0 || owner.Actor == Guid.Empty)
                return Invalid();
            var prior = await FindHoldAsync(owner, request.OrderId, ct).ConfigureAwait(false);
            if (prior is not null)
                return Matches(prior, owner, request)
                    ? Done(prior.Id, prior.Status == "Declined" ? "Declined" : "Frozen") : Conflict<Receipt>();
            var plan = await ProgramAsync(owner, request.ProgramId, ct).ConfigureAwait(false);
            if (plan is null || plan.TenantId != owner.TenantId || plan.AdmissionVersion != owner.Version
                || (plan.Status != "Active" && !declineInactive))
                return Conflict<Receipt>();
            // 先计划后账户。冻结只依赖状态和准入版本，其他账户推进计划版本无需让本单失败。
            // 条件写仍持有计划行直到提交，暂停、切换或重新准入后不得沿用已失效的判断。
            await store.WriteAsync(RedemptionSql.ClaimFreeze, Parameters(owner.Product, ("ProgramId", plan.Id),
                ("ExpectedStatus", plan.Status), ("AdmissionVersion", owner.Version)), ct).ConfigureAwait(false);
            var account = await AccountAsync(owner, plan.Id, owner.Actor, ct).ConfigureAwait(false);
            if (account is { IsBlocked: not 0 })
                return Conflict<Receipt>();
            var now = clock.UtcNow;
            var key = Parameters(owner.Product, ("ProgramId", plan.Id), ("UserId", owner.Actor), ("NowUtc", now));
            var enough = plan.Status == "Active" && account is not null && account.Available >= request.Amount
                && await store.OneAsync<long>(PointsSql.Balances, key, ct).ConfigureAwait(false) >= request.Amount;
            var hold = ids.NewId();
            var status = enough ? "Frozen" : "Declined";
            await store.WriteAsync(RedemptionSql.Insert, Parameters(owner.Product, ("Id", hold), ("ProgramId", plan.Id),
                ("UserId", owner.Actor), ("OrderId", request.OrderId), ("Amount", request.Amount), ("Status", status),
                ("CreatedAtUtc", now)), ct).ConfigureAwait(false);
            if (!enough)
                return Done(hold, status);
            await PostAsync(account!, hold, null, "Freeze", -request.Amount, 0, ct, request.Amount).ConfigureAwait(false);
            var left = request.Amount;
            // 每页扣完的批次不再满足查询条件，不使用偏移量跳过下一页。
            while (left > 0)
            {
                var rows = await store.ListAsync<BatchRow>(store.UsesFetch ? RedemptionSql.EligibleFetch : RedemptionSql.EligibleLimit,
                    key, ct).ConfigureAwait(false);
                if (rows.Count == 0)
                    return Conflict<Receipt>();
                foreach (var batch in rows)
                {
                    var take = Math.Min(left, batch.Remaining);
                    await SetRemainingAsync(owner, plan.Id, batch.Id, batch.Remaining, batch.Remaining - take, ct).ConfigureAwait(false);
                    await store.WriteAsync(RedemptionSql.Allocate, Parameters(owner.Product, ("Id", ids.NewId()),
                        ("HoldId", hold), ("BatchId", batch.Id), ("Amount", take)), ct).ConfigureAwait(false);
                    left -= take;
                    if (left == 0)
                        break;
                }
            }
            return Done(hold, status);
        }, token);

    private Task SetRemainingAsync(Access owner, Guid program, Guid batch, long remaining, long next, CancellationToken token) =>
        store.WriteAsync(RedemptionSql.UpdateBatch, Parameters(owner.Product, ("ProgramId", program), ("UserId", owner.Actor),
            ("BatchId", batch), ("Remaining", remaining), ("NextAmount", next)), token);

    // 只有商城已排除交付的原单才允许提前关闭。与冻结争用同一个订单唯一键，
    // 若并发冻结先提交，当前事务回滚，下一次投递按已有分摊解冻。
    private async Task<Result<Receipt>> CloseBeforeFreezeAsync(Access owner, Redemption request, CancellationToken token)
    {
        if (request.OrderId == Guid.Empty || request.ProgramId == Guid.Empty || request.Amount <= 0 || owner.Actor == Guid.Empty)
            return Invalid();
        var plan = await ProgramAsync(owner, request.ProgramId, token).ConfigureAwait(false);
        if (plan is null || plan.TenantId != owner.TenantId || plan.Status == "Draft" || plan.AdmissionVersion != owner.Version)
            return Conflict<Receipt>();
        var id = ids.NewId();
        await store.WriteAsync(RedemptionSql.Insert, Parameters(owner.Product, ("Id", id), ("ProgramId", plan.Id),
            ("UserId", owner.Actor), ("OrderId", request.OrderId), ("Amount", request.Amount), ("Status", "Declined"),
            ("CreatedAtUtc", clock.UtcNow)), token).ConfigureAwait(false);
        return Done(id, "Declined");
    }

    /// <summary>确认或释放整单。实物确认时固化件数，之后只能按原件逐笔退分。</summary>
    internal Task<Result<Receipt>> SettleAsync(Access owner, Redemption request, RedemptionDecision decision,
        Guid evidence, CancellationToken token, Guid? deliveryId = null, int? physicalUnits = null) =>
        AtomicAsync<Receipt>(owner.StillAdmitted, async ct =>
        {
            if (evidence == Guid.Empty || evidence == request.OrderId)
                return Invalid();
            if (physicalUnits is { } quantity && (decision != RedemptionDecision.Confirm || quantity is < 1 or > 20
                || request.Amount % quantity != 0))
                return Invalid();
            var next = decision switch
            {
                RedemptionDecision.Confirm => "Consumed",
                RedemptionDecision.Release or RedemptionDecision.CancelPending => "Released",
                RedemptionDecision.Refund => "Refunded",
                _ => null
            };
            if (next is null)
                return Invalid();
            var hold = await FindHoldAsync(owner, request.OrderId, ct).ConfigureAwait(false);
            if (hold is null && decision == RedemptionDecision.CancelPending)
                return await CloseBeforeFreezeAsync(owner, request, ct).ConfigureAwait(false);
            if (hold is null || !Matches(hold, owner, request))
                return Missing<Receipt>();
            if (decision == RedemptionDecision.CancelPending && hold.Status == "Declined")
                return Done(hold.Id, hold.Status);
            // 商城退分须核对原扣分凭证，即使是退分回执丢失后的重投也不能换单。
            if (decision == RedemptionDecision.Refund)
            {
                if (await ItemCountAsync(owner, hold.Id, ct).ConfigureAwait(false) != 0)
                    return Conflict<Receipt>();
                if (deliveryId is not { } delivery || delivery == Guid.Empty || delivery == evidence)
                    return Invalid();
                var consumed = await store.OneAsync<ProofRow>(RedemptionSql.Evidence,
                    Parameters(owner.Product, ("HoldId", hold.Id), ("Kind", "Consumed")), ct).ConfigureAwait(false);
                if (consumed?.EvidenceId != delivery)
                    return Conflict<Receipt>();
            }
            var proof = await store.OneAsync<ProofRow>(RedemptionSql.Evidence,
                Parameters(owner.Product, ("HoldId", hold.Id), ("Kind", next)), ct).ConfigureAwait(false);
            if (proof is not null)
                return proof.EvidenceId == evidence && (decision != RedemptionDecision.Confirm
                    || await ItemCountAsync(owner, hold.Id, ct).ConfigureAwait(false) == (physicalUnits ?? 0))
                    ? Done(hold.Id, next) : Conflict<Receipt>();
            var refund = decision == RedemptionDecision.Refund;
            if (hold.Status != (refund ? "Consumed" : "Frozen"))
                return Conflict<Receipt>();
            var plan = await ProgramAsync(owner, hold.ProgramId, ct).ConfigureAwait(false);
            if (plan is null || plan.TenantId != owner.TenantId || plan.Status == "Draft" || plan.AdmissionVersion > owner.Version)
                return Conflict<Receipt>();
            await SaveAsync(plan, ct).ConfigureAwait(false);
            var account = await AccountAsync(owner, plan.Id, owner.Actor, ct).ConfigureAwait(false);
            if (account is null || account.IsBlocked != 0 || (!refund && account.Frozen < hold.Amount))
                return Conflict<Receipt>();
            var now = clock.UtcNow;
            var parts = await store.ListAsync<AllocationRow>(RedemptionSql.Allocations, Parameters(owner.Product,
                ("HoldId", hold.Id), ("ProgramId", plan.Id), ("UserId", owner.Actor)), ct).ConfigureAwait(false);
            var key = Parameters(owner.Product, ("ProgramId", plan.Id), ("UserId", owner.Actor), ("HoldId", hold.Id));
            IReadOnlyList<DebtRow> debts = refund
                ? await store.ListAsync<DebtRow>(RecoverySql.Refund, key, ct).ConfigureAwait(false) : [];
            IReadOnlyList<OffsetRow> offsets = debts.Count > 0
                ? await store.ListAsync<OffsetRow>(RecoverySql.Offsets, key, ct).ConfigureAwait(false) : [];
            var reversed = debts.Select(x => x.BatchId).ToHashSet();
            if (reversed.Count != debts.Count || debts.Any(x => x.Amount < 0 || !parts.Any(p => p.BatchId == x.BatchId)))
                return Conflict<Receipt>();
            long left = hold.Amount, restore = 0, expired = 0;
            foreach (var part in parts)
            {
                if (part.Amount <= 0 || part.Amount > left || part.Remaining < 0)
                    return Conflict<Receipt>();
                left -= part.Amount;
                if (decision == RedemptionDecision.Confirm)
                    continue;
                if (reversed.Contains(part.BatchId))
                {
                    var debt = debts.Single(x => x.BatchId == part.BatchId);
                    var withheld = offsets.Where(x => x.BatchId == part.BatchId && x.ReversalId == debt.ReversalId).Sum(x => x.Amount);
                    if (debt.Amount > part.Amount || withheld != part.Amount - debt.Amount)
                        return Conflict<Receipt>();
                    continue;
                }
                if (part.ExpiresAtUtc <= now)
                    expired += part.Amount;
                else
                    restore += part.Amount;
            }
            if (left != 0)
                return Conflict<Receipt>();
            var proofId = ids.NewId();
            await store.WriteAsync(RedemptionSql.Transition, Parameters(owner.Product,
                ("HoldId", hold.Id), ("Status", hold.Status), ("NextStatus", next)), ct).ConfigureAwait(false);
            await store.WriteAsync(RedemptionSql.Proof, Parameters(owner.Product, ("Id", proofId), ("HoldId", hold.Id),
                ("EvidenceId", evidence), ("Kind", next), ("CreatedAtUtc", now)), ct).ConfigureAwait(false);
            if (physicalUnits.HasValue)
                await store.WriteAsync(ItemRefundSql.AddTerms, Parameters(owner.Product, ("Id", hold.Id),
                    ("Quantity", physicalUnits.Value)), ct).ConfigureAwait(false);
            account = await PostAsync(account, proofId, null, next, restore, 0, ct, refund ? 0 : -hold.Amount, expired).ConfigureAwait(false);
            if (restore > 0)
                foreach (var part in parts)
                    if (part.ExpiresAtUtc > now && !reversed.Contains(part.BatchId))
                        await SetRemainingAsync(owner, plan.Id, part.BatchId, part.Remaining, checked(part.Remaining + part.Amount), ct)
                            .ConfigureAwait(false);
            if (debts.Count != 0)
                await ClearAsync(account, proofId, debts, offsets, now, ct).ConfigureAwait(false);
            return Done(hold.Id, next);
        }, token);
}
