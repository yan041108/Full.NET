using Full.NET.Abstractions.Results;
using Full.NET.Messaging.Abstractions;
using Full.NET.Modules.Mall.Persistence;
using Full.NET.Modules.Points.Contracts;
using static Full.NET.Modules.Mall.Persistence.MallStore;

namespace Full.NET.Modules.Mall.Features;

internal sealed record OrderInspection(Order Order, string PointsStatus, string Decision, DateTimeOffset RetryAfterUtc,
    RetryRecord[] History);
internal sealed record RetryOrder(string OrderStatus, string PointsStatus, int? AttemptNo, string Reason);
internal sealed record RetryReceipt(Guid OrderId, int AttemptNo);

internal sealed partial class MallService
{
    /// <summary>列表仅取商城在途单，逐单查证时才访问积分契约，避免批量跨模块查询。</summary>
    internal async Task<Result<Order[]>> UnsettledAsync(MallWallet staff, int page, CancellationToken token)
    {
        if (page is < 1 or > 100000000)
            return Bad<Order[]>();
        var rows = await store.ListAsync<OrderRow>(store.Fetch ? RecoverySql.OrdersFetch : RecoverySql.OrdersLimit,
            Args(staff.ProductCode, ("Skip", (page - 1) * 20)), token).ConfigureAwait(false);
        return staff.StillAdmitted() ? Result<Order[]>.Success(rows.Select(Map).ToArray()) : Missing<Order[]>();
    }

    // 未找到冻结时只能按原键重试冻结或关闭，不能凭此释放库存。其余步骤必须匹配已提交的前置事实。
    internal static string RecoveryDecision(string status, string points, bool cooling)
    {
        if (points == "Unavailable")
            return "Blocked";
        var aligned = status switch
        {
            "Pending" => points is "Missing" or "Frozen" or "Declined",
            "Granted" => points is "Frozen" or "Consumed",
            "Cancelling" => points is "Missing" or "Frozen" or "Declined" or "Released",
            "Refunding" or "AppealRefunding" => points is "Consumed" or "Refunded",
            "Unread" or "Completed" or "Appealed" or "AppealDenied" => points == "Consumed",
            "Declined" => points == "Declined",
            "Cancelled" => points is "Declined" or "Released",
            "Refunded" or "AppealRefunded" => points == "Refunded",
            _ => false
        };
        if (!aligned)
            return "Conflict";
        if (status is not ("Pending" or "Granted" or "Cancelling" or "Refunding" or "AppealRefunding"))
            return "Closed";
        return cooling ? "Waiting" : "Retry";
    }

    private Task<IReadOnlyList<RetryRecord>> HistoryAsync(MallWallet staff, Guid id, CancellationToken token) =>
        store.ListAsync<RetryRecord>(store.Fetch ? RecoverySql.HistoryFetch : RecoverySql.HistoryLimit,
            Args(staff.ProductCode, ("OrderId", id)), token);

    private bool Admitted(MallWallet staff, OrderRow row) => staff.StillAdmitted() && staff.AdmissionVersion == row.AdmissionVersion
        && products.MaintenanceScopes().Any(s => s.TenantId == row.TenantId && s.ProductCode == row.ProductCode
            && s.Version == row.AdmissionVersion && s.Users.Contains(row.UserId));

    private async Task<string> InspectLedgerAsync(MallWallet staff, OrderRow row, CancellationToken token)
    {
        bool Active() => Admitted(staff, row);
        if (!Active() || await members.FindActiveTenantMemberAsync(row.UserId, token).ConfigureAwait(false) is null)
            return "Unavailable";
        Guid? refund = null;
        if (row.Status is "Refunding" or "Refunded" or "AppealRefunding" or "AppealRefunded")
        {
            var source = row.Status is "Refunding" or "Refunded" ? MallSql.Revocation : AppealSql.Approved;
            var proof = await store.OneAsync<RevocationRow>(source, Args(row.ProductCode,
                ("OrderId", row.Id), ("UserId", row.UserId)), token).ConfigureAwait(false);
            if (proof is null)
                return "Mismatch";
            refund = proof.Id;
        }
        var buyer = new MallWallet(row.TenantId, row.ProductCode, row.UserId, row.AdmissionVersion, Active);
        return await ledger.InspectAsync(new(buyer, row.ProgramId, row.Id, row.Price), row.EvidenceId, refund, token)
            .ConfigureAwait(false);
    }

    internal async Task<Result<OrderInspection>> InspectOrderAsync(MallWallet staff, Guid id, CancellationToken token)
    {
        var row = await store.OrderAsync(staff.ProductCode, id, token).ConfigureAwait(false);
        if (row is null || row.TenantId != staff.TenantId || row.ProductCode != staff.ProductCode || !staff.StillAdmitted())
            return Missing<OrderInspection>();
        var points = await InspectLedgerAsync(staff, row, token).ConfigureAwait(false);
        var history = await HistoryAsync(staff, id, token).ConfigureAwait(false);
        var after = (history.FirstOrDefault()?.CreatedAtUtc ?? row.CreatedAtUtc).AddMinutes(5);
        var decision = RecoveryDecision(row.Status, points, clock.UtcNow < after);
        return staff.StillAdmitted()
            ? Result<OrderInspection>.Success(new(Map(row), points, decision, after, history.ToArray()))
            : Missing<OrderInspection>();
    }

    /// <summary>积分核对在商城事务外执行。事务内仅记录操作与唤醒原单，Worker 始终重新查单并验证准入。</summary>
    internal async Task<Result<RetryReceipt>> RetryOrderAsync(MallWallet staff, Guid id, RetryOrder input, CancellationToken token)
    {
        if (id == Guid.Empty || input.AttemptNo is not > 0 || !Text(input.Reason, 240)
            || !Text(input.OrderStatus, 24) || !Text(input.PointsStatus, 24))
            return Bad<RetryReceipt>();
        var attempt = input.AttemptNo.Value;
        Result<RetryReceipt> Replay(RetryRecord? last) =>
            last is not null && last.AttemptNo == attempt && last.ActorId == staff.UserId && last.Reason == input.Reason
            && last.OrderStatus == input.OrderStatus && last.PointsStatus == input.PointsStatus && staff.StillAdmitted()
                ? Result<RetryReceipt>.Success(new(id, attempt)) : Conflict<RetryReceipt>();
        var row = await store.OrderAsync(staff.ProductCode, id, token).ConfigureAwait(false);
        if (row is null || row.TenantId != staff.TenantId || row.ProductCode != staff.ProductCode || !staff.StillAdmitted())
            return Missing<RetryReceipt>();
        var last = (await HistoryAsync(staff, id, token).ConfigureAwait(false)).FirstOrDefault();
        if (attempt <= (last?.AttemptNo ?? 0))
            return Replay(last);
        if (attempt - 1 != (last?.AttemptNo ?? 0) || input.OrderStatus != row.Status)
            return Conflict<RetryReceipt>();
        var points = await InspectLedgerAsync(staff, row, token).ConfigureAwait(false);
        var cooling = clock.UtcNow < (last?.CreatedAtUtc ?? row.CreatedAtUtc).AddMinutes(5);
        if (input.PointsStatus != points || RecoveryDecision(row.Status, points, cooling) != "Retry")
            return Conflict<RetryReceipt>();
        var result = await WriteAsync<RetryReceipt>(staff, async ct =>
        {
            await store.WriteAsync(RecoverySql.Append, Args(row.ProductCode, ("Id", ids.NewId()), ("OrderId", row.Id),
                ("AttemptNo", attempt), ("ActorId", staff.UserId), ("OrderStatus", row.Status), ("PointsStatus", points),
                ("Reason", input.Reason), ("CreatedAtUtc", clock.UtcNow), ("AdmissionVersion", row.AdmissionVersion)), ct)
                .ConfigureAwait(false);
            await outbox.AddAsync(OrderRequested.Type, 1, new OrderRequested(row.TenantId, row.ProductCode, row.Id),
                IntegrationEventMetadata.Create(row.Id.ToString("D"), "fullnet.mall"), ct).ConfigureAwait(false);
            return Admitted(staff, row) ? Result<RetryReceipt>.Success(new(id, attempt)) : Conflict<RetryReceipt>();
        }, token).ConfigureAwait(false);
        return result.IsSuccess ? result : Replay((await HistoryAsync(staff, id, token).ConfigureAwait(false)).FirstOrDefault());
    }
}
