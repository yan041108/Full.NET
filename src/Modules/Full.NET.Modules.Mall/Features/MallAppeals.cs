using Full.NET.Abstractions.Results;
using Full.NET.Messaging.Abstractions;
using Full.NET.Modules.Mall.Persistence;
using Full.NET.Modules.Points.Contracts;
using static Full.NET.Modules.Mall.Persistence.MallStore;

namespace Full.NET.Modules.Mall.Features;

internal sealed record AppealInput(string Reason);
internal sealed record AppealDecision(string Outcome, string Note);
internal sealed record Appeal(Guid Id, Guid OrderId, string Title, string Price, string Reason,
    DateTimeOffset CreatedAtUtc, string Status, string ReviewNote);

internal sealed partial class MallService
{
    private static Appeal Project(AppealRow row) => new(row.Id, row.OrderId, row.Title, Number(row.Price),
        row.Reason, row.CreatedAtUtc, row.Status, row.ReviewNote ?? string.Empty);

    private Task<AppealRow?> MineAsync(MallWallet owner, Guid order, CancellationToken token) =>
        store.OneAsync<AppealRow>(AppealSql.Mine, Args(owner.ProductCode, ("UserId", owner.UserId), ("OrderId", order)), token);

    internal async Task<Result<Appeal>> GetAppealAsync(MallWallet owner, Guid order, CancellationToken token)
    {
        var row = await MineAsync(owner, order, token).ConfigureAwait(false);
        return row is null || !owner.StillAdmitted() ? Missing<Appeal>() : Result<Appeal>.Success(Project(row));
    }

    /// <summary>仅允许本人就已经打开的订单申请一次。审核期间保留阅读权，原订单号是重试键。</summary>
    internal async Task<Result<Appeal>> SubmitAppealAsync(MallWallet owner, Guid order, AppealInput input, CancellationToken token)
    {
        if (order == Guid.Empty || !Text(input.Reason, 240))
            return Bad<Appeal>();
        Result<Appeal> Replay(AppealRow prior) => prior.Reason == input.Reason && owner.StillAdmitted()
            ? Result<Appeal>.Success(Project(prior)) : Conflict<Appeal>();
        var result = await WriteAsync<Appeal>(owner, async ct =>
        {
            if (await MineAsync(owner, order, ct).ConfigureAwait(false) is { } existing)
                return Replay(existing);
            var row = await store.OrderAsync(owner.ProductCode, order, ct).ConfigureAwait(false);
            if (row is null || row.TenantId != owner.TenantId || row.ProductCode != owner.ProductCode || row.UserId != owner.UserId)
                return Missing<Appeal>();
            if (row.Status != "Completed" || row.AdmissionVersion != owner.AdmissionVersion)
                return Conflict<Appeal>();
            await store.WriteAsync(MallSql.Advance, Args(row.ProductCode, ("Id", order), ("UserId", row.UserId),
                ("SlotId", row.UserId), ("Status", row.Status), ("NextStatus", "Appealed")), ct).ConfigureAwait(false);
            var id = ids.NewId();
            await store.WriteAsync(AppealSql.Create, Args(row.ProductCode, ("Id", id), ("UserId", row.UserId),
                ("OrderId", order), ("Reason", input.Reason), ("CreatedAtUtc", clock.UtcNow)), ct).ConfigureAwait(false);
            return await GetAppealAsync(owner, order, ct).ConfigureAwait(false);
        }, token).ConfigureAwait(false);
        return !result.IsSuccess && await MineAsync(owner, order, token).ConfigureAwait(false) is { } winner
            ? Replay(winner) : result;
    }

    internal async Task<Result<Appeal[]>> ListAppealsAsync(MallWallet staff, int page, CancellationToken token)
    {
        if (page is < 1 or > 100000000)
            return Bad<Appeal[]>();
        var rows = await store.ListAsync<AppealRow>(store.Fetch ? AppealSql.Fetch : AppealSql.Limit,
            Args(staff.ProductCode, ("Skip", (page - 1) * 20)), token).ConfigureAwait(false);
        return staff.StillAdmitted() ? Result<Appeal[]>.Success(rows.Select(Project).ToArray()) : Missing<Appeal[]>();
    }

    /// <summary>只接受独立裁决。撤销阅读、记录裁决和唤醒原单必须原子提交，积分侧再按原计划退分。</summary>
    internal async Task<Result<Appeal>> ReviewAppealAsync(MallWallet staff, Guid id, AppealDecision input, CancellationToken token)
    {
        if (id == Guid.Empty || input.Outcome is not ("Approve" or "Reject") || !Text(input.Note, 240))
            return Bad<Appeal>();
        Task<AppealRow?> FindAsync(CancellationToken ct) =>
            store.OneAsync<AppealRow>(AppealSql.ById, Args(staff.ProductCode, ("Id", id)), ct);
        bool Matches(AppealRow row) => row.ReviewerId == staff.UserId && row.Outcome == input.Outcome
            && row.ReviewNote == input.Note && row.UserId != staff.UserId && staff.StillAdmitted();
        if (!staff.StillAdmitted())
            return Missing<Appeal>();
        // 先以申诉主键竞争裁决权。并发请求不再持有申诉读锁等待订单写锁，避免与裁决方相互等待。
        var result = await WriteAsync<Appeal>(staff, async ct =>
        {
            await store.WriteAsync(AppealSql.Review, Args(staff.ProductCode, ("Id", id),
                ("ReviewerId", staff.UserId), ("Outcome", input.Outcome), ("ReviewNote", input.Note),
                ("ReviewedAtUtc", clock.UtcNow)), ct).ConfigureAwait(false);
            var row = await FindAsync(ct).ConfigureAwait(false);
            if (row is null || !Matches(row) || row.Status != "Appealed" || row.AdmissionVersion != staff.AdmissionVersion)
                return Conflict<Appeal>();
            var approved = input.Outcome == "Approve";
            var next = approved ? "AppealRefunding" : "AppealDenied";
            await store.WriteAsync(MallSql.Advance, Args(staff.ProductCode, ("Id", row.OrderId), ("UserId", row.UserId),
                ("SlotId", row.UserId), ("Status", row.Status), ("NextStatus", next)), ct).ConfigureAwait(false);
            if (approved)
                await outbox.AddAsync(OrderRequested.Type, 1, new OrderRequested(staff.TenantId, staff.ProductCode, row.OrderId),
                    IntegrationEventMetadata.Create(row.OrderId.ToString("D"), "fullnet.mall"), ct).ConfigureAwait(false);
            return Result<Appeal>.Success(Project(row with { Status = next }));
        }, token).ConfigureAwait(false);
        if (result.IsSuccess)
            return result;
        // 条件更新未命中时，事务已经结束，此时再区分自审、重复请求和冲突。
        var winner = await FindAsync(token).ConfigureAwait(false);
        if (winner is null || !staff.StillAdmitted())
            return Missing<Appeal>();
        if (winner.UserId == staff.UserId)
            return Result<Appeal>.Failure(new("mall.appeal.self_review", "Independent review required.", ErrorType.Forbidden));
        return Matches(winner) ? Result<Appeal>.Success(Project(winner)) : result;
    }
}
