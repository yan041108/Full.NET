using System.Text.Json;
using Full.NET.Abstractions.Ids;
using Full.NET.Abstractions.Messaging;
using Full.NET.Abstractions.Tenancy;
using Full.NET.Abstractions.Time;
using Full.NET.Data.Abstractions;
using Full.NET.Messaging.Abstractions;
using Full.NET.Modules.Growth.Persistence;
using Full.NET.Modules.Growth.Serialization;
using Full.NET.Modules.Points.Contracts;
using Full.NET.Modules.Tenancy.Contracts;
using static Full.NET.Modules.Growth.Persistence.PromoterStore;

namespace Full.NET.Modules.Growth.Features;

/// <summary>从产品连续水位推进累计核验。分次封存、进度与 Outbox 一次提交。</summary>
internal sealed class ReferralInstallments(PromoterStore store, ICurrentTenant tenant, IProductReferralFeed feed,
    ReferralCommitments commitments, IReferralBudgetReader budgets, ICommandTransaction transaction, IOutboxWriter outbox,
    IIdGenerator ids, IClock clock) : IReferralInstallmentSource
{
    internal bool IsManaged(string product) => feed.IsManaged(product);

    internal async Task<ProductReferralCheckpoint?> CheckpointAsync(string product, int version, CancellationToken token) =>
        (await feed.CheckpointsAsync(product, token).ConfigureAwait(false)).SingleOrDefault(x => x.AdmissionVersion == version);

    internal Task<ProductReferralWindow> WindowAsync(string product, ReferralObservationBinding row, DateTimeOffset through, CancellationToken token) =>
        feed.WindowAsync(product, row.AdmissionVersion, row.RecipientId, row.ParticipantId, row.RegisteredAtUtc, through, token);

    private static ProductReferralRisk? FindRisk(ReferralObservationBinding row, ProductReferralWindow window) =>
        window.Risks.Where(risk => risk.OccurredAtUtc >= row.RegisteredAtUtc && risk.ReceivedAtUtc < row.HoldUntilUtc)
            .OrderBy(risk => risk.ReceivedAtUtc).ThenBy(risk => risk.SourceId).FirstOrDefault();

    internal async Task VerifyAsync(ProductAdmission product, Func<bool> admitted, CancellationToken token)
    {
        if (tenant.Id != product.TenantId || !admitted())
            return;
        var code = product.ProductCode;
        var now = ReferralAttribution.ToUtcPrecision(clock.UtcNow);
        foreach (var checkpoint in await feed.CheckpointsAsync(code, token).ConfigureAwait(false))
        {
            if (checkpoint.CompleteThroughUtc > now)
                continue;
            var rows = await store.ListAsync<ReferralObservationBinding>(
                store.Fetch ? ReferralInstallmentSql.DueFetch : ReferralInstallmentSql.DueLimit,
                Args(code, ("AdmissionVersion", checkpoint.AdmissionVersion), ("ThroughUtc", checkpoint.CompleteThroughUtc)),
                token).ConfigureAwait(false);
            foreach (var row in rows)
            {
                if (!admitted())
                    return;
                await EvaluateAsync(code, product.TenantId, row, checkpoint.CompleteThroughUtc, now, admitted, token).ConfigureAwait(false);
            }
        }
    }

    private async Task EvaluateAsync(string code, Guid tenantId, ReferralObservationBinding row, DateTimeOffset through,
        DateTimeOffset now, Func<bool> admitted, CancellationToken token)
    {
        var window = await WindowAsync(code, row, through, token).ConfigureAwait(false);
        var evaluation = ReferralObservationRules.Evaluate(row, window.Milestones, through);
        var risk = FindRisk(row, window);
        var closing = through >= row.HoldUntilUtc;
        var original = await commitments.ReadAsync(code, row.Id, token).ConfigureAwait(false);
        // 只有持有原预占的绑定需要互联网风控暂缓和中途投递。其他归属仍可封存可信进度。
        var reserved = original is not null && await budgets.StatusAsync(original, token).ConfigureAwait(false) == "Reserved";

        try
        {
            await transaction.ExecuteAsync<bool>(async ct =>
            {
                var readKey = Args(code, ("Id", row.Id));
                var prior = await store.FindAsync<ReferralProgressRow>(ReferralInstallmentSql.ReadProgress, readKey, ct).ConfigureAwait(false);
                if (!admitted() || prior?.ThroughUtc >= through)
                    return false;
                var review = await store.FindAsync<ReferralReviewRow>(ReferralCaseSql.Review, readKey, ct).ConfigureAwait(false);
                if (original is not null && risk is not null && review is null)
                {
                    if (!await store.WriteAsync(ReferralInstallmentSql.FlagRisk, Args(code, ("Id", row.Id),
                        ("Reason", $"{risk.Kind}/{risk.SourceId:D}"), ("FlaggedAtUtc", risk.ReceivedAtUtc)), ct).ConfigureAwait(false))
                        throw new InvalidOperationException("growth.referral_progress.risk_write_failed");
                }

                var allowEarly = now < row.HoldUntilUtc && !closing && reserved && evaluation.Qualified
                    && risk is null && review?.Status is not ("Pending" or "Rejected");
                var previousInviter = prior?.InviterTarget ?? 0;
                var previousRecipient = prior?.RecipientTarget ?? 0;
                var publish = allowEarly && (evaluation.InviterPoints > previousInviter || evaluation.RecipientPoints > previousRecipient);
                var inviter = publish ? Math.Max(previousInviter, evaluation.InviterPoints) : previousInviter;
                var recipient = publish ? Math.Max(previousRecipient, evaluation.RecipientPoints) : previousRecipient;
                var progressArgs = Args(code, ("Id", row.Id), ("ThroughUtc", through), ("InviterTarget", inviter), ("RecipientTarget", recipient));
                if (prior is not null)
                    progressArgs.Add("PreviousThroughUtc", prior.ThroughUtc);
                if (!await store.WriteAsync(prior is null ? ReferralInstallmentSql.InsertProgress : ReferralInstallmentSql.Advance,
                    progressArgs, ct).ConfigureAwait(false))
                    throw new ReferralProgressAdvancedException();

                if (closing || publish)
                {
                    var proof = JsonSerializer.Serialize(new ReferralObservationEvidence(through, evaluation.Evidence),
                        GrowthJsonContext.Default.ReferralObservationEvidence);
                    if (closing)
                        await store.WriteAsync(ReferralObservationSql.Seal, Args(code, ("Id", row.Id),
                            ("Qualified", evaluation.Qualified ? 1 : 0), ("MilestoneFlags", evaluation.Flags), ("ActiveDays", evaluation.ActiveDays),
                            ("InviterPoints", evaluation.InviterPoints), ("RecipientPoints", evaluation.RecipientPoints),
                            ("EvidenceJson", proof), ("VerifiedAtUtc", now)), ct).ConfigureAwait(false);
                    else
                        await PublishAsync(code, tenantId, row.Id, inviter, recipient, through, now, proof, ct).ConfigureAwait(false);
                }
                if (!admitted())
                    throw new ReferralProgressAdvancedException();
                return true;
            }, token).ConfigureAwait(false);
        }
        catch (ReferralProgressAdvancedException) { }
        catch (DataCommandException ex) when (ex.Kind == DataCommandFailureKind.UniqueConstraint) { }
    }

    private async Task PublishAsync(string code, Guid tenantId, Guid binding, int inviter, int recipient,
        DateTimeOffset through, DateTimeOffset now, string proof, CancellationToken token)
    {
        var id = ids.NewId();
        if (!await store.WriteAsync(ReferralInstallmentSql.Insert, Args(code, ("Id", id), ("BindingId", binding),
            ("InviterTarget", inviter), ("RecipientTarget", recipient), ("ThroughUtc", through),
            ("VerifiedAtUtc", now), ("EvidenceJson", proof)), token).ConfigureAwait(false))
            throw new InvalidOperationException("growth.referral_progress.installment_write_failed");
        await outbox.AddAsync(ReferralInstallmentRequested.Type, 1, new ReferralInstallmentRequested(tenantId, code, binding, id),
            IntegrationEventMetadata.Create(binding.ToString("D"), "fullnet.growth"), token).ConfigureAwait(false);
    }

    public async Task<ReferralInstallment?> ReadInstallmentAsync(string productCode, Guid bindingId, Guid checkpointId, CancellationToken token)
    {
        var origin = await commitments.ReadAsync(productCode, bindingId, token).ConfigureAwait(false);
        if (origin is null || origin.TenantId != tenant.Id
            || await store.FindAsync<ReferralInstallmentSeal>(ReferralInstallmentSql.Read,
                Args(productCode, ("Id", checkpointId), ("BindingId", bindingId)), token).ConfigureAwait(false) is not { } seal)
            return null;
        var key = Args(productCode, ("Id", bindingId));
        var review = await store.FindAsync<ReferralReviewRow>(ReferralCaseSql.Review, key, token).ConfigureAwait(false);
        var status = review?.Status ?? "Open";
        // 消费可能晚于下一条风险收件。尝试发放前，再确认没有尚未投影到灰名单的新信号。
        if (status is "Open" or "Automatic" && IsManaged(productCode)
            && await CheckpointAsync(productCode, origin.AdmissionVersion, token).ConfigureAwait(false) is { } latest
            && await store.FindAsync<ReferralObservationBinding>(ReferralObservationSql.Read, key, token).ConfigureAwait(false) is { } binding
            && FindRisk(binding, await WindowAsync(productCode, binding, latest.CompleteThroughUtc, token).ConfigureAwait(false)) is not null)
            status = "Pending";
        return new(origin, checkpointId, seal.InviterTarget, seal.RecipientTarget, seal.VerifiedAtUtc, status);
    }

    private sealed class ReferralProgressAdvancedException : Exception;
}
