using Full.NET.Abstractions.Results;
using Full.NET.Modules.Mall.Persistence;
using Full.NET.Modules.Points.Contracts;
using static Full.NET.Modules.Mall.Persistence.MallStore;

namespace Full.NET.Modules.Mall.Features;

internal sealed record WarehouseShipment(Guid RequestId, string Carrier, string TrackingNumber, int[] Units);
internal sealed record PhysicalShipment(Guid Id, string Carrier, string TrackingNumber, string Status,
    int[] Units, DateTimeOffset ShippedAtUtc);

internal sealed partial class PhysicalMallService
{
    private async Task<PhysicalShipment> ShipmentAsync(MallWallet owner, PhysicalShipmentRow row, CancellationToken token)
    {
        var units = await store.ListAsync<PhysicalUnitRow>(PhysicalSql.ShipmentUnits,
            Args(owner.ProductCode, ("OrderId", row.OrderId), ("ShipmentId", row.Id)), token).ConfigureAwait(false);
        return new(row.Id, row.Carrier, row.TrackingNumber, row.Status, units.Select(x => x.UnitNo).ToArray(), row.ShippedAtUtc);
    }

    /// <summary>仓库经办登记已出库包裹。整单扣分终态、仓库身份及每件预占必须同时成立。</summary>
    internal async Task<Result<PhysicalShipment>> ShipAsync(MallWallet owner, Guid warehouseId, Guid orderId,
        WarehouseShipment input, CancellationToken token)
    {
        if (input.RequestId == Guid.Empty || !ValidCode(input.Carrier)
            || input.TrackingNumber is not { Length: > 0 and <= 64 }
            || !input.TrackingNumber.All(static ch => char.IsAsciiLetterOrDigit(ch) || ch is '-' or '_')
            || input.Units is not { Length: >= 1 and <= 20 } || input.Units.Any(static i => i is < 1 or > 20)
            || input.Units.Distinct().Count() != input.Units.Length)
            return Invalid<PhysicalShipment>();

        var units = input.Units.Order().ToArray();
        var order = await ReadOrderAsync(owner, orderId, token).ConfigureAwait(false);
        if (order is null || order.WarehouseId != warehouseId || order.AdmissionVersion != owner.AdmissionVersion
            || await WarehouseAsync(owner, warehouseId, token).ConfigureAwait(false) is not { } warehouse
            || warehouse.OperatorId != owner.UserId || !Admitted(owner))
            return Missing<PhysicalShipment>();
        if (units[^1] > order.Quantity)
            return Invalid<PhysicalShipment>();

        var request = Args(owner.ProductCode, ("RequestId", input.RequestId));
        async Task<Result<PhysicalShipment>> ReplayAsync(PhysicalShipmentRow row, CancellationToken ct)
        {
            if (row.OrderId != orderId || row.Carrier != input.Carrier || row.TrackingNumber != input.TrackingNumber)
                return Conflict<PhysicalShipment>();
            var receipt = await ShipmentAsync(owner, row, ct).ConfigureAwait(false);
            return receipt.Units.SequenceEqual(units) && Admitted(owner)
                ? Result<PhysicalShipment>.Success(receipt) : Conflict<PhysicalShipment>();
        }

        if (await store.OneAsync<PhysicalShipmentRow>(PhysicalSql.ShipmentByRequest, request, token).ConfigureAwait(false) is { } prior)
            return await ReplayAsync(prior, token).ConfigureAwait(false);
        var result = await WriteAsync<PhysicalShipment>(owner, async ct =>
        {
            // 发货与签收串行读取同一原单的件状态，避免不同包裹同时写入时错过完结时点。
            await store.WriteAsync(PhysicalSql.TouchReady, Args(owner.ProductCode, ("Id", order.Id)), ct).ConfigureAwait(false);
            var id = ids.NewId();
            var shippedAt = clock.UtcNow;
            await store.WriteAsync(PhysicalSql.AddShipment, Args(owner.ProductCode, ("Id", id), ("OrderId", order.Id),
                ("RequestId", input.RequestId), ("Carrier", input.Carrier), ("TrackingNumber", input.TrackingNumber),
                ("OperatorId", owner.UserId), ("ShippedAtUtc", shippedAt)), ct).ConfigureAwait(false);
            foreach (var unit in units)
                await store.WriteAsync(PhysicalSql.ShipUnit, Args(owner.ProductCode, ("OrderId", order.Id),
                    ("UnitNo", unit), ("ShipmentId", id)), ct).ConfigureAwait(false);
            await store.WriteAsync(PhysicalSql.ShipStock, Args(owner.ProductCode, ("Id", order.SkuId),
                ("Quantity", units.Length)), ct).ConfigureAwait(false);
            return Result<PhysicalShipment>.Success(new(id, input.Carrier, input.TrackingNumber, "Shipped", units, shippedAt));
        }, token).ConfigureAwait(false);
        return !result.IsSuccess && await store.OneAsync<PhysicalShipmentRow>(PhysicalSql.ShipmentByRequest, request, token).ConfigureAwait(false)
            is { } winner ? await ReplayAsync(winner, token).ConfigureAwait(false) : result;
    }

    internal async Task<Result<PhysicalShipment[]>> ShipmentsAsync(MallWallet owner, Guid orderId, CancellationToken token)
    {
        var order = await ReadOrderAsync(owner, orderId, token).ConfigureAwait(false);
        if (order is null || order.UserId != owner.UserId || !Admitted(owner))
            return Missing<PhysicalShipment[]>();
        // 一张订单最多二十件，包裹数量随单件上限一起有界。
        var rows = await store.ListAsync<PhysicalShipmentRow>(PhysicalSql.Shipments, Args(owner.ProductCode, ("OrderId", orderId)),
            token).ConfigureAwait(false);
        var items = new PhysicalShipment[rows.Count];
        for (var i = 0; i < rows.Count; i++)
            items[i] = await ShipmentAsync(owner, rows[i], token).ConfigureAwait(false);
        return Admitted(owner) ? Result<PhysicalShipment[]>.Success(items) : Missing<PhysicalShipment[]>();
    }

    internal async Task<Result<PhysicalShipment>> SignAsync(MallWallet owner, Guid orderId, Guid shipmentId, CancellationToken token)
    {
        var order = await ReadOrderAsync(owner, orderId, token).ConfigureAwait(false);
        if (order is null || order.UserId != owner.UserId || !Admitted(owner))
            return Missing<PhysicalShipment>();
        var key = Args(owner.ProductCode, ("OrderId", orderId), ("Id", shipmentId));
        var result = await WriteAsync<PhysicalShipment>(owner, async ct =>
        {
            var current = await store.OneAsync<PhysicalShipmentRow>(PhysicalSql.Shipment, key, ct).ConfigureAwait(false);
            if (current is null)
                return Missing<PhysicalShipment>();
            var shipment = await ShipmentAsync(owner, current, ct).ConfigureAwait(false);
            if (current.Status == "Delivered")
                return Result<PhysicalShipment>.Success(shipment);
            if (shipment.Units.Length == 0)
                return Conflict<PhysicalShipment>();

            await store.WriteAsync(PhysicalSql.TouchFulfillment, Args(owner.ProductCode, ("Id", orderId)), ct).ConfigureAwait(false);
            var units = await store.ListAsync<PhysicalUnitRow>(PhysicalSql.ShipmentUnits,
                Args(owner.ProductCode, ("OrderId", orderId), ("ShipmentId", shipmentId)), ct).ConfigureAwait(false);
            var unsigned = units.Where(x => x.Status == "Shipped").ToArray();
            if (unsigned.Length == 0)
                return Conflict<PhysicalShipment>();
            await store.WriteAsync(PhysicalSql.Sign, Args(owner.ProductCode, ("OrderId", orderId), ("Id", shipmentId),
                ("UserId", owner.UserId), ("SignedAtUtc", clock.UtcNow)), ct).ConfigureAwait(false);
            foreach (var unit in unsigned)
                await store.WriteAsync(PhysicalSql.DeliverUnit, Args(owner.ProductCode, ("OrderId", orderId),
                    ("UnitNo", unit.UnitNo), ("ShipmentId", shipmentId)), ct).ConfigureAwait(false);
            if (await store.OneAsync<long>(PhysicalSql.OpenUnits, Args(owner.ProductCode, ("OrderId", orderId)), ct).ConfigureAwait(false) == 0)
                await store.WriteAsync(PhysicalSql.Complete, Args(owner.ProductCode, ("Id", orderId),
                    ("SlotId", order.UserId)), ct).ConfigureAwait(false);
            return Result<PhysicalShipment>.Success(shipment with { Status = "Delivered" });
        }, token).ConfigureAwait(false);
        if (!result.IsSuccess && Admitted(owner)
            && await store.OneAsync<PhysicalShipmentRow>(PhysicalSql.Shipment, key, token).ConfigureAwait(false)
                is { Status: "Delivered" } winner)
            return Result<PhysicalShipment>.Success(await ShipmentAsync(owner, winner, token).ConfigureAwait(false));
        return result;
    }
}
