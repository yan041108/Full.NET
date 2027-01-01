using Full.NET.Abstractions.Messaging;
using Full.NET.Abstractions.Tenancy;
using Full.NET.Data.Abstractions;
using Full.NET.Modules.Identity.Contracts;
using Full.NET.Modules.Mall.Persistence;
using Full.NET.Modules.Points.Contracts;
using Full.NET.Modules.Tenancy.Contracts;
using MemoryPack;
using static Full.NET.Modules.Mall.Persistence.MallStore;

namespace Full.NET.Modules.Mall.Features;

/// <summary>只携带已持久化售后原件的定位信息，退款依据由消费时重查。</summary>
[MemoryPackable]
internal sealed partial record PhysicalRefundRequested(Guid TenantId, string ProductCode, Guid SaleId)
{
    internal const string Type = "fullnet.mall.physical_refund.requested";
}

/// <summary>先向原积分账本确认该件退款，再按仓库验收结论释放预占、回库或隔离损坏品。</summary>
internal sealed class PhysicalRefundHandler(IIntegrationEventSerializer serializer, ICurrentTenant tenant, IProductAdmission products,
    ITenantMemberSelectionDirectory members, IMallItemLedger ledger, MallStore store, ICommandTransaction transaction) : IIntegrationEventHandler
{
    public string EventType => PhysicalRefundRequested.Type;
    public int SchemaVersion => 1;
    public IntegrationEventIdempotencyStrategy IdempotencyStrategy => IntegrationEventIdempotencyStrategy.NaturallyIdempotent;

    public Task HandleAsync(ReadOnlyMemory<byte> payload, CancellationToken cancellationToken) =>
        throw new InvalidOperationException("mall.physical_refund.context_required");

    public async Task HandleAsync(IntegrationEventContext context, ReadOnlyMemory<byte> payload, CancellationToken cancellationToken)
    {
        var request = serializer.Deserialize<PhysicalRefundRequested>(payload);
        if (context.MessageId == Guid.Empty || context.MessageType != EventType || context.SchemaVersion != SchemaVersion
            || request.TenantId == Guid.Empty || request.TenantId != tenant.Id || request.TenantId != context.TenantId
            || request.SaleId == Guid.Empty || request.ProductCode is not { Length: > 0 and <= 48 })
            throw new InvalidOperationException("mall.physical_refund.invalid");
        var token = cancellationToken;
        var saleKey = Args(request.ProductCode, ("Id", request.SaleId));
        var sale = await store.OneAsync<PhysicalSaleRow>(PhysicalSaleSql.Find, saleKey, token).ConfigureAwait(false)
            ?? throw new InvalidOperationException("mall.physical_refund.missing");
        if (sale.Status == "Settled")
            return;
        var order = await store.OneAsync<PhysicalOrderRow>(PhysicalSql.Order, Args(request.ProductCode, ("Id", sale.OrderId)), token)
            .ConfigureAwait(false);
        if (order is null || sale.Status != "Approved" || sale.OperatorId is null || sale.ReceiptRef is null
            || sale.OperatorId == sale.ApplicantId || sale.ApplicantId != order.UserId
            || sale.Disposition is not ("Intercepted" or "Resellable" or "Damaged")
            || sale.UnitNo < 1 || sale.UnitNo > order.Quantity)
            throw new InvalidOperationException("mall.physical_refund.invalid_source");

        bool Admitted() => products.MaintenanceScopes().Any(s => s.TenantId == request.TenantId
            && s.ProductCode == request.ProductCode && s.Version == order.AdmissionVersion && s.Users.Contains(order.UserId));
        if (!Admitted() || await members.FindActiveTenantMemberAsync(order.UserId, token).ConfigureAwait(false) is null)
            throw new InvalidOperationException("mall.physical_refund.denied");
        var wallet = new MallWallet(request.TenantId, request.ProductCode, order.UserId, order.AdmissionVersion, Admitted);
        await ledger.RefundUnitAsync(new(wallet, order.ProgramId, order.Id, checked(order.UnitPrice * order.Quantity)),
            order.EvidenceId, sale.UnitNo, sale.Id, token).ConfigureAwait(false);

        try
        {
            await transaction.ExecuteAsync(async ct =>
            {
                var product = request.ProductCode;
                await store.WriteAsync(PhysicalSql.TouchFulfillment, Args(product, ("Id", order.Id)), ct).ConfigureAwait(false);
                await store.WriteAsync(PhysicalSaleSql.Settle, Args(product, ("Id", sale.Id), ("OrderId", order.Id)), ct).ConfigureAwait(false);
                await store.WriteAsync(PhysicalSaleSql.CloseUnitRefund, Args(product, ("OrderId", order.Id),
                    ("UnitNo", sale.UnitNo)), ct).ConfigureAwait(false);
                if (sale.Disposition == "Intercepted")
                    await store.WriteAsync(PhysicalSql.Release, Args(product, ("Id", order.SkuId), ("Quantity", 1)), ct).ConfigureAwait(false);
                else
                    await store.WriteAsync(PhysicalSaleSql.ReturnStock, Args(product, ("Id", order.SkuId),
                        ("Damaged", sale.Disposition == "Damaged" ? 1 : 0)), ct).ConfigureAwait(false);

                var orderArgs = Args(product, ("OrderId", order.Id));
                if (await store.OneAsync<long>(PhysicalSql.OpenUnits, orderArgs, ct).ConfigureAwait(false) == 0)
                {
                    var fullyRefunded = await store.OneAsync<long>(PhysicalSql.NonRefundedUnits, orderArgs, ct).ConfigureAwait(false) == 0;
                    await store.WriteAsync(PhysicalSql.Complete, Args(product, ("Id", order.Id),
                        ("SlotId", fullyRefunded ? order.Id : order.UserId)), ct).ConfigureAwait(false);
                }
                if (!Admitted())
                    throw new InvalidOperationException("mall.physical_refund.admission_changed");
                return true;
            }, token).ConfigureAwait(false);
        }
        catch (MallConflictException)
        {
            if (await store.OneAsync<PhysicalSaleRow>(PhysicalSaleSql.Find, saleKey, token).ConfigureAwait(false) is not { Status: "Settled" })
                throw;
        }
    }
}
