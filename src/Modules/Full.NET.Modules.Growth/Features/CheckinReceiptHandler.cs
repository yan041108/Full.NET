using Full.NET.Abstractions.Messaging;
using Full.NET.Abstractions.Tenancy;
using Full.NET.Data.Abstractions;
using Full.NET.Modules.Growth.Persistence;
using Full.NET.Modules.Points.Contracts;

namespace Full.NET.Modules.Growth.Features;

/// <summary>业务键和凭证号同时绑定，允许终态先到。矛盾结果进入 Worker 的重试和死信路径。</summary>
internal sealed class GrowthReceiptHandler(IIntegrationEventSerializer serializer, ICurrentTenant tenant,
    ICommandTransaction transaction, RewardSource store, IPointsProgramReader programs) : IIntegrationEventHandler
{
    public string EventType => GrowthRewardEvents.Changed;
    public int SchemaVersion => 1;
    public IntegrationEventIdempotencyStrategy IdempotencyStrategy => IntegrationEventIdempotencyStrategy.NaturallyIdempotent;

    public async Task HandleAsync(IntegrationEventContext context, ReadOnlyMemory<byte> payload, CancellationToken cancellationToken)
    {
        var receipt = serializer.Deserialize<GrowthReceipt>(payload);
        if (context.MessageType != EventType || context.SchemaVersion != SchemaVersion || context.MessageId == Guid.Empty
            || receipt.TenantId == Guid.Empty || receipt.TenantId != context.TenantId || receipt.TenantId != tenant.Id
            || receipt.GrantId == Guid.Empty || receipt.Status is not ("Pending" or "Approved" or "Rejected" or "NoBudget" or "Unavailable"))
            throw new InvalidOperationException("growth.receipt.invalid");
        // 在本地事务外回查积分原单，拒绝仅凭传输消息声明的到账。
        if (!await programs.VerifyAsync(receipt, cancellationToken).ConfigureAwait(false))
            throw new InvalidOperationException("growth.receipt.unverified");
        await transaction.ExecuteAsync(async ct =>
        {
            var row = await store.FindAsync(receipt.TaskCode, receipt.ProductCode, receipt.RewardId, ct).ConfigureAwait(false);
            if (row is null)
                throw new InvalidOperationException("growth.receipt.mismatch");
            var transition = row.Transition(receipt);
            if (transition == ReceiptTransition.Ignore)
                return true;
            if (transition == ReceiptTransition.Conflict)
                throw new InvalidOperationException("growth.receipt.contradiction");
            if (await store.ApplyAsync(row, receipt, ct).ConfigureAwait(false) != 1)
                throw new InvalidOperationException("growth.receipt.concurrent_change");
            return true;
        }, cancellationToken).ConfigureAwait(false);
    }

    public Task HandleAsync(ReadOnlyMemory<byte> payload, CancellationToken cancellationToken) =>
        throw new InvalidOperationException("growth.receipt.context_required");
}
