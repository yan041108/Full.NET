using Full.NET.Abstractions.Ids;
using Full.NET.Abstractions.Messaging;
using Full.NET.Abstractions.Results;
using Full.NET.Abstractions.Time;
using Full.NET.Modules.Growth.Persistence;
using Full.NET.Modules.Identity.Contracts;
using Full.NET.Modules.Points.Contracts;

namespace Full.NET.Modules.Growth.Features;

internal sealed record MergeCasePage(string ProductCode, string Status, MergeCaseRow[] Items, Guid? NextAfter);
internal sealed record CaseClaim(Guid RewardId, Guid ProgramId, int ActivityDate, string Status, string? PointsStatus, bool Aligned);
internal sealed record MergeCaseDetail(string ProductCode, MergeCaseRow Item, CaseClaim[] Claims, string Action);
internal sealed record MergeCaseCommand(string Action);

/// <summary>冲突工单只记录独立核查结论。未决原单仍由原有审批、回执和核查流程处理。</summary>
internal sealed class MergeCases(MergeCaseStore store, ActivationStore activations, ActivationIdentities identities,
    IProductParticipantDirectory directory, IPointsProgramReader points, ICommandTransaction transaction,
    IIdGenerator ids, IClock clock)
{
    private static Result<T> Changed<T>() => Result<T>.Failure(
        new("growth.cases.changed", "Refresh the merge case.", ErrorType.Conflict));
    private static Result<T> Invalid<T>() => Result<T>.Failure(
        new("growth.cases.invalid", "Invalid merge case request.", ErrorType.Validation));

    private Task<IReadOnlyList<ActivationRow>> HistoryAsync(string product, VerifiedParticipant group, CancellationToken token) =>
        activations.HistoryAsync(product, group.Current.UserId, group.Current.ParticipantId, token);

    /// <summary>每轮扫描重新检查，归并提交后即使进程中断也能补建。组锁与工单唯一键共同防止重放。</summary>
    internal async Task ObserveAsync(string product, VerifiedParticipant group, Func<bool> valid, CancellationToken token)
    {
        if (group.MergedFrom.Count == 0 || !await identities.MatchesAsync(product, group, token).ConfigureAwait(false))
            return;
        var rows = await HistoryAsync(product, group, token).ConfigureAwait(false);
        if (rows.Count < 2 || await store.ForSetAsync(product, rows, token).ConfigureAwait(false) is not null)
            return;
        await transaction.ExecuteAsync(async ct =>
        {
            if (!await identities.ReserveAsync(product, group, ct).ConfigureAwait(false))
                return false;
            var current = await HistoryAsync(product, group, ct).ConfigureAwait(false);
            if (current.Count < 2 || await store.ForSetAsync(product, current, ct).ConfigureAwait(false) is not null)
                return false;
            await store.CreateAsync(product, ids.NewId(), current, clock.UtcNow, ct).ConfigureAwait(false);
            if (!valid())
                throw new InvalidOperationException("growth.cases.proof_changed");
            return true;
        }, token).ConfigureAwait(false);
    }

    internal async Task<bool> RetainedAsync(string product, IReadOnlyList<ActivationRow> rows, CancellationToken token)
    {
        if (await store.ForSetAsync(product, rows, token).ConfigureAwait(false) is not { Status: "Retained" } item)
            return false;
        var originals = await activations.CaseItemsAsync(product, item.Id, token).ConfigureAwait(false);
        return SameSet(rows, originals);
    }

    private static bool SameSet(IReadOnlyList<ActivationRow> left, IReadOnlyList<ActivationRow> right) =>
        left.Count == right.Count && left.ToHashSet().SetEquals(right);

    internal async Task<Result<MergeCasePage>> ListAsync(ProductActor actor, string status, Guid? after, CancellationToken token)
    {
        if (status is not ("Open" or "Retained" or "Escalated" or "Superseded") || after == Guid.Empty)
            return Invalid<MergeCasePage>();
        var product = actor.Access.ProductCode;
        var rows = await store.ListAsync(product, status, after, token).ConfigureAwait(false);
        var items = rows.Take(20).ToArray();
        return actor.StillAdmitted() ? Result<MergeCasePage>.Success(new(product, status, items,
            rows.Count > 20 ? items[^1].Id : null)) : Changed<MergeCasePage>();
    }

    private VerifiedParticipant? IndependentGroup(string product, Guid reviewer, IReadOnlyList<ActivationRow> rows)
    {
        // 必须核对每个账号和参与者的原配对。被合并的账号、保留账号均不得核查自己的工单。
        foreach (var group in directory.Verified(product).Values)
        {
            if (group.MergedFrom.Count == 0)
                continue;
            var members = group.MergedFrom.Append(group.Current).ToHashSet();
            if (members.Any(x => x.UserId == reviewer))
                continue;
            if (rows.All(x => members.Contains(new(x.UserId, x.ParticipantId))))
                return group;
        }
        return null;
    }

    internal static string Decision(IReadOnlyList<CaseClaim> claims)
    {
        if (claims.Count < 2 || claims.Any(x => !x.Aligned || x.Status != x.PointsStatus
            || x.Status is not ("Approved" or "Rejected" or "NoBudget" or "Unavailable")))
            return "Wait";
        return claims.Count(x => x.Status == "Approved") > 1 ? "Escalate" : "Retain";
    }

    private async Task<CaseClaim[]> InspectAsync(IReadOnlyList<ActivationRow> rows, CancellationToken token)
    {
        var claims = new List<CaseClaim>();
        foreach (var row in rows)
        {
            var lookup = await points.InspectAsync(row.Reward(), token).ConfigureAwait(false);
            var state = new RewardState(row.Reward(), row.Status, row.GrantId, row.CreatedAtUtc);
            var aligned = RewardRecovery.Decide(state, lookup, null, clock.UtcNow) == "Aligned";
            claims.Add(new(row.Id, row.ProgramId, row.ActivityDate, row.Status, lookup.Receipt?.Status, aligned));
        }
        return claims.ToArray();
    }

    internal async Task<Result<MergeCaseDetail>> DetailAsync(ProductActor actor, Guid id, CancellationToken token)
    {
        var product = actor.Access.ProductCode;
        var item = await store.FindAsync(product, id, token).ConfigureAwait(false);
        if (item is null)
            return Changed<MergeCaseDetail>();
        var rows = await activations.CaseItemsAsync(product, id, token).ConfigureAwait(false);
        if (item.ClaimCount != rows.Count)
            return Changed<MergeCaseDetail>();
        var claims = await InspectAsync(rows, token).ConfigureAwait(false);
        var action = "Wait";
        if (item.Status == "Open" && IndependentGroup(product, actor.Binding.UserId, rows) is { } group
            && await identities.MatchesAsync(product, group, token).ConfigureAwait(false)
            && SameSet(rows, await HistoryAsync(product, group, token).ConfigureAwait(false)))
            action = Decision(claims);
        return actor.StillAdmitted() ? Result<MergeCaseDetail>.Success(new(product, item, claims, action))
            : Changed<MergeCaseDetail>();
    }

    internal async Task<Result<MergeCaseRow>> ReviewAsync(ProductActor actor, Guid id, MergeCaseCommand command, CancellationToken token)
    {
        if (command.Action is not ("Retain" or "Escalate") || id == Guid.Empty)
            return Invalid<MergeCaseRow>();
        var product = actor.Access.ProductCode;
        var reviewer = actor.Binding.UserId;
        var item = await store.FindAsync(product, id, token).ConfigureAwait(false);
        if (item is not { Status: "Open" })
            return Changed<MergeCaseRow>();
        var rows = await activations.CaseItemsAsync(product, id, token).ConfigureAwait(false);
        if (rows.Count != item.ClaimCount || IndependentGroup(product, reviewer, rows) is not { } group
            || !actor.StillAdmitted())
            return Changed<MergeCaseRow>();
        // 在增长事务外回查积分，只接受双方已对齐的不可逆终态，锁定后再次逐笔核对原单。
        var claims = await InspectAsync(rows, token).ConfigureAwait(false);
        if (Decision(claims) != command.Action)
            return Changed<MergeCaseRow>();
        return await transaction.ExecuteResultAsync<MergeCaseRow>(async ct =>
        {
            if (!await identities.ReserveAsync(product, group, ct).ConfigureAwait(false)
                || !SameSet(rows, await HistoryAsync(product, group, ct).ConfigureAwait(false)))
                return Changed<MergeCaseRow>();
            var now = clock.UtcNow;
            var status = command.Action == "Retain" ? "Retained" : "Escalated";
            if (await store.ReviewAsync(product, id, status, reviewer, now, ct).ConfigureAwait(false) != 1
                || !actor.StillAdmitted() || IndependentGroup(product, reviewer, rows) is not { } latest
                || latest.Current != group.Current || !latest.MergedFrom.SequenceEqual(group.MergedFrom))
                return Changed<MergeCaseRow>();
            return Result<MergeCaseRow>.Success(item with { Status = status, ReviewerId = reviewer, ReviewedAtUtc = now });
        }, token).ConfigureAwait(false);
    }
}
