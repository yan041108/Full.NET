using System.Globalization;
using System.Security.Cryptography;
using System.Text.Json;
using Full.NET.Abstractions.Ids;
using Full.NET.Abstractions.Messaging;
using Full.NET.Abstractions.Results;
using Full.NET.Abstractions.Tenancy;
using Full.NET.Abstractions.Time;
using Full.NET.Data.Abstractions;
using Full.NET.Messaging.Abstractions;
using Full.NET.Modules.Identity.Contracts;
using Full.NET.Modules.Mall.Persistence;
using Full.NET.Modules.Mall.Serialization;
using Full.NET.Modules.Points.Contracts;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.Extensions.Configuration;
using static Full.NET.Modules.Mall.Persistence.MallStore;

namespace Full.NET.Modules.Mall.Features;

/// <summary>产品单独开放实物下单。停用只限制新增，原单与售后仍按原范围处理。</summary>
internal sealed class PhysicalMallOptions(IConfiguration config)
{
    private static string Key(Guid tenantId, string product) => $"FullNet:Mall:PhysicalProducts:{tenantId:N}:{product}:";

    internal bool Enabled(MallWallet owner) =>
        bool.TryParse(config[Key(owner.TenantId, owner.ProductCode) + "Enabled"], out var enabled) && enabled;

    internal bool Maintains(Guid tenantId, string product) => bool.TryParse(config[Key(tenantId, product) + "Enabled"], out _);

    internal int AddressRetentionDays(MallWallet owner) => int.TryParse(config[Key(owner.TenantId, owner.ProductCode) + "AddressRetentionDays"],
        NumberStyles.None, CultureInfo.InvariantCulture, out var days) && days is >= 1 and <= 90 ? days : 30;
}
internal sealed record WarehouseInput(string Code, string RegionCode, Guid OperatorId);
internal sealed record PhysicalPublication(Guid RequestId, Guid WarehouseId, string Title, string UnitPrice, int Capacity, int MaxQuantity);
internal sealed record PhysicalOffer(Guid Id, Guid WarehouseId, string Title, string UnitPrice, int Version, int Available,
    int MaxQuantity, bool Listed);
internal sealed record PhysicalQuoteInput(Guid SkuId, int Quantity, string RegionCode);
internal sealed record PhysicalQuote(Guid RequestId, PhysicalOffer Offer, Guid ProgramId, int Quantity, string Total, string Balance, bool Eligible);
internal sealed record DeliveryAddress(string RegionCode, string Recipient, string Phone, string Detail)
{
    public override string ToString() => nameof(DeliveryAddress);
}
internal sealed record PhysicalCheckout(Guid RequestId, Guid SkuId, Guid ProgramId, int Version, int Quantity, string UnitPrice,
    DeliveryAddress Address)
{
    public override string ToString() => nameof(PhysicalCheckout);
}
internal sealed record PhysicalOrder(Guid Id, Guid SkuId, Guid WarehouseId, Guid ProgramId, string UnitPrice, string Total,
    int Quantity, string Status, DateTimeOffset CreatedAtUtc);

/// <summary>实物下单只预占本仓库存，地址与 Outbox 在商城事务中提交。积分由原单消息独立处理。</summary>
internal sealed partial class PhysicalMallService(MallStore store, ICommandTransaction transaction, IClock clock, IIdGenerator ids,
    IPointsProgramReader plans, IMallLedger ledger, IOutboxWriter outbox, IDataProtectionProvider protection,
    ITenantMemberSelectionDirectory members, ICurrentTenant tenant, PhysicalMallOptions options)
{
    private static Result<T> Invalid<T>() => Result<T>.Failure(new("mall.input.invalid", "Invalid request.", ErrorType.Validation));
    private static Result<T> Missing<T>() => Result<T>.Failure(new("mall.not_found", "Not found.", ErrorType.NotFound));
    private static Result<T> Conflict<T>() =>
        Result<T>.Failure(new("mall.order.conflict", "Refresh the order or offer.", ErrorType.Conflict));

    private static string Amount(long value) => value.ToString(CultureInfo.InvariantCulture);
    private static PhysicalOffer Offer(PhysicalSkuRow sku) =>
        new(sku.Id, sku.WarehouseId, sku.Title, Amount(sku.Price), sku.Version, sku.Capacity - sku.Reserved - sku.Sold - sku.Damaged,
            sku.MaxQuantity, sku.IsListed == 1);
    private static PhysicalOrder Order(PhysicalOrderRow row) =>
        new(row.Id, row.SkuId, row.WarehouseId, row.ProgramId, Amount(row.UnitPrice), Amount(checked(row.UnitPrice * row.Quantity)),
            row.Quantity, row.Status, row.CreatedAtUtc);

    private static bool ValidCode(string? value) => value is { Length: > 0 and <= 24 }
        && value.All(static ch => char.IsAsciiLetterUpper(ch) || char.IsAsciiDigit(ch) || ch == '-');
    private static bool ValidText(string? value, int max) =>
        !string.IsNullOrWhiteSpace(value) && value.Length <= max && value.Trim() == value && !value.Any(char.IsControl);
    private static bool ValidAddress(DeliveryAddress? input) => input is not null && ValidCode(input.RegionCode)
        && ValidText(input.Recipient, 60) && ValidText(input.Phone, 24) && ValidText(input.Detail, 220);
    private bool Admitted(MallWallet owner) => owner.UserId != Guid.Empty && owner.TenantId == tenant.Id && owner.StillAdmitted();

    private async Task<Result<T>> WriteAsync<T>(MallWallet owner, Func<CancellationToken, Task<Result<T>>> action, CancellationToken token)
    {
        if (!Admitted(owner))
            return Conflict<T>();
        try
        {
            return await transaction.ExecuteResultAsync(async ct =>
            {
                var result = await action(ct).ConfigureAwait(false);
                return result.IsSuccess && !Admitted(owner) ? Conflict<T>() : result;
            }, token).ConfigureAwait(false);
        }
        catch (MallConflictException) { return Conflict<T>(); }
        catch (DataCommandException ex) when (ex.Kind == DataCommandFailureKind.UniqueConstraint) { return Conflict<T>(); }
    }

    internal async Task<Result<WarehouseRow>> CreateWarehouseAsync(MallWallet owner, WarehouseInput input, CancellationToken token)
    {
        if (!ValidCode(input.Code) || !ValidCode(input.RegionCode) || input.OperatorId == Guid.Empty
            || await members.FindActiveTenantMemberAsync(input.OperatorId, token).ConfigureAwait(false) is null)
            return Invalid<WarehouseRow>();
        return await WriteAsync(owner, async ct =>
        {
            var existing = await store.OneAsync<WarehouseRow>(PhysicalSql.WarehouseByCode,
                Args(owner.ProductCode, ("Code", input.Code)), ct).ConfigureAwait(false);
            if (existing is not null)
                return existing.RegionCode == input.RegionCode && existing.OperatorId == input.OperatorId
                    ? Result<WarehouseRow>.Success(existing) : Conflict<WarehouseRow>();
            var row = new WarehouseRow(ids.NewId(), input.Code, input.RegionCode, input.OperatorId);
            await store.WriteAsync(PhysicalSql.AddWarehouse, Args(owner.ProductCode, ("Id", row.Id), ("Code", row.Code),
                ("RegionCode", row.RegionCode), ("OperatorId", row.OperatorId)), ct).ConfigureAwait(false);
            return Result<WarehouseRow>.Success(row);
        }, token).ConfigureAwait(false);
    }

    private Task<WarehouseRow?> WarehouseAsync(MallWallet owner, Guid id, CancellationToken token) =>
        store.OneAsync<WarehouseRow>(PhysicalSql.Warehouse, Args(owner.ProductCode, ("Id", id)), token);

    internal async Task<Result<WarehouseRow[]>> WarehousesAsync(MallWallet owner, int page, bool manage, CancellationToken token)
    {
        if (page is < 1 or > 100000000)
            return Invalid<WarehouseRow[]>();
        if (!Admitted(owner))
            return Missing<WarehouseRow[]>();
        var rows = await store.ListAsync<WarehouseRow>(store.Fetch ? PhysicalSql.WarehousesFetch : PhysicalSql.WarehousesLimit,
            Args(owner.ProductCode, ("OperatorId", owner.UserId), ("Manage", manage ? 1 : 0), ("Skip", (page - 1) * 20)),
            token).ConfigureAwait(false);
        return Admitted(owner) ? Result<WarehouseRow[]>.Success(rows.ToArray()) : Missing<WarehouseRow[]>();
    }

    private Task<PhysicalSkuRow?> SkuAsync(MallWallet owner, Guid id, CancellationToken token) =>
        store.OneAsync<PhysicalSkuRow>(PhysicalSql.Sku, Args(owner.ProductCode, ("Id", id)), token);

    internal async Task<Result<PhysicalStockAudit>> AuditStockAsync(MallWallet owner, Guid warehouseId, Guid skuId,
        CancellationToken token)
    {
        if (!Admitted(owner) || (await WarehouseAsync(owner, warehouseId, token).ConfigureAwait(false))?.OperatorId != owner.UserId)
            return Missing<PhysicalStockAudit>();
        var audit = await store.OneAsync<PhysicalStockAudit>(PhysicalSql.AuditStock,
            Args(owner.ProductCode, ("WarehouseId", warehouseId), ("Id", skuId)), token).ConfigureAwait(false);
        return audit is not null && Admitted(owner) ? Result<PhysicalStockAudit>.Success(audit) : Missing<PhysicalStockAudit>();
    }

    internal Task<Result<PhysicalOffer>> PublishAsync(MallWallet owner, PhysicalPublication input, CancellationToken token) =>
        WriteAsync<PhysicalOffer>(owner, async ct =>
        {
            if (input.RequestId == Guid.Empty || input.WarehouseId == Guid.Empty || !ValidText(input.Title, 100)
                || input.MaxQuantity is < 1 or > 20 || !MallService.Valid(input.UnitPrice, input.Capacity, out var price)
                || price > long.MaxValue / input.MaxQuantity)
                return Invalid<PhysicalOffer>();
            var existing = await store.OneAsync<PhysicalSkuRow>(PhysicalSql.SkuByRequest,
                Args(owner.ProductCode, ("RequestId", input.RequestId)), ct).ConfigureAwait(false);
            if (existing is not null)
                return existing.Version == 1 && existing.WarehouseId == input.WarehouseId && existing.Title == input.Title
                    && existing.Price == price && existing.Capacity == input.Capacity && existing.MaxQuantity == input.MaxQuantity
                    ? Result<PhysicalOffer>.Success(Offer(existing)) : Conflict<PhysicalOffer>();
            if (await WarehouseAsync(owner, input.WarehouseId, ct).ConfigureAwait(false) is null)
                return Missing<PhysicalOffer>();
            var sku = new PhysicalSkuRow(ids.NewId(), input.WarehouseId, input.Title, price, input.Capacity, 0, 0, 0, input.MaxQuantity, 1, 1);
            await store.WriteAsync(PhysicalSql.AddSku, Args(owner.ProductCode, ("Id", sku.Id), ("RequestId", input.RequestId),
                ("WarehouseId", sku.WarehouseId), ("Title", sku.Title), ("Price", sku.Price), ("Capacity", sku.Capacity),
                ("MaxQuantity", sku.MaxQuantity)), ct).ConfigureAwait(false);
            return Result<PhysicalOffer>.Success(Offer(sku));
        }, token);

    internal Task<Result<PhysicalOffer>> ReviseAsync(MallWallet owner, Guid id, Revision input, CancellationToken token) =>
        WriteAsync<PhysicalOffer>(owner, async ct =>
        {
            if (id == Guid.Empty || input.Version is < 1 or int.MaxValue
                || !MallService.Valid(input.Price, input.Capacity, out var price))
                return Invalid<PhysicalOffer>();
            var sku = await SkuAsync(owner, id, ct).ConfigureAwait(false);
            if (sku is null)
                return Missing<PhysicalOffer>();
            if (price > long.MaxValue / sku.MaxQuantity)
                return Invalid<PhysicalOffer>();
            await store.WriteAsync(PhysicalSql.Revise, Args(owner.ProductCode, ("Id", id), ("Price", price), ("Capacity", input.Capacity),
                ("Version", input.Version), ("IsListed", input.Listed ? 1 : 0)), ct).ConfigureAwait(false);
            var updated = await SkuAsync(owner, id, ct).ConfigureAwait(false);
            return updated is null ? Conflict<PhysicalOffer>() : Result<PhysicalOffer>.Success(Offer(updated));
        }, token);

    internal async Task<Result<PhysicalOffer[]>> CatalogAsync(MallWallet owner, int page, bool manage, CancellationToken token)
    {
        if (page is < 1 or > 100000000)
            return Invalid<PhysicalOffer[]>();
        if (!Admitted(owner) || !manage && !options.Enabled(owner))
            return Missing<PhysicalOffer[]>();
        var rows = await store.ListAsync<PhysicalSkuRow>(store.Fetch ? PhysicalSql.CatalogFetch : PhysicalSql.CatalogLimit,
            Args(owner.ProductCode, ("Manage", manage ? 1 : 0), ("Skip", (page - 1) * 20)), token).ConfigureAwait(false);
        return Admitted(owner) ? Result<PhysicalOffer[]>.Success(rows.Select(Offer).ToArray()) : Missing<PhysicalOffer[]>();
    }

    internal async Task<Result<PhysicalQuote>> QuoteAsync(MallWallet owner, PhysicalQuoteInput input, CancellationToken token)
    {
        if (input.SkuId == Guid.Empty || input.Quantity is < 1 or > 20 || !ValidCode(input.RegionCode))
            return Invalid<PhysicalQuote>();
        if (!options.Enabled(owner) || !Admitted(owner))
            return Missing<PhysicalQuote>();
        var sku = await SkuAsync(owner, input.SkuId, token).ConfigureAwait(false);
        if (sku is not { IsListed: 1 } || await WarehouseAsync(owner, sku.WarehouseId, token).ConfigureAwait(false)
            is not { } warehouse || warehouse.RegionCode != input.RegionCode)
            return Missing<PhysicalQuote>();
        if (input.Quantity > sku.MaxQuantity || sku.Price > long.MaxValue / input.Quantity)
            return Invalid<PhysicalQuote>();
        var plan = await plans.GetCurrentAsync(owner.ProductCode, owner.AdmissionVersion, token).ConfigureAwait(false);
        if (plan is not { Accepting: true })
            return Conflict<PhysicalQuote>();
        var balance = await ledger.AvailableAsync(owner, plan.Id, token).ConfigureAwait(false);
        if (balance is null)
            return Conflict<PhysicalQuote>();
        var offer = Offer(sku);
        var total = checked(sku.Price * input.Quantity);
        var eligible = offer.Available >= input.Quantity && long.Parse(balance, CultureInfo.InvariantCulture) >= total
            && await store.OneAsync<long>(PhysicalSql.HasSlot, Args(owner.ProductCode, ("UserId", owner.UserId),
                ("SkuId", sku.Id)), token).ConfigureAwait(false) == 0;
        return Admitted(owner) ? Result<PhysicalQuote>.Success(new(ids.NewId(), offer, plan.Id, input.Quantity, Amount(total), balance, eligible))
            : Conflict<PhysicalQuote>();
    }

    private Task<PhysicalOrderRow?> ByRequestAsync(MallWallet owner, Guid requestId, CancellationToken token) =>
        store.OneAsync<PhysicalOrderRow>(PhysicalSql.OrderByRequest, Args(owner.ProductCode, ("RequestId", requestId)), token);

    private IDataProtector AddressProtector(MallWallet owner, Guid order) =>
        protection.CreateProtector("Full.NET.Mall.PhysicalAddress.v1").CreateProtector(owner.TenantId.ToString("N"))
            .CreateProtector(owner.ProductCode).CreateProtector(order.ToString("N"));

    private async Task<DeliveryAddress?> ReadAddressAsync(MallWallet owner, Guid order, CancellationToken token)
    {
        var encrypted = await store.OneAsync<string>(PhysicalSql.Address, Args(owner.ProductCode, ("Id", order),
            ("NowUtc", clock.UtcNow)), token).ConfigureAwait(false);
        if (encrypted is null)
            return null;
        try
        {
            return JsonSerializer.Deserialize(AddressProtector(owner, order).Unprotect(encrypted), MallJsonContext.Default.DeliveryAddress);
        }
        catch (CryptographicException) { return null; }
        catch (JsonException) { return null; }
    }

    internal async Task<Result<PhysicalOrder>> PlaceAsync(MallWallet owner, PhysicalCheckout input, CancellationToken token)
    {
        if (input.RequestId == Guid.Empty || input.SkuId == Guid.Empty || input.ProgramId == Guid.Empty || input.Version < 1
            || input.Quantity is < 1 or > 20 || !MallService.Valid(input.UnitPrice, 1, out var price)
            || price > long.MaxValue / input.Quantity || !ValidAddress(input.Address))
            return Invalid<PhysicalOrder>();
        if (!Admitted(owner))
            return Conflict<PhysicalOrder>();

        async Task<Result<PhysicalOrder>> ReplayAsync(PhysicalOrderRow row) =>
            row.UserId == owner.UserId && row.SkuId == input.SkuId && row.ProgramId == input.ProgramId
            && row.Version == input.Version && row.Quantity == input.Quantity && row.UnitPrice == price
            && await ReadAddressAsync(owner, row.Id, token).ConfigureAwait(false) == input.Address && Admitted(owner)
                ? Result<PhysicalOrder>.Success(Order(row)) : Conflict<PhysicalOrder>();

        if (await ByRequestAsync(owner, input.RequestId, token).ConfigureAwait(false) is { } prior)
            return await ReplayAsync(prior).ConfigureAwait(false);
        if (!options.Enabled(owner))
            return Missing<PhysicalOrder>();
        var plan = await plans.GetCurrentAsync(owner.ProductCode, owner.AdmissionVersion, token).ConfigureAwait(false);
        if (plan is not { Accepting: true } || plan.Id != input.ProgramId)
            return Conflict<PhysicalOrder>();

        var result = await WriteAsync<PhysicalOrder>(owner, async ct =>
        {
            var sku = await SkuAsync(owner, input.SkuId, ct).ConfigureAwait(false);
            if (sku is null || await WarehouseAsync(owner, sku.WarehouseId, ct).ConfigureAwait(false) is not { } warehouse
                || warehouse.RegionCode != input.Address.RegionCode)
                return Missing<PhysicalOrder>();

            await store.WriteAsync(PhysicalSql.Reserve, Args(owner.ProductCode, ("Id", sku.Id), ("Version", input.Version),
                ("Price", price), ("Quantity", input.Quantity)), ct).ConfigureAwait(false);
            var row = new PhysicalOrderRow(ids.NewId(), owner.UserId, sku.Id, sku.WarehouseId, plan.Id, owner.AdmissionVersion,
                input.Version, input.Quantity, price, ids.NewId(), "Pending", clock.UtcNow);
            await store.WriteAsync(PhysicalSql.AddOrder, Args(owner.ProductCode, ("Id", row.Id), ("UserId", row.UserId),
                ("RequestId", input.RequestId), ("SkuId", row.SkuId), ("WarehouseId", row.WarehouseId), ("ProgramId", row.ProgramId),
                ("AdmissionVersion", row.AdmissionVersion), ("Version", row.Version), ("Quantity", row.Quantity),
                ("UnitPrice", row.UnitPrice), ("EvidenceId", row.EvidenceId), ("CreatedAtUtc", row.CreatedAtUtc)), ct).ConfigureAwait(false);
            for (var unit = 1; unit <= row.Quantity; unit++)
                await store.WriteAsync(PhysicalSql.AddUnit, Args(owner.ProductCode, ("Id", ids.NewId()),
                    ("OrderId", row.Id), ("UnitNo", unit)), ct).ConfigureAwait(false);

            // 用订单、产品和租户绑定密文。出库前的重投消息只需定位原单。
            var ciphertext = AddressProtector(owner, row.Id).Protect(JsonSerializer.Serialize(input.Address, MallJsonContext.Default.DeliveryAddress));
            await store.WriteAsync(PhysicalSql.AddAddress, Args(owner.ProductCode, ("Id", row.Id), ("Ciphertext", ciphertext),
                ("RetainUntilUtc", row.CreatedAtUtc.AddDays(options.AddressRetentionDays(owner)))), ct).ConfigureAwait(false);
            await EnqueueAsync(owner, row.Id, ct).ConfigureAwait(false);
            return Result<PhysicalOrder>.Success(Order(row));
        }, token).ConfigureAwait(false);
        return !result.IsSuccess && await ByRequestAsync(owner, input.RequestId, token).ConfigureAwait(false) is { } winner
            ? await ReplayAsync(winner).ConfigureAwait(false) : result;
    }

    private Task<PhysicalOrderRow?> ReadOrderAsync(MallWallet owner, Guid order, CancellationToken token) =>
        store.OneAsync<PhysicalOrderRow>(PhysicalSql.Order, Args(owner.ProductCode, ("Id", order)), token);

    internal async Task<Result<PhysicalOrder>> GetAsync(MallWallet owner, Guid id, CancellationToken token)
    {
        var order = await ReadOrderAsync(owner, id, token).ConfigureAwait(false);
        return order is not null && order.UserId == owner.UserId && Admitted(owner)
            ? Result<PhysicalOrder>.Success(Order(order)) : Missing<PhysicalOrder>();
    }

    internal async Task<Result<PhysicalOrder[]>> OrdersAsync(MallWallet owner, Guid? warehouseId, int page, CancellationToken token)
    {
        if (page is < 1 or > 100000000)
            return Invalid<PhysicalOrder[]>();
        if (!Admitted(owner) || warehouseId is { } warehouse
            && (await WarehouseAsync(owner, warehouse, token).ConfigureAwait(false))?.OperatorId != owner.UserId)
            return Missing<PhysicalOrder[]>();
        var skip = (page - 1) * 20;
        var rows = warehouseId is { } id
            ? await store.ListAsync<PhysicalOrderRow>(store.Fetch ? PhysicalSql.WarehouseOrdersFetch : PhysicalSql.WarehouseOrdersLimit,
                Args(owner.ProductCode, ("WarehouseId", id), ("Skip", skip)), token).ConfigureAwait(false)
            : await store.ListAsync<PhysicalOrderRow>(store.Fetch ? PhysicalSql.MyOrdersFetch : PhysicalSql.MyOrdersLimit,
                Args(owner.ProductCode, ("UserId", owner.UserId), ("Skip", skip)), token).ConfigureAwait(false);
        return Admitted(owner) ? Result<PhysicalOrder[]>.Success(rows.Select(Order).ToArray()) : Missing<PhysicalOrder[]>();
    }

    internal async Task<Result<PhysicalOrder>> CancelAsync(MallWallet owner, Guid id, CancellationToken token)
    {
        var result = await WriteAsync<PhysicalOrder>(owner, async ct =>
        {
            var order = await ReadOrderAsync(owner, id, ct).ConfigureAwait(false);
            if (order is null || order.UserId != owner.UserId)
                return Missing<PhysicalOrder>();
            if (order.Status is "Cancelling" or "Cancelled")
                return Result<PhysicalOrder>.Success(Order(order));
            if (order.Status != "Pending" || order.AdmissionVersion != owner.AdmissionVersion)
                return Conflict<PhysicalOrder>();

            // 取消与承诺扣分争用 Pending。进入 Charging 后必须凭实际仓库结论做售后。
            await store.WriteAsync(PhysicalSql.Advance, Args(owner.ProductCode, ("Id", id), ("Status", "Pending"),
                ("NextStatus", "Cancelling"), ("SlotId", order.UserId)), ct).ConfigureAwait(false);
            await EnqueueAsync(owner, id, ct).ConfigureAwait(false);
            return Result<PhysicalOrder>.Success(Order(order with { Status = "Cancelling" }));
        }, token).ConfigureAwait(false);
        if (!result.IsSuccess && await ReadOrderAsync(owner, id, token).ConfigureAwait(false)
            is { Status: "Cancelling" or "Cancelled" } closed && closed.UserId == owner.UserId && Admitted(owner))
            return Result<PhysicalOrder>.Success(Order(closed));
        return result;
    }

    /// <summary>地址只供原仓库经办人员使用。授权、解密和访问记录成功后才返回明文。</summary>
    internal Task<Result<DeliveryAddress>> RevealAddressAsync(MallWallet owner, Guid warehouseId, Guid orderId, CancellationToken token) =>
        WriteAsync<DeliveryAddress>(owner, async ct =>
        {
            var order = await ReadOrderAsync(owner, orderId, ct).ConfigureAwait(false);
            if (order is not { Status: "Ready" } || order.WarehouseId != warehouseId || order.AdmissionVersion != owner.AdmissionVersion
                || await WarehouseAsync(owner, warehouseId, ct).ConfigureAwait(false) is not { } warehouse || warehouse.OperatorId != owner.UserId)
                return Missing<DeliveryAddress>();
            var address = await ReadAddressAsync(owner, orderId, ct).ConfigureAwait(false);
            if (address is null)
                return Missing<DeliveryAddress>();
            await store.WriteAsync(PhysicalSql.AddressAccess, Args(owner.ProductCode, ("Id", ids.NewId()), ("OrderId", orderId),
                ("WarehouseId", warehouseId), ("OperatorId", owner.UserId), ("CreatedAtUtc", clock.UtcNow)), ct).ConfigureAwait(false);
            return Result<DeliveryAddress>.Success(address);
        }, token);

    private async Task EnqueueAsync(MallWallet owner, Guid id, CancellationToken token) =>
        await outbox.AddAsync(PhysicalOrderRequested.Type, 1, new PhysicalOrderRequested(owner.TenantId, owner.ProductCode, id),
            IntegrationEventMetadata.Create(id.ToString("D"), "fullnet.mall"), token).ConfigureAwait(false);
}
