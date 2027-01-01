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

/// <summary>实物消息只定位原单，个人信息、积分和出库判断均由各自的权威原件提供。</summary>
[MemoryPackable]
internal sealed partial record PhysicalOrderRequested(Guid TenantId, string ProductCode, Guid OrderId)
{
    internal const string Type = "fullnet.mall.physical_order.requested";
}

/// <summary>跨模块扣分采用原单键。确认扣分成功前，任何一次投递都不能开放仓库履约。</summary>
internal sealed class PhysicalOrderHandler(IIntegrationEventSerializer serializer, ICurrentTenant tenant, IProductAdmission products,
    ITenantMemberSelectionDirectory members, IMallLedger ledger, IMallItemLedger itemLedger, MallStore store, ICommandTransaction transaction) : IIntegrationEventHandler
{
    public string EventType => PhysicalOrderRequested.Type;
    public int SchemaVersion => 1;
    public IntegrationEventIdempotencyStrategy IdempotencyStrategy => IntegrationEventIdempotencyStrategy.NaturallyIdempotent;

    public Task HandleAsync(ReadOnlyMemory<byte> payload, CancellationToken cancellationToken) =>
        throw new InvalidOperationException("mall.physical_order.context_required");

    public async Task HandleAsync(IntegrationEventContext context, ReadOnlyMemory<byte> payload, CancellationToken cancellationToken)
    {
        var request = serializer.Deserialize<PhysicalOrderRequested>(payload);
        if (context.MessageId == Guid.Empty || context.MessageType != EventType || context.SchemaVersion != SchemaVersion
            || request.TenantId == Guid.Empty || request.TenantId != tenant.Id || request.TenantId != context.TenantId
            || request.OrderId == Guid.Empty || request.ProductCode is not { Length: > 0 and <= 48 })
            throw new InvalidOperationException("mall.physical_order.invalid");
        var ct = cancellationToken;
        var key = Args(request.ProductCode, ("Id", request.OrderId));
        var order = await store.OneAsync<PhysicalOrderRow>(PhysicalSql.Order, key, ct).ConfigureAwait(false)
            ?? throw new InvalidOperationException("mall.physical_order.missing");
        if (order.Status is "Ready" or "Cancelled" or "Declined" or "Completed")
            return;

        bool Admitted() => products.MaintenanceScopes().Any(s => s.TenantId == request.TenantId
            && s.ProductCode == request.ProductCode && s.Version == order.AdmissionVersion && s.Users.Contains(order.UserId));
        if (!Admitted() || await members.FindActiveTenantMemberAsync(order.UserId, ct).ConfigureAwait(false) is null)
            throw new InvalidOperationException("mall.physical_order.denied");
        var wallet = new MallWallet(request.TenantId, request.ProductCode, order.UserId, order.AdmissionVersion, Admitted);
        var charge = new MallCharge(wallet, order.ProgramId, order.Id, checked(order.UnitPrice * order.Quantity));
        if (order.Status == "Cancelling")
        {
            await ledger.CancelAsync(charge, order.EvidenceId, ct).ConfigureAwait(false);
            await AdvanceAsync(wallet, order, "Cancelled", true, ct).ConfigureAwait(false);
            return;
        }

        if (order.Status == "Pending")
        {
            var held = await ledger.FreezeAsync(charge, ct).ConfigureAwait(false);
            try
            {
                await AdvanceAsync(wallet, order, held ? "Charging" : "Declined", !held, ct).ConfigureAwait(false);
            }
            catch (MallConflictException)
            {
                // 取消先提交时，后到的冻结由取消消息在积分侧关闭。当前消息不能继续扣分。
                var current = await store.OneAsync<PhysicalOrderRow>(PhysicalSql.Order, key, ct).ConfigureAwait(false);
                if (current?.Status is "Cancelling" or "Cancelled")
                    return;
                throw;
            }
            if (!held)
                return;
            order = order with { Status = "Charging" };
        }

        if (order.Status != "Charging")
            throw new InvalidOperationException("mall.physical_order.unknown_state");
        await itemLedger.ConfirmAsync(charge, order.EvidenceId, order.Quantity, ct).ConfigureAwait(false);
        await AdvanceAsync(wallet, order, "Ready", false, ct).ConfigureAwait(false);
    }

    private async Task AdvanceAsync(MallWallet wallet, PhysicalOrderRow order, string next, bool release, CancellationToken token)
    {
        try
        {
            await transaction.ExecuteAsync(async ct =>
            {
                await store.WriteAsync(PhysicalSql.Advance, Args(wallet.ProductCode, ("Id", order.Id), ("Status", order.Status),
                    ("NextStatus", next), ("SlotId", release ? order.Id : order.UserId)), ct).ConfigureAwait(false);
                if (release)
                {
                    // 每件归还与整单终态在同一库存事务提交，未知扣分结果时仍保留预占。
                    await store.WriteAsync(PhysicalSql.Release, Args(wallet.ProductCode, ("Id", order.SkuId),
                        ("Quantity", order.Quantity)), ct).ConfigureAwait(false);
                    for (var unit = 1; unit <= order.Quantity; unit++)
                        await store.WriteAsync(PhysicalSql.CloseUnit, Args(wallet.ProductCode, ("OrderId", order.Id),
                            ("UnitNo", unit)), ct).ConfigureAwait(false);
                }
                if (!wallet.StillAdmitted())
                    throw new InvalidOperationException("mall.physical_order.admission_changed");
                return true;
            }, token).ConfigureAwait(false);
        }
        catch (MallConflictException)
        {
            var current = await store.OneAsync<PhysicalOrderRow>(PhysicalSql.Order, Args(wallet.ProductCode, ("Id", order.Id)),
                token).ConfigureAwait(false);
            if (current?.Status != next)
                throw;
        }
    }
}
