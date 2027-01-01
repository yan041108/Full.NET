using Full.NET.Abstractions.Results;
using Full.NET.Modules.Points.Persistence;
using static Full.NET.Modules.Points.Persistence.PointsStore;

namespace Full.NET.Modules.Points.Features;

internal sealed partial class PointsService
{
    private Task<int> ItemCountAsync(Access owner, Guid hold, CancellationToken token) =>
        store.OneAsync<int>(ItemRefundSql.Terms, Parameters(owner.Product, ("Id", hold)), token);

    private sealed record ReturnedPart(AllocationRow Original, long Amount, bool Reversed);

    /// <summary>按原分摊次序将每件映射到固定积分区间。退件顺序不能改变其原批次及有效期。</summary>
    internal Task<Result<Receipt>> RefundItemAsync(Access owner, Redemption request, Guid deliveryId, int unitNumber,
        Guid refundEvidence, CancellationToken token) =>
        AtomicAsync<Receipt>(owner.StillAdmitted, async ct =>
        {
            if (request.Amount <= 0 || request.OrderId == Guid.Empty || deliveryId == Guid.Empty || refundEvidence == Guid.Empty
                || deliveryId == refundEvidence || request.OrderId == refundEvidence || unitNumber is < 1 or > 20)
                return Invalid();
            var hold = await FindHoldAsync(owner, request.OrderId, ct).ConfigureAwait(false);
            if (hold is null || !Matches(hold, owner, request))
                return Missing<Receipt>();
            var quantity = await ItemCountAsync(owner, hold.Id, ct).ConfigureAwait(false);
            var proof = await store.OneAsync<ProofRow>(RedemptionSql.Evidence,
                Parameters(owner.Product, ("HoldId", hold.Id), ("Kind", "Consumed")), ct).ConfigureAwait(false);
            if (unitNumber > quantity || hold.Amount % quantity != 0 || proof?.EvidenceId != deliveryId)
                return Conflict<Receipt>();
            var unitKey = Parameters(owner.Product, ("HoldId", hold.Id), ("UnitNo", unitNumber));
            var prior = await store.OneAsync<ItemRefundRow>(ItemRefundSql.Unit, unitKey, ct).ConfigureAwait(false);
            if (prior is not null)
                return prior.EvidenceId == refundEvidence ? Done(prior.Id, "Refunded") : Conflict<Receipt>();
            if (hold.Status != "Consumed")
                return Conflict<Receipt>();

            // 与消费、过期和冲正按原计划版本顺序竞争，任何分摊异常都会回滚本次退款。
            var plan = await ProgramAsync(owner, hold.ProgramId, ct).ConfigureAwait(false);
            if (plan is null || plan.TenantId != owner.TenantId || plan.Status == "Draft" || plan.AdmissionVersion > owner.Version)
                return Conflict<Receipt>();
            await SaveAsync(plan, ct).ConfigureAwait(false);
            if (await store.OneAsync<ItemRefundRow>(ItemRefundSql.Unit, unitKey, ct).ConfigureAwait(false) is { } winner)
                return winner.EvidenceId == refundEvidence ? Done(winner.Id, "Refunded") : Conflict<Receipt>();
            var account = await AccountAsync(owner, plan.Id, owner.Actor, ct).ConfigureAwait(false);
            if (account is null || account.IsBlocked != 0)
                return Conflict<Receipt>();

            var key = Parameters(owner.Product, ("HoldId", hold.Id), ("ProgramId", plan.Id), ("UserId", owner.Actor));
            var parts = await store.ListAsync<AllocationRow>(RedemptionSql.Allocations, key, ct).ConfigureAwait(false);
            var refunded = (await store.ListAsync<RefundedItemPart>(ItemRefundSql.Totals, key, ct).ConfigureAwait(false))
                .ToDictionary(x => x.BatchId, x => x.Amount);
            var debts = await store.ListAsync<DebtRow>(RecoverySql.Refund, key, ct).ConfigureAwait(false);
            IReadOnlyList<OffsetRow> offsets = debts.Count == 0
                ? [] : await store.ListAsync<OffsetRow>(RecoverySql.Offsets, key, ct).ConfigureAwait(false);
            var originalIds = parts.Select(x => x.BatchId).ToHashSet();
            if (originalIds.Count != parts.Count || refunded.Keys.Any(x => !originalIds.Contains(x))
                || debts.Select(x => x.BatchId).Distinct().Count() != debts.Count
                || debts.Any(x => x.Amount < 0 || !originalIds.Contains(x.BatchId)))
                return Conflict<Receipt>();

            var price = hold.Amount / quantity;
            long start = price * (unitNumber - 1), end = start + price, position = 0, restored = 0, expired = 0;
            var now = clock.UtcNow;
            var selected = new List<ReturnedPart>();
            var debtSlices = new List<DebtRow>();
            var offsetSlices = new List<OffsetRow>();
            foreach (var part in parts)
            {
                var already = refunded.GetValueOrDefault(part.BatchId);
                if (part.Amount <= 0 || part.Amount > hold.Amount - position || already < 0 || already > part.Amount || part.Remaining < 0)
                    return Conflict<Receipt>();
                var take = Math.Min(end, position + part.Amount) - Math.Max(start, position);
                position += part.Amount;
                if (take <= 0)
                    continue;
                if (take > part.Amount - already)
                    return Conflict<Receipt>();
                var debt = debts.SingleOrDefault(x => x.BatchId == part.BatchId);
                selected.Add(new(part, take, debt is not null));
                if (debt is null)
                {
                    if (part.ExpiresAtUtc > now)
                        restored += take;
                    else
                        expired += take;
                    continue;
                }
                var sameBatch = offsets.Where(x => x.BatchId == part.BatchId && x.ReversalId == debt.ReversalId).ToArray();
                if (debt.Amount > part.Amount - already || sameBatch.Sum(x => x.Amount) != part.Amount - already - debt.Amount)
                    return Conflict<Receipt>();

                // 已冲正的原批次不重新发放。优先清未偿余额，再返还已抵扣积分的各原有效期。
                var cleared = Math.Min(take, debt.Amount);
                debtSlices.Add(new() { BatchId = debt.BatchId, HoldId = hold.Id, ReversalId = debt.ReversalId, Amount = cleared });
                var left = take - cleared;
                foreach (var offset in sameBatch)
                {
                    if (left == 0)
                        break;
                    var amount = Math.Min(left, offset.Amount);
                    offsetSlices.Add(new()
                    {
                        BatchId = offset.BatchId, ReversalId = offset.ReversalId, OffsetBatchId = offset.OffsetBatchId,
                        ExpiresAtUtc = offset.ExpiresAtUtc, Amount = amount
                    });
                    left -= amount;
                }
                if (left != 0)
                    return Conflict<Receipt>();
            }
            if (position != hold.Amount || selected.Sum(x => x.Amount) != price)
                return Conflict<Receipt>();

            var id = ids.NewId();
            await store.WriteAsync(ItemRefundSql.Add, Parameters(owner.Product, ("Id", id), ("HoldId", hold.Id),
                ("UnitNo", unitNumber), ("EvidenceId", refundEvidence), ("CreatedAtUtc", now)), ct).ConfigureAwait(false);
            foreach (var part in selected)
            {
                await store.WriteAsync(ItemRefundSql.AddPart, Parameters(owner.Product, ("Id", ids.NewId()), ("RefundId", id),
                    ("HoldId", hold.Id), ("BatchId", part.Original.BatchId), ("Amount", part.Amount)), ct).ConfigureAwait(false);
                if (!part.Reversed && part.Original.ExpiresAtUtc > now)
                    await SetRemainingAsync(owner, plan.Id, part.Original.BatchId, part.Original.Remaining,
                        checked(part.Original.Remaining + part.Amount), ct).ConfigureAwait(false);
            }
            account = await PostAsync(account, id, null, "Refunded", restored, 0, ct, expired: expired).ConfigureAwait(false);
            if (debtSlices.Count > 0)
                await ClearAsync(account, id, debtSlices, offsetSlices, now, ct).ConfigureAwait(false);
            if (await store.OneAsync<long>(ItemRefundSql.Count, key, ct).ConfigureAwait(false) == quantity)
                await store.WriteAsync(RedemptionSql.Transition, Parameters(owner.Product, ("HoldId", hold.Id),
                    ("Status", "Consumed"), ("NextStatus", "Refunded")), ct).ConfigureAwait(false);
            return Done(id, "Refunded");
        }, token);
}
