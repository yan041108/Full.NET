using System.Globalization;
using Full.NET.Abstractions.Ids;
using Full.NET.Abstractions.Messaging;
using Full.NET.Abstractions.Results;
using Full.NET.Abstractions.Time;
using Full.NET.Data.Abstractions;
using Full.NET.Messaging.Abstractions;
using Full.NET.Modules.Growth.Persistence;
using Full.NET.Modules.Points.Contracts;

namespace Full.NET.Modules.Growth.Features;

internal sealed record RewardEntry(Guid Id, int ActivityDate, string Amount, DateTimeOffset CreatedAtUtc);
internal sealed record RewardPage(Guid ProgramId, string Kind, string Status, RewardEntry[] Items, Guid? NextAfter, bool Historical);
internal sealed record RewardInspection(Guid ProgramId, string Kind, RewardEntry Reward, string Status,
    string? PointsStatus, Guid? GrantId, string Decision, int AttemptNo, bool Historical,
    RecoveryRecord[] History, int? NextBefore);
internal sealed record RecoveryCommand(Guid ProgramId, string Kind, string ExpectedStatus,
    string? ExpectedPointsStatus, int AttemptNo, string Action);
internal sealed record RecoveryResult(Guid RewardId, int AttemptNo, string Action, string Status);

/// <summary>原单核查只允许推进 Growth 状态或重投已保存的请求。任何路径都不能直写积分、重定价或替代发放审批。</summary>
internal sealed class RewardRecovery(RewardSource source, RecoveryStore store, IPointsProgramReader points,
    IClock clock, ICommandTransaction transaction, IOutboxWriter outbox, IIdGenerator ids)
{
    private static bool Kind(string kind) => kind is "Login" or "Workflow" or "Learning" or "Checkin" or "Activation";
    private static bool Status(string status) => status is "Submitted" or "Pending" or "Approved" or "Rejected" or "Unavailable" or "NoBudget";
    private static Result<T> Changed<T>() => Result<T>.Failure(
        new("growth.rewards.changed", "Refresh the reward inspection.", ErrorType.Conflict));
    private static Result<T> Invalid<T>() => Result<T>.Failure(
        new("growth.rewards.invalid", "Invalid reward query.", ErrorType.Validation));

    internal async Task<Result<RewardPage>> ListAsync(ProductActor actor, Guid programId, string kind, string status,
        Guid? after, CancellationToken token)
    {
        if (!Kind(kind) || !Status(status) || after == Guid.Empty)
            return Invalid<RewardPage>();
        var scope = await points.GetRewardScopeAsync(actor.Access.ProductCode, programId, token).ConfigureAwait(false);
        if (scope is null)
            return Invalid<RewardPage>();
        var rows = await store.ListAsync(actor.Access.ProductCode, programId, kind, status, after, token).ConfigureAwait(false);
        var items = rows.Take(30).Select(x => new RewardEntry(x.Id, x.ActivityDate,
            x.Amount.ToString(CultureInfo.InvariantCulture), x.CreatedAtUtc)).ToArray();
        return actor.StillAdmitted() ? Result<RewardPage>.Success(new(programId, kind, status, items,
            rows.Count > 30 ? items[^1].Id : null, scope == RewardProgramScope.Historical)) : Changed<RewardPage>();
    }

    internal static string Decide(RewardState row, GrowthLookup lookup, RecoveryStep? last, DateTimeOffset now)
    {
        if (lookup.Conflict || (row.Status == "Submitted") == row.GrantId.HasValue)
            return "Conflict";
        if (lookup.Receipt is { } receipt)
        {
            if (row.Transition(receipt) == ReceiptTransition.Apply)
                return "Sync";
            return row.Status == receipt.Status && row.GrantId == receipt.GrantId
                && row.Transition(receipt) == ReceiptTransition.Ignore ? "Aligned" : "Conflict";
        }
        if (row.Status != "Submitted")
            return "Conflict";
        // 给正常队列保留处理时间，防止连续点击制造重复消息。回执同步不等待冷却。
        return now < (last?.CreatedAtUtc ?? row.CreatedAtUtc).AddMinutes(5) ? "Waiting" : "Retry";
    }

    private async Task<RewardState?> OriginalAsync(ProductActor actor, Guid id, Guid programId, string kind, CancellationToken token)
    {
        if (id == Guid.Empty || !Kind(kind) || programId == Guid.Empty || !actor.StillAdmitted())
            return null;
        var row = await source.FindAsync(kind, actor.Access.ProductCode, id, token).ConfigureAwait(false);
        return row is not null && row.ProgramId == programId && row.Original.TenantId == actor.Access.TenantId
            && row.ProductCode == actor.Access.ProductCode ? row : null;
    }

    internal async Task<Result<RewardInspection>> InspectAsync(ProductActor actor, Guid id, Guid programId,
        string kind, CancellationToken token, int? beforeAttempt = null)
    {
        if (beforeAttempt is <= 0)
            return Invalid<RewardInspection>();
        var scope = await points.GetRewardScopeAsync(actor.Access.ProductCode, programId, token).ConfigureAwait(false);
        if (scope is null)
            return Changed<RewardInspection>();
        var row = await OriginalAsync(actor, id, programId, kind, token).ConfigureAwait(false);
        if (row is null)
            return Changed<RewardInspection>();
        var lookup = await points.InspectAsync(row.Original, token).ConfigureAwait(false);
        var records = await store.HistoryAsync(row.Original, beforeAttempt - 1 ?? int.MaxValue, token).ConfigureAwait(false);
        // 旧页只改变展示范围，冷却期与并发控制始终取最新处置。
        RecoveryStep? last = beforeAttempt.HasValue
            ? await store.LastAsync(row.Original, token).ConfigureAwait(false)
            : records.FirstOrDefault() is { } first
                ? new(first.AttemptNo, first.ActionCode, first.OperatorId, first.CreatedAtUtc) : null;
        var history = records.Take(20).ToArray();
        var historical = scope == RewardProgramScope.Historical;
        var decision = Decide(row, lookup, last, clock.UtcNow);
        if (historical && decision is "Retry" or "Sync" or "Waiting")
            decision = "Historical";
        var item = new RewardEntry(id, row.Original.ActivityDate, row.Amount.ToString(CultureInfo.InvariantCulture), row.CreatedAtUtc);
        return actor.StillAdmitted() ? Result<RewardInspection>.Success(new(programId, kind, item, row.Status,
            lookup.Receipt?.Status, lookup.Receipt?.GrantId, decision, last?.AttemptNo ?? 0, historical,
            history, records.Count > 20 ? history[^1].AttemptNo : null)) : Changed<RewardInspection>();
    }

    internal async Task<Result<RecoveryResult>> RecoverAsync(ProductActor actor, Guid id, RecoveryCommand command, CancellationToken token)
    {
        if (command.Action is not ("Retry" or "Sync") || command.AttemptNo is < 0 or int.MaxValue)
            return Invalid<RecoveryResult>();
        // 即使客户端伪造处置请求或沿用换版前的详情，也不能向历史计划重投或同步。
        if (await points.GetRewardScopeAsync(actor.Access.ProductCode, command.ProgramId, token).ConfigureAwait(false)
            != RewardProgramScope.Current)
            return Changed<RecoveryResult>();
        var row = await OriginalAsync(actor, id, command.ProgramId, command.Kind, token).ConfigureAwait(false);
        if (row is null || row.Status != command.ExpectedStatus)
            return Changed<RecoveryResult>();

        // 积分查询在本地事务之外。即使此时原消息同时到达，积分受理仍按同一原件唯一，回执只能向前推进。
        var lookup = await points.InspectAsync(row.Original, token).ConfigureAwait(false);
        if (lookup.Receipt?.Status != command.ExpectedPointsStatus)
            return Changed<RecoveryResult>();
        try
        {
            return await transaction.ExecuteResultAsync<RecoveryResult>(async ct =>
            {
                var current = await source.FindAsync(command.Kind, row.ProductCode, id, ct).ConfigureAwait(false);
                var last = await store.LastAsync(row.Original, ct).ConfigureAwait(false);
                var now = clock.UtcNow;
                if (current != row || !actor.StillAdmitted() || (last?.AttemptNo ?? 0) != command.AttemptNo
                    || Decide(row, lookup, last, now) != command.Action)
                    return Changed<RecoveryResult>();

                var step = new RecoveryStep(command.AttemptNo + 1, command.Action, actor.Binding.UserId, now);
                if (await store.RecordAsync(ids.NewId(), row, lookup.Receipt, step, ct).ConfigureAwait(false) != 1)
                    return Changed<RecoveryResult>();
                if (lookup.Receipt is { } receipt)
                {
                    if (await source.ApplyAsync(row, receipt, ct).ConfigureAwait(false) != 1)
                        return Changed<RecoveryResult>();
                }
                else
                {
                    await outbox.AddAsync(GrowthRewardEvents.Requested, 1, row.Original,
                        IntegrationEventMetadata.Create(id.ToString("D"), "fullnet.growth"), ct).ConfigureAwait(false);
                }
                return actor.StillAdmitted() ? Result<RecoveryResult>.Success(new(id, step.AttemptNo, command.Action,
                    lookup.Receipt?.Status ?? row.Status)) : Changed<RecoveryResult>();
            }, token).ConfigureAwait(false);
        }
        catch (DataCommandException ex) when (ex.Kind == DataCommandFailureKind.UniqueConstraint)
        {
            return Changed<RecoveryResult>();
        }
    }
}
