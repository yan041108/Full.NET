using System.Globalization;
using Full.NET.Abstractions.Ids;
using Full.NET.Abstractions.Messaging;
using Full.NET.Abstractions.Results;
using Full.NET.Abstractions.Time;
using Full.NET.Data.Abstractions;
using Full.NET.Messaging.Abstractions;
using Full.NET.Modules.Identity.Contracts;
using Full.NET.Modules.Mall.Persistence;
using Full.NET.Modules.Points.Contracts;
using Full.NET.Modules.Tenancy.Contracts;
using static Full.NET.Modules.Mall.Persistence.MallStore;

namespace Full.NET.Modules.Mall.Features;

internal sealed record Publication(Guid RequestId, string Category, string Title, string BodyText, string Price, int Capacity);
internal sealed record Revision(int Version, string Price, int Capacity, bool Listed);
internal sealed record QuoteRequest(Guid SkuId, int Quantity);
internal sealed record Checkout(Guid RequestId, Guid SkuId, int Quantity, Guid ProgramId, int Version, string Price);
internal sealed record Offer(Guid Id, string Category, string Title, string Price, int Version, int Available, bool Listed);
internal sealed record Inventory(Offer Offer, int Capacity, int Reserved, int Sold);
internal sealed record Quote(Guid RequestId, Offer Offer, Guid ProgramId, string Balance, int Quantity, bool Eligible);
internal sealed record Order(Guid Id, string Title, Guid SkuId, Guid ProgramId, string Price, int Version, string Status, DateTimeOffset CreatedAtUtc);
internal sealed record Reading(string Text);

/// <summary>单件数字读物，同款最多持有一份。内容与标题固定，运营调整只对新报价生效。</summary>
internal sealed partial class MallService(MallStore store, ICommandTransaction transaction, IClock clock, IIdGenerator ids,
    IPointsProgramReader plans, IMallLedger ledger, IOutboxWriter outbox,
    IProductAdmission products, ITenantMemberSelectionDirectory members)
{
    private static Result<T> Bad<T>() => Result<T>.Failure(new("mall.input.invalid", "Invalid request.", ErrorType.Validation));
    private static Result<T> Missing<T>() => Result<T>.Failure(new("mall.not_found", "Not found.", ErrorType.NotFound));
    private static Result<T> Conflict<T>() => Result<T>.Failure(new("mall.order.conflict", "Refresh the offer or check the existing order.", ErrorType.Conflict));
    private static string Number(long value) => value.ToString(CultureInfo.InvariantCulture);
    private static bool Text(string? value, int max) => !string.IsNullOrWhiteSpace(value) && value.Length <= max
        && !value.Contains('\0') && value.Trim() == value;
    internal static bool Valid(string? price, int capacity, out long amount)
    {
        amount = 0;
        return capacity is >= 0 and <= 1000000000 && price is { Length: > 0 and <= 19 } && price[0] != '0'
            && long.TryParse(price, NumberStyles.None, CultureInfo.InvariantCulture, out amount) && amount > 0 && Number(amount) == price;
    }

    private static Offer Map(SkuRow row) => new(row.Id, row.Category, row.Title, Number(row.Price), row.Version,
        checked((int)(row.Capacity - row.Reserved - row.Sold)), row.IsListed == 1);
    private static Inventory Stock(SkuRow row) => new(Map(row), checked((int)row.Capacity), checked((int)row.Reserved), checked((int)row.Sold));
    private static Order Map(OrderRow row) => new(row.Id, row.Title, row.SkuId, row.ProgramId, Number(row.Price), row.Version, row.Status, row.CreatedAtUtc);

    private async Task<Result<T>> WriteAsync<T>(MallWallet owner, Func<CancellationToken, Task<Result<T>>> action, CancellationToken token)
    {
        try
        {
            return await transaction.ExecuteResultAsync(async ct =>
            {
                var result = await action(ct).ConfigureAwait(false);
                return result.IsSuccess && !owner.StillAdmitted() ? Conflict<T>() : result;
            }, token).ConfigureAwait(false);
        }
        catch (MallConflictException) { return Conflict<T>(); }
        catch (DataCommandException ex) when (ex.Kind == DataCommandFailureKind.UniqueConstraint) { return Conflict<T>(); }
    }

    internal Task<Result<Inventory>> PublishAsync(MallWallet owner, Publication input, CancellationToken token) =>
        WriteAsync<Inventory>(owner, async ct =>
        {
            if (!Text(input.Category, 48) || !Text(input.Title, 100) || !Text(input.BodyText, 900) || input.RequestId == Guid.Empty
                || !Valid(input.Price, input.Capacity, out var price))
                return Bad<Inventory>();
            var existing = await store.OneAsync<SkuRow>(MallSql.ByKey,
                Args(owner.ProductCode, ("RequestId", input.RequestId)), ct).ConfigureAwait(false);
            if (existing is not null)
            {
                if (existing.CreatedById != owner.UserId || existing.Version != 1 || existing.Price != price
                    || existing.Capacity != input.Capacity || existing.Category != input.Category || existing.Title != input.Title
                    || await store.OneAsync<string>(MallSql.PublicationText, Args(owner.ProductCode, ("Id", existing.Id),
                        ("UserId", owner.UserId)), ct).ConfigureAwait(false) != input.BodyText)
                    return Conflict<Inventory>();
                return Result<Inventory>.Success(Stock(existing));
            }
            var row = new SkuRow(ids.NewId(), owner.TenantId, owner.ProductCode, input.RequestId, owner.UserId,
                input.Category, input.Title, price, input.Capacity, 0, 0, 1, 1, clock.UtcNow);
            await store.InsertAsync(row, input.BodyText, ct).ConfigureAwait(false);
            return Result<Inventory>.Success(Stock(row));
        }, token);

    internal Task<Result<Inventory>> ReviseAsync(MallWallet owner, Guid id, Revision input, CancellationToken token) =>
        WriteAsync<Inventory>(owner, async ct =>
        {
            if (!Valid(input.Price, input.Capacity, out var price) || input.Version is < 1 or int.MaxValue)
                return Bad<Inventory>();
            await store.WriteAsync(MallSql.Revise, Args(owner.ProductCode, ("Id", id), ("Price", price),
                ("Capacity", input.Capacity), ("Version", input.Version), ("IsListed", input.Listed ? 1 : 0)), ct).ConfigureAwait(false);
            var row = await store.SkuAsync(owner.ProductCode, id, ct).ConfigureAwait(false);
            return row is null ? Missing<Inventory>() : Result<Inventory>.Success(Stock(row));
        }, token);

    private Task<IReadOnlyList<SkuRow>> ListAsync(MallWallet owner, int page, bool manage, CancellationToken token) =>
        store.ListAsync<SkuRow>(store.Fetch ? MallSql.CatalogFetch : MallSql.CatalogLimit,
            Args(owner.ProductCode, ("Manage", manage ? 1 : 0), ("Skip", (page - 1) * 20)), token);

    internal async Task<Result<Offer[]>> CatalogAsync(MallWallet owner, int page, CancellationToken token) =>
        page is < 1 or > 100000000 ? Bad<Offer[]>() : Result<Offer[]>.Success(
            (await ListAsync(owner, page, false, token).ConfigureAwait(false)).Select(Map).ToArray());

    internal async Task<Result<Inventory[]>> InventoryAsync(MallWallet owner, int page, CancellationToken token) =>
        page is < 1 or > 100000000 ? Bad<Inventory[]>() : Result<Inventory[]>.Success(
            (await ListAsync(owner, page, true, token).ConfigureAwait(false)).Select(Stock).ToArray());

    internal async Task<Result<Quote>> QuoteAsync(MallWallet owner, QuoteRequest input, CancellationToken token)
    {
        if (input.Quantity != 1 || input.SkuId == Guid.Empty)
            return Bad<Quote>();
        var sku = await store.SkuAsync(owner.ProductCode, input.SkuId, token).ConfigureAwait(false);
        if (sku is not { IsListed: 1 })
            return Missing<Quote>();
        var plan = await plans.GetCurrentAsync(owner.ProductCode, owner.AdmissionVersion, token).ConfigureAwait(false);
        if (plan is not { Accepting: true })
            return Conflict<Quote>();
        var balance = await ledger.AvailableAsync(owner, plan.Id, token).ConfigureAwait(false);
        if (balance is null || !owner.StillAdmitted())
            return Conflict<Quote>();
        var eligible = sku.Capacity > sku.Sold + sku.Reserved && long.Parse(balance, CultureInfo.InvariantCulture) >= sku.Price
            && await store.OneAsync<long>(MallSql.HasSlot, Args(owner.ProductCode, ("UserId", owner.UserId),
                ("SkuId", sku.Id)), token).ConfigureAwait(false) == 0;
        return Result<Quote>.Success(new(ids.NewId(), Map(sku), plan.Id, balance, 1, eligible));
    }

    private Task<OrderRow?> ByRequestAsync(MallWallet owner, Guid requestId, CancellationToken token) =>
        store.OneAsync<OrderRow>(MallSql.ByRequest, Args(owner.ProductCode, ("RequestId", requestId)), token);

    internal async Task<Result<Order>> PlaceAsync(MallWallet owner, Checkout input, CancellationToken token)
    {
        if (input.Quantity != 1 || input.RequestId == Guid.Empty || input.SkuId == Guid.Empty || input.ProgramId == Guid.Empty
            || input.Version < 1 || !Valid(input.Price, 1, out var price))
            return Bad<Order>();
        Result<Order> Replay(OrderRow row) => row.UserId == owner.UserId && row.ProgramId == input.ProgramId
            && row.Price == price && row.SkuId == input.SkuId && row.Version == input.Version && owner.StillAdmitted()
            ? Result<Order>.Success(Map(row)) : Conflict<Order>();
        if (await ByRequestAsync(owner, input.RequestId, token).ConfigureAwait(false) is { } previous)
            return Replay(previous);
        // 计划查询在商城事务外完成，冻结时由积分模块再次核实生效状态。
        var plan = await plans.GetCurrentAsync(owner.ProductCode, owner.AdmissionVersion, token).ConfigureAwait(false);
        if (plan is not { Accepting: true } || plan.Id != input.ProgramId)
            return Conflict<Order>();
        var result = await WriteAsync<Order>(owner, async ct =>
        {
            await store.WriteAsync(MallSql.Reserve, Args(owner.ProductCode, ("Id", input.SkuId), ("Version", input.Version),
                ("Price", price)), ct).ConfigureAwait(false);
            var sku = await store.SkuAsync(owner.ProductCode, input.SkuId, ct).ConfigureAwait(false);
            if (sku is null)
                return Conflict<Order>();
            var row = new OrderRow(ids.NewId(), owner.TenantId, owner.ProductCode, plan.Id, owner.UserId,
                input.RequestId, input.SkuId, owner.UserId, input.Version, owner.AdmissionVersion, price, "Pending",
                ids.NewId(), clock.UtcNow, sku.Title);
            await store.InsertAsync(row, ct).ConfigureAwait(false);
            await outbox.AddAsync(OrderRequested.Type, 1, new OrderRequested(row.TenantId, row.ProductCode, row.Id),
                IntegrationEventMetadata.Create(row.Id.ToString("D"), "fullnet.mall"), ct).ConfigureAwait(false);
            return Result<Order>.Success(Map(row));
        }, token).ConfigureAwait(false);
        // 同键并发可能先遇到库存不足，也可能遇到唯一键冲突。回滚后统一查原件。
        return !result.IsSuccess && await ByRequestAsync(owner, input.RequestId, token).ConfigureAwait(false) is { } winner
            ? Replay(winner) : result;
    }

    internal Task<Result<Order>> CancelAsync(MallWallet owner, Guid id, CancellationToken token) =>
        DecideAsync(owner, id, OrderAction.Cancel, token);

    internal Task<Result<Order>> OpenAsync(MallWallet owner, Guid id, CancellationToken token) =>
        DecideAsync(owner, id, OrderAction.Open, token);

    internal Task<Result<Order>> RefundAsync(MallWallet owner, Guid id, CancellationToken token) =>
        DecideAsync(owner, id, OrderAction.Refund, token);

    private enum OrderAction { Cancel, Open, Refund }

    /// <summary>以订单号幂等处理本人操作。首次阅读与退分争用未读状态，普通 GET 无权消耗退分机会。</summary>
    private async Task<Result<Order>> DecideAsync(MallWallet owner, Guid id, OrderAction action, CancellationToken token)
    {
        if (id == Guid.Empty)
            return Bad<Order>();
        var (required, next, terminal) = action switch
        {
            OrderAction.Cancel => ("Pending", "Cancelling", "Cancelled"),
            OrderAction.Open => ("Unread", "Completed", "Completed"),
            OrderAction.Refund => ("Unread", "Refunding", "Refunded"),
            _ => throw new ArgumentOutOfRangeException(nameof(action))
        };
        bool Owns(OrderRow row) => row.TenantId == owner.TenantId && row.ProductCode == owner.ProductCode
            && row.UserId == owner.UserId;
        bool Accepted(OrderRow row) => row.Status == next || row.Status == terminal;
        var result = await WriteAsync<Order>(owner, async ct =>
        {
            var row = await store.OrderAsync(owner.ProductCode, id, ct).ConfigureAwait(false);
            if (row is null || !Owns(row))
                return Missing<Order>();
            if (Accepted(row))
                return Result<Order>.Success(Map(row));
            if (row.Status != required || (action != OrderAction.Open && row.AdmissionVersion != owner.AdmissionVersion))
                return Conflict<Order>();
            await store.WriteAsync(MallSql.Advance, Args(row.ProductCode, ("NextStatus", next), ("Status", row.Status),
                ("SlotId", row.UserId), ("Id", row.Id), ("UserId", row.UserId)), ct).ConfigureAwait(false);
            if (action != OrderAction.Cancel)
                await store.WriteAsync(MallSql.DecideReading, Args(row.ProductCode, ("Id", ids.NewId()), ("OrderId", row.Id),
                    ("UserId", row.UserId), ("Decision", action == OrderAction.Open ? "Opened" : "Revoked"),
                    ("CreatedAtUtc", clock.UtcNow)), ct).ConfigureAwait(false);
            // 打开只涉及本地权益，取消和撤销则需可靠唤醒积分结算。
            if (action != OrderAction.Open)
                await outbox.AddAsync(OrderRequested.Type, 1, new OrderRequested(row.TenantId, row.ProductCode, row.Id),
                    IntegrationEventMetadata.Create(row.Id.ToString("D"), "fullnet.mall"), ct).ConfigureAwait(false);
            return Result<Order>.Success(Map(row with { Status = next }));
        }, token).ConfigureAwait(false);
        if (!result.IsSuccess && await store.OrderAsync(owner.ProductCode, id, token).ConfigureAwait(false)
            is { } current && Owns(current) && Accepted(current) && owner.StillAdmitted())
            return Result<Order>.Success(Map(current));
        return result;
    }

    internal async Task<Result<Order[]>> OrdersAsync(MallWallet owner, int page, CancellationToken token)
    {
        if (page is < 1 or > 100000000)
            return Bad<Order[]>();
        var rows = await store.ListAsync<OrderRow>(store.Fetch ? MallSql.HistoryFetch : MallSql.HistoryLimit,
            Args(owner.ProductCode, ("UserId", owner.UserId), ("Skip", (page - 1) * 20)), token).ConfigureAwait(false);
        return Result<Order[]>.Success(rows.Select(Map).ToArray());
    }

    internal async Task<Result<Reading>> ReadAsync(MallWallet owner, Guid order, CancellationToken token)
    {
        var text = await store.OneAsync<string>(MallSql.Content, Args(owner.ProductCode, ("UserId", owner.UserId),
            ("Id", order)), token).ConfigureAwait(false);
        return text is null || !owner.StillAdmitted() ? Missing<Reading>() : Result<Reading>.Success(new(text));
    }
}
