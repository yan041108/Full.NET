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

/// <summary>仅定位商城原件，不能用消息指定受益人、价格或交付结论。</summary>
[MemoryPackable]
internal sealed partial record OrderRequested(Guid TenantId, string ProductCode, Guid OrderId)
{
    internal const string Type = "fullnet.mall.redemption.requested";
}

/// <summary>在各模块自己的事务中逐步推进。Outbox 重投先查原单，不因超时或重复消息释放名额。</summary>
internal sealed class OrderHandler(IIntegrationEventSerializer serializer, ICurrentTenant tenant, IProductAdmission products,
    ITenantMemberSelectionDirectory members, IMallLedger ledger, MallStore store, ICommandTransaction transaction)
    : IIntegrationEventHandler
{
    public string EventType => OrderRequested.Type;
    public int SchemaVersion => 1;
    public IntegrationEventIdempotencyStrategy IdempotencyStrategy => IntegrationEventIdempotencyStrategy.NaturallyIdempotent;

    public Task HandleAsync(ReadOnlyMemory<byte> payload, CancellationToken cancellationToken) =>
        throw new InvalidOperationException("mall.order.context_required");

    public async Task HandleAsync(IntegrationEventContext context, ReadOnlyMemory<byte> payload, CancellationToken cancellationToken)
    {
        var request = serializer.Deserialize<OrderRequested>(payload);
        if (context.TenantId != tenant.Id || context.MessageId == Guid.Empty || context.MessageType != EventType
            || context.SchemaVersion != SchemaVersion || request.TenantId == Guid.Empty || request.TenantId != tenant.Id
            || request.OrderId == Guid.Empty || string.IsNullOrWhiteSpace(request.ProductCode))
            throw new InvalidOperationException("mall.order.invalid");
        var row = await store.OrderAsync(request.ProductCode, request.OrderId, cancellationToken).ConfigureAwait(false);
        if (row is null || row.ProductCode != request.ProductCode || row.TenantId != request.TenantId)
            throw new InvalidOperationException("mall.order.missing");
        if (row.Status is "Unread" or "Completed" or "Declined" or "Cancelled" or "Refunded"
            or "Appealed" or "AppealDenied" or "AppealRefunded")
            return;
        bool Admitted() => products.MaintenanceScopes().Any(s => s.TenantId == row.TenantId && s.ProductCode == row.ProductCode
            && s.Version == row.AdmissionVersion && s.Users.Contains(row.UserId));
        if (!Admitted() || await members.FindActiveTenantMemberAsync(row.UserId, cancellationToken).ConfigureAwait(false) is null)
            throw new InvalidOperationException("mall.order.denied");
        var owner = new MallWallet(row.TenantId, row.ProductCode, row.UserId, row.AdmissionVersion, Admitted);
        var charge = new MallCharge(owner, row.ProgramId, row.Id, row.Price);
        if (row.Status is "Cancelling" or "Refunding" or "AppealRefunding")
        {
            var terminal = row.Status switch
            {
                "AppealRefunding" => "AppealRefunded",
                "Refunding" => "Refunded",
                _ => "Cancelled"
            };
            if (row.Status != "Cancelling")
            {
                // 只从原单所在的产品、账号提取已提交的撤销凭证，消息不能指定退款依据。
                var source = row.Status == "AppealRefunding" ? AppealSql.Approved : MallSql.Revocation;
                var proof = await store.OneAsync<RevocationRow>(source, Args(row.ProductCode,
                    ("OrderId", row.Id), ("UserId", row.UserId)), cancellationToken).ConfigureAwait(false)
                    ?? throw new InvalidOperationException("mall.order.revocation_missing");
                await ledger.RefundAsync(charge, row.EvidenceId, proof.Id, cancellationToken).ConfigureAwait(false);
            }
            else
                await ledger.CancelAsync(charge, row.EvidenceId, cancellationToken).ConfigureAwait(false);
            try
            {
                await AdvanceAsync(row, terminal, Admitted, cancellationToken).ConfigureAwait(false);
            }
            catch (MallConflictException)
            {
                // 多条消息可能并行结算，只有核实另一条已完成同一操作才按幂等成功处理。
                var current = await store.OrderAsync(row.ProductCode, row.Id, cancellationToken).ConfigureAwait(false);
                if (current?.Status != terminal)
                    throw;
            }
            return;
        }
        if (row.Status == "Pending")
        {
            var held = await ledger.FreezeAsync(charge, cancellationToken).ConfigureAwait(false);
            // 订单本身保存唯一权益凭证。先固定交付事实，再据此确认扣款，确认前正文不可读。
            try
            {
                await AdvanceAsync(row, held ? "Granted" : "Declined", Admitted, cancellationToken).ConfigureAwait(false);
            }
            catch (MallConflictException)
            {
                // 若取消先提交，它自己的 Outbox 会负责关闭原单。迟到的冻结不能继续交付。
                var current = await store.OrderAsync(row.ProductCode, row.Id, cancellationToken).ConfigureAwait(false);
                if (current?.Status is "Cancelling" or "Cancelled")
                    return;
                throw;
            }
            if (!held)
                return;
            row = row with { Status = "Granted" };
        }
        if (row.Status != "Granted")
            throw new InvalidOperationException("mall.order.unknown_state");
        await ledger.ConfirmAsync(charge, row.EvidenceId, cancellationToken).ConfigureAwait(false);
        await AdvanceAsync(row, "Unread", Admitted, cancellationToken).ConfigureAwait(false);
    }

    private Task AdvanceAsync(OrderRow row, string next, Func<bool> admitted, CancellationToken token) =>
        transaction.ExecuteAsync(async ct =>
        {
            await store.WriteAsync(MallSql.Advance, Args(row.ProductCode, ("NextStatus", next), ("Status", row.Status),
                ("SlotId", next is "Declined" or "Cancelled" or "Refunded" ? row.Id : row.UserId),
                ("Id", row.Id), ("UserId", row.UserId)), ct).ConfigureAwait(false);
            if (next == "Refunded")
                await store.WriteAsync(MallSql.Restock, Args(row.ProductCode, ("Id", row.SkuId)), ct).ConfigureAwait(false);
            // 已打开的内容无法回收。人工退分保留已售计数和限购，避免反复兑换已使用的内容。
            else if (next is not ("Granted" or "AppealRefunded"))
                await store.WriteAsync(MallSql.Finish, Args(row.ProductCode, ("Id", row.SkuId),
                    ("Units", next == "Unread" ? 1 : 0)), ct).ConfigureAwait(false);
            if (!admitted())
                throw new InvalidOperationException("mall.order.admission_changed");
            return true;
        }, token);
}
