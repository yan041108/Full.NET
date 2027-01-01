using Full.NET.Abstractions.Results;
using Full.NET.Messaging.Abstractions;
using Full.NET.Modules.Mall.Persistence;
using Full.NET.Modules.Points.Contracts;
using static Full.NET.Modules.Mall.Persistence.MallStore;

namespace Full.NET.Modules.Mall.Features;

internal sealed record PhysicalSaleInput(Guid RequestId, int UnitNumber, string Kind);
internal sealed record PhysicalSaleDecision(string Disposition, string ReceiptRef);
internal sealed record PhysicalSale(Guid Id, Guid OrderId, int UnitNumber, string Kind, string Status,
    string? Disposition, DateTimeOffset CreatedAtUtc);

internal sealed partial class PhysicalMallService
{
    private static PhysicalSale Sale(PhysicalSaleRow row) =>
        new(row.Id, row.OrderId, row.UnitNo, row.Kind, row.Status, row.Disposition, row.CreatedAtUtc);

    /// <summary>申请只登记诉求。要求拦截时库存仍由原单保留，不能在仓库确认前退分。</summary>
    internal async Task<Result<PhysicalSale>> RequestSaleAsync(MallWallet owner, Guid orderId, PhysicalSaleInput input, CancellationToken token)
    {
        if (input.RequestId == Guid.Empty || input.UnitNumber is < 1 or > 20 || input.Kind is not ("Cancel" or "Return"))
            return Invalid<PhysicalSale>();
        var order = await ReadOrderAsync(owner, orderId, token).ConfigureAwait(false);
        if (order is null || order.UserId != owner.UserId || !Admitted(owner))
            return Missing<PhysicalSale>();
        if (input.UnitNumber > order.Quantity)
            return Invalid<PhysicalSale>();
        var key = Args(owner.ProductCode, ("RequestId", input.RequestId));
        Result<PhysicalSale> Replay(PhysicalSaleRow row) =>
            row.OrderId == orderId && row.ApplicantId == owner.UserId && row.UnitNo == input.UnitNumber
            && row.Kind == input.Kind && Admitted(owner) ? Result<PhysicalSale>.Success(Sale(row)) : Conflict<PhysicalSale>();

        if (await store.OneAsync<PhysicalSaleRow>(PhysicalSaleSql.ByRequest, key, token).ConfigureAwait(false) is { } prior)
            return Replay(prior);
        var result = await WriteAsync<PhysicalSale>(owner, async ct =>
        {
            if (order.AdmissionVersion != owner.AdmissionVersion)
                return Conflict<PhysicalSale>();
            await store.WriteAsync(PhysicalSql.TouchFulfillment, Args(owner.ProductCode, ("Id", orderId)), ct).ConfigureAwait(false);
            var state = await store.OneAsync<string>(PhysicalSaleSql.UnitState,
                Args(owner.ProductCode, ("OrderId", orderId), ("UnitNo", input.UnitNumber)), ct).ConfigureAwait(false);
            if (input.Kind == "Cancel" ? state != "Reserved" : state is not ("Shipped" or "Delivered"))
                return Conflict<PhysicalSale>();
            var id = ids.NewId();
            var now = clock.UtcNow;
            await store.WriteAsync(PhysicalSaleSql.Add, Args(owner.ProductCode, ("Id", id), ("OrderId", orderId),
                ("RequestId", input.RequestId), ("UnitNo", input.UnitNumber), ("ApplicantId", owner.UserId), ("Kind", input.Kind),
                ("CreatedAtUtc", now)), ct).ConfigureAwait(false);
            return Result<PhysicalSale>.Success(new(id, orderId, input.UnitNumber, input.Kind, "Pending", null, now));
        }, token).ConfigureAwait(false);
        return !result.IsSuccess && await store.OneAsync<PhysicalSaleRow>(PhysicalSaleSql.ByRequest, key, token).ConfigureAwait(false)
            is { } winner ? Replay(winner) : result;
    }

    internal async Task<Result<PhysicalSale[]>> SalesAsync(MallWallet owner, Guid orderId, Guid? warehouseId, int page, CancellationToken token)
    {
        if (page is < 1 or > 100000000)
            return Invalid<PhysicalSale[]>();
        var order = await ReadOrderAsync(owner, orderId, token).ConfigureAwait(false);
        if (order is null || !Admitted(owner) || (warehouseId is { } id
            ? order.WarehouseId != id || (await WarehouseAsync(owner, id, token).ConfigureAwait(false))?.OperatorId != owner.UserId
            : order.UserId != owner.UserId))
            return Missing<PhysicalSale[]>();
        var rows = await store.ListAsync<PhysicalSaleRow>(store.Fetch ? PhysicalSaleSql.ListFetch : PhysicalSaleSql.ListLimit,
            Args(owner.ProductCode, ("OrderId", orderId), ("Skip", (page - 1) * 20)), token)
            .ConfigureAwait(false);
        return Admitted(owner) ? Result<PhysicalSale[]>.Success(rows.Select(Sale).ToArray()) : Missing<PhysicalSale[]>();
    }

    /// <summary>由原仓经办核对拦截或签收质检凭证。已出库与未出库件分别走验收及拦截。</summary>
    internal async Task<Result<PhysicalSale>> DecideSaleAsync(MallWallet owner, Guid warehouseId, Guid saleId,
        PhysicalSaleDecision decision, CancellationToken token)
    {
        if (decision.Disposition is not ("Intercepted" or "Resellable" or "Damaged" or "Rejected")
            || decision.ReceiptRef is not { Length: > 0 and <= 64 }
            || !decision.ReceiptRef.All(static ch => char.IsAsciiLetterOrDigit(ch) || ch is '-' or '_'))
            return Invalid<PhysicalSale>();
        var key = Args(owner.ProductCode, ("Id", saleId));
        var sale = await store.OneAsync<PhysicalSaleRow>(PhysicalSaleSql.Find, key, token).ConfigureAwait(false);
        if (sale is null || await ReadOrderAsync(owner, sale.OrderId, token).ConfigureAwait(false) is not { } order
            || order.WarehouseId != warehouseId || order.AdmissionVersion != owner.AdmissionVersion
            || await WarehouseAsync(owner, warehouseId, token).ConfigureAwait(false) is not { } warehouse
            || warehouse.OperatorId != owner.UserId || sale.ApplicantId == owner.UserId || !Admitted(owner))
            return Missing<PhysicalSale>();

        Result<PhysicalSale> Replay(PhysicalSaleRow row) => row.OperatorId == owner.UserId && row.Disposition == decision.Disposition
            && row.ReceiptRef == decision.ReceiptRef && Admitted(owner)
            ? Result<PhysicalSale>.Success(Sale(row)) : Conflict<PhysicalSale>();
        if (sale.Status != "Pending")
            return Replay(sale);

        var result = await WriteAsync<PhysicalSale>(owner, async ct =>
        {
            await store.WriteAsync(PhysicalSql.TouchFulfillment, Args(owner.ProductCode, ("Id", order.Id)), ct).ConfigureAwait(false);
            var rejected = decision.Disposition == "Rejected";
            var next = rejected ? "Rejected" : "Approved";
            if (!rejected)
            {
                var state = await store.OneAsync<string>(PhysicalSaleSql.UnitState,
                    Args(owner.ProductCode, ("OrderId", order.Id), ("UnitNo", sale.UnitNo)), ct).ConfigureAwait(false);
                if (decision.Disposition == "Intercepted"
                    ? sale.Kind != "Cancel" || state != "Reserved"
                    : sale.Kind != "Return" || state is not ("Shipped" or "Delivered"))
                    return Conflict<PhysicalSale>();
                await store.WriteAsync(PhysicalSaleSql.OpenUnitRefund, Args(owner.ProductCode, ("OrderId", order.Id),
                    ("UnitNo", sale.UnitNo), ("Status", state)), ct).ConfigureAwait(false);
            }
            await store.WriteAsync(PhysicalSaleSql.Review, Args(owner.ProductCode, ("Id", sale.Id), ("OrderId", order.Id),
                ("NextStatus", next), ("SlotId", rejected ? sale.Id : order.Id), ("Disposition", decision.Disposition),
                ("ReceiptRef", decision.ReceiptRef), ("OperatorId", owner.UserId), ("ReviewedAtUtc", clock.UtcNow)), ct).ConfigureAwait(false);
            if (!rejected)
                await outbox.AddAsync(PhysicalRefundRequested.Type, 1, new PhysicalRefundRequested(owner.TenantId, owner.ProductCode, sale.Id),
                    IntegrationEventMetadata.Create(order.Id.ToString("D"), "fullnet.mall"), ct).ConfigureAwait(false);
            return Result<PhysicalSale>.Success(Sale(sale with { Status = next, Disposition = decision.Disposition }));
        }, token).ConfigureAwait(false);
        return !result.IsSuccess && await store.OneAsync<PhysicalSaleRow>(PhysicalSaleSql.Find, key, token).ConfigureAwait(false)
            is { Status: not "Pending" } winner ? Replay(winner) : result;
    }
}
