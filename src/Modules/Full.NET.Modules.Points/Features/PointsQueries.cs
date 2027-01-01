using Full.NET.Abstractions.Results;
using Full.NET.Modules.Points.Domain;
using Full.NET.Modules.Points.Persistence;
using static Full.NET.Modules.Points.Persistence.PointsStore;

namespace Full.NET.Modules.Points.Features;

internal sealed partial class PointsService
{
    /// <summary>旧计划只向有对应账户的本人可见，不返回预算、操作人或其他参与者。</summary>
    internal async Task<Result<HistoricalWallet[]>> HistoryAsync(Access access, int page, CancellationToken token)
    {
        if (page < 1 || page > int.MaxValue / 20)
            return Result<HistoricalWallet[]>.Failure(new("points.page.invalid", "Invalid page.", ErrorType.Validation));
        var rows = await store.ListAsync<ProgramRow>(store.UsesFetch ? PointsSql.HistorySqlServer : PointsSql.HistoryMySql,
            Parameters(access.Product, ("UserId", access.Actor), ("Skip", (page - 1) * 20)), token).ConfigureAwait(false);
        return Result<HistoricalWallet[]>.Success(rows.Select(x => new HistoricalWallet(x.Id, x.CreatedAtUtc)).ToArray());
    }

    internal async Task<Result<Wallet>> WalletAsync(Access access, Guid? program, CancellationToken token)
    {
        var plan = program is Guid id ? await ProgramAsync(access, id, token).ConfigureAwait(false)
            : await store.OneAsync<ProgramRow>(PointsSql.CurrentProgram,
                Parameters(access.Product, ("SlotId", access.TenantId)), token).ConfigureAwait(false);
        if (plan is null || plan.Status == "Draft")
            return Missing<Wallet>();
        var account = await AccountAsync(access, plan.Id, access.Actor, token).ConfigureAwait(false);
        if (account is null && program.HasValue)
            return Missing<Wallet>();
        // 过期扫描可以延迟，用户看到的可用额始终以有效批次为上限。
        var remaining = await store.OneAsync<long>(PointsSql.Balances, Parameters(access.Product, ("ProgramId", plan.Id),
            ("UserId", access.Actor), ("NowUtc", clock.UtcNow)), token).ConfigureAwait(false);
        var available = account is { IsBlocked: 0 } ? Math.Min(account.Available, remaining) : 0;
        var debt = await store.OneAsync<long>(RecoverySql.Total,
            Parameters(access.Product, ("ProgramId", plan.Id), ("UserId", access.Actor)), token).ConfigureAwait(false);
        return Result<Wallet>.Success(new(plan.Id, access.Product, Number(available), Number(account?.Pending ?? 0),
            account?.IsBlocked == 1, account?.Version ?? 0, Number(account?.Frozen ?? 0), Number(debt)));
    }

    private Task<IReadOnlyList<LedgerRow>> ReadEntriesAsync(string product, Guid program, Guid user, long after,
        CancellationToken token) => store.ListAsync<LedgerRow>(store.UsesFetch ? PointsSql.EntriesSqlServer : PointsSql.EntriesMySql,
            Parameters(product, ("ProgramId", program), ("UserId", user), ("After", after)), token);

    internal async Task<Result<WalletEntry[]>> EntriesAsync(Access access, Guid program, long after, CancellationToken token)
    {
        if (after < 0)
            return Result<WalletEntry[]>.Failure(new("points.cursor.invalid", "Invalid cursor.", ErrorType.Validation));
        var rows = await ReadEntriesAsync(access.Product, program, access.Actor, after, token).ConfigureAwait(false);
        return Result<WalletEntry[]>.Success(rows.Select(x => new WalletEntry(Number(x.SequenceNo), x.EntryKind,
            Number(x.AvailableDelta), Number(x.PendingDelta), x.CreatedAtUtc, Number(x.FrozenDelta), Number(x.ExpiredAmount), Number(x.DebtDelta))).ToArray());
    }

    internal async Task<Result<WalletBatch[]>> BatchesAsync(Access access, Guid program, CancellationToken token)
    {
        var rows = await store.ListAsync<BatchRow>(store.UsesFetch ? PointsSql.BatchesSqlServer : PointsSql.BatchesMySql,
            Parameters(access.Product, ("ProgramId", program), ("UserId", access.Actor), ("NowUtc", clock.UtcNow)), token).ConfigureAwait(false);
        return Result<WalletBatch[]>.Success(rows.Select(x => new WalletBatch(x.Id, Number(x.Remaining), x.ExpiresAtUtc)).ToArray());
    }

    /// <summary>快照与账本不符时通过版本条件冻结该钱包。不能把并发发分误判为差异。</summary>
    internal Task<Result<CheckResult>> CheckAsync(Access access, Guid program, Guid user, CancellationToken token) =>
        AtomicAsync<CheckResult>(access.StillAdmitted, async ct =>
        {
            var plan = await ProgramAsync(access, program, ct).ConfigureAwait(false);
            var account = await AccountAsync(access, program, user, ct).ConfigureAwait(false);
            if (account is null || plan is null)
                return Missing<CheckResult>();
            var (result, _) = await ReplayAsync(account, plan, ct).ConfigureAwait(false);
            if (!result.Balanced || !result.BudgetBalanced)
            {
                await SaveAsync(result.BudgetBalanced || plan.Status != "Active" ? plan : plan with { Status = "Paused" }, ct).ConfigureAwait(false);
                await SaveAsync(account with { IsBlocked = 1 }, ct).ConfigureAwait(false);
            }
            return Result<CheckResult>.Success(result);
        }, token);

    private async Task<(CheckResult Result, WalletReplay Replay)> ReplayAsync(AccountRow account, ProgramRow plan, CancellationToken token)
    {
        var replay = new WalletReplay();
        var valid = true;
        while (valid)
        {
            var rows = await ReadEntriesAsync(account.ProductCode, plan.Id, account.UserId, replay.Sequence, token).ConfigureAwait(false);
            valid = rows.All(x => x.AccountId == account.Id && replay.Append(x));
            if (rows.Count < 100)
                break;
        }
        var key = Parameters(account.ProductCode, ("ProgramId", plan.Id), ("UserId", account.UserId));
        var batches = await store.OneAsync<long>(PointsSql.BatchTotal, key, token).ConfigureAwait(false);
        var frozen = await store.OneAsync<long>(RedemptionSql.FrozenTotal, key, token).ConfigureAwait(false);
        var invalid = await store.OneAsync<long>(RedemptionSql.InvalidHolds, key, token).ConfigureAwait(false);
        var pending = await store.OneAsync<long>(PointsSql.PendingTotal, key, token).ConfigureAwait(false);
        var issued = await store.OneAsync<long>(PointsSql.BudgetTotal,
            Parameters(account.ProductCode, ("ProgramId", plan.Id), ("Status", "Approved")), token).ConfigureAwait(false);
        var reserved = await store.OneAsync<long>(PointsSql.BudgetTotal,
            Parameters(account.ProductCode, ("ProgramId", plan.Id), ("Status", "Pending")), token).ConfigureAwait(false);
        var referralReserved = await store.OneAsync<long>(ReferralBudgetSql.Reserved,
            Parameters(account.ProductCode, ("ProgramId", plan.Id)), token).ConfigureAwait(false);
        bool budget = issued == plan.Issued && reserved >= 0 && reserved <= plan.Reserved
            && referralReserved >= 0 && referralReserved == plan.Reserved - reserved
            && plan.Reserved <= plan.BudgetLimit && issued <= plan.BudgetLimit - plan.Reserved;
        var debt = await store.OneAsync<long>(RecoverySql.Total, key, token).ConfigureAwait(false);
        var invalidDebt = await store.OneAsync<long>(RecoverySql.Invalid, key, token).ConfigureAwait(false);
        bool consistent = valid && invalid == 0 && replay.Frozen == frozen && replay.Available == batches
            && replay.Pending == pending && replay.Debt == debt && invalidDebt == 0;
        bool balanced = consistent && account.Frozen == replay.Frozen && account.SequenceNo == replay.Sequence
            && account.Available == replay.Available && account.Pending == replay.Pending;
        return (new(balanced, budget, consistent && budget && (!balanced || account.IsBlocked == 1), Number(replay.Sequence)), replay);
    }

    /// <summary>每个批次独立提交。多实例重复领取时，只有成功关闭原批次的事务能保留扣减。</summary>
    internal async Task<int> ExpireAsync(string product, Func<bool> admitted, CancellationToken token)
    {
        var now = clock.UtcNow;
        var rows = await store.ListAsync<BatchRow>(store.UsesFetch ? PointsSql.DueSqlServer : PointsSql.DueMySql,
            Parameters(product, ("NowUtc", now)), token).ConfigureAwait(false);
        int count = 0;
        foreach (var batch in rows)
        {
            if (!admitted()) break;
            var result = await AtomicAsync<Receipt>(admitted, async ct =>
            {
                var account = await store.OneAsync<AccountRow>(PointsSql.Account,
                    Parameters(product, ("ProgramId", batch.ProgramId), ("UserId", batch.UserId)), ct).ConfigureAwait(false);
                if (account is null || account.IsBlocked != 0)
                    return Conflict<Receipt>();
                await PostAsync(account, batch.Id, null, "Expire", -batch.Remaining, 0, ct, expired: batch.Remaining).ConfigureAwait(false);
                await CloseAsync(batch, ct).ConfigureAwait(false);
                return Done(batch.Id, "Expired");
            }, token).ConfigureAwait(false);
            if (result.IsSuccess)
                count++;
        }
        return count;
    }
}
