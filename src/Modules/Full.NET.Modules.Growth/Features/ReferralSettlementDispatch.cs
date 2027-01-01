using Full.NET.Abstractions.Messaging;
using Full.NET.Abstractions.Tenancy;
using Full.NET.Abstractions.Time;
using Full.NET.Data.Abstractions;
using Full.NET.Messaging.Abstractions;
using Full.NET.Modules.Growth.Persistence;
using Full.NET.Modules.Points.Contracts;
using Full.NET.Modules.Tenancy.Contracts;
using static Full.NET.Modules.Growth.Persistence.PromoterStore;

namespace Full.NET.Modules.Growth.Features;

/// <summary>从封存原件恢复结算投递，标记与 Outbox 同事务提交。消息不覆盖事实和金额。</summary>
internal sealed class ReferralSettlementDispatch(PromoterStore store, ICurrentTenant tenant, ReferralCommitments commitments,
    ICommandTransaction transaction, IOutboxWriter outbox, IClock clock) : IReferralSettlementSource
{
    public async Task<ReferralSettlement?> ReadSettlementAsync(string productCode, Guid bindingId, CancellationToken token)
    {
        var origin = await commitments.ReadAsync(productCode, bindingId, token).ConfigureAwait(false);
        if (origin is null || origin.TenantId != tenant.Id)
            return null;
        var verified = await store.FindAsync<VerifiedReferralObservation>(ReferralObservationSql.Verified,
            Args(productCode, ("Id", bindingId)), token).ConfigureAwait(false);
        if (verified is not { Qualified: 0 or 1 })
            return null;
        var review = await store.FindAsync<ReferralReviewRow>(ReferralCaseSql.Review,
            Args(productCode, ("Id", bindingId)), token).ConfigureAwait(false);
        if (review?.Status == "Pending")
            return null;
        return review?.Status == "Rejected" ? new(origin, false, 0, 0, verified.VerifiedAtUtc)
            : new(origin, verified.Qualified == 1, verified.InviterPoints, verified.RecipientPoints, verified.VerifiedAtUtc);
    }

    internal async Task EnqueueAsync(ProductAdmission product, Func<bool> admitted, CancellationToken token)
    {
        if (tenant.Id != product.TenantId || !admitted())
            return;

        var code = product.ProductCode;
        var ready = await store.ListAsync<Guid>(store.Fetch ? ReferralSettlementDispatchSql.ReadyFetch : ReferralSettlementDispatchSql.ReadyLimit,
            Args(code), token).ConfigureAwait(false);
        foreach (var id in ready)
        {
            if (!admitted())
                return;

            try
            {
                await transaction.ExecuteAsync(async ct =>
                {
                    var key = Args(code, ("Id", id));
                    var review = await store.FindAsync<ReferralReviewRow>(ReferralCaseSql.Review, key, ct).ConfigureAwait(false);
                    if (review?.Status == "Pending")
                        return false;
                    // 灰名单登记和自动投递使用同一绑定主键竞争，只有一方可创建闸门。
                    if (review is null && !await store.WriteAsync(ReferralCaseSql.Automatic, key, ct).ConfigureAwait(false))
                        return false;
                    var now = ReferralAttribution.ToUtcPrecision(clock.UtcNow);
                    if (!await store.WriteAsync(ReferralSettlementDispatchSql.Claim,
                        Args(code, ("Id", id), ("RequestedAtUtc", now)), ct).ConfigureAwait(false))
                        return false;
                    await outbox.AddAsync(ReferralSettlementRequested.Type, 1,
                        new ReferralSettlementRequested(product.TenantId, code, id),
                        IntegrationEventMetadata.Create(id.ToString("D"), "fullnet.growth"), ct).ConfigureAwait(false);
                    return true;
                }, token).ConfigureAwait(false);
            }
            catch (DataCommandException ex) when (ex.Kind == DataCommandFailureKind.UniqueConstraint) { }
        }
    }
}
