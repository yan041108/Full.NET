using System.Globalization;
using System.Text.Json;
using Full.NET.Abstractions.Results;
using Full.NET.Abstractions.Tenancy;
using Full.NET.Abstractions.Time;
using Full.NET.Data.Abstractions;
using Full.NET.Modules.Growth.Persistence;
using Full.NET.Modules.Growth.Serialization;
using Full.NET.Modules.Tenancy.Contracts;
using static Full.NET.Modules.Growth.Persistence.PromoterStore;

namespace Full.NET.Modules.Growth.Features;

internal sealed record ReferralObservationDetail(Guid BindingId, string Status, DateTimeOffset FromUtc,
    DateTimeOffset ObserveUntilUtc, DateTimeOffset GraceUntilUtc, DateTimeOffset? VerifiedAtUtc,
    string[] Milestones, int ActiveDays, string InviterCandidatePoints, string RecipientCandidatePoints,
    ReferralSettlementDetail? Settlement, string? ReviewStatus, ReferralInstallmentDetail? Installments);

/// <summary>在 Growth 内封存可信事实，积分发放和释放额度以 Points 实际回执为准。</summary>
internal sealed class ReferralObservations(PromoterStore store, IProductReferralMilestoneSource source, ReferralCommitments commitments,
    ReferralCases cases, ReferralInstallments installments, ICurrentTenant tenant, IClock clock)
{
    internal async Task<Result<ReferralObservationDetail>> ReadAsync(ProductActor actor, Guid bindingId, bool mine, CancellationToken token)
    {
        if (tenant.Id != actor.Access.TenantId || !actor.StillAdmitted())
            return Promoters.Denied<ReferralObservationDetail>();
        var product = actor.Access.ProductCode;
        var key = Args(product, ("Id", bindingId));
        if (mine)
            key.Add("RecipientId", actor.Binding.UserId);
        var row = await store.FindAsync<ReferralObservationBinding>(mine ? ReferralObservationSql.Own : ReferralObservationSql.Read,
            key, token).ConfigureAwait(false);
        if (row is null)
            return Result<ReferralObservationDetail>.Failure(new("growth.referral_observation.missing", "Referral observation unavailable.", ErrorType.NotFound));

        var verified = await store.FindAsync<VerifiedReferralObservation>(ReferralObservationSql.Verified,
            Args(product, ("Id", row.Id)), token).ConfigureAwait(false);
        var detail = verified is null ? await ProvisionalAsync(actor.Access, row, token).ConfigureAwait(false) :
            Detail(row, verified.Qualified == 1 ? "Qualified" : "NotQualified", verified.VerifiedAtUtc,
                verified.MilestoneFlags, verified.ActiveDays, verified.InviterPoints, verified.RecipientPoints);
        var review = await cases.ReviewRowAsync(product, row.Id, token).ConfigureAwait(false);
        if (review?.Status is "Pending" or "Approved" or "Rejected")
            detail = detail with { ReviewStatus = review.Status };
        if (verified is not null)
            detail = detail with { Settlement = await commitments.SettlementAsync(product, row.Id, token).ConfigureAwait(false) };
        detail = detail with { Installments = await commitments.InstallmentsAsync(product, row.Id, token).ConfigureAwait(false) };
        return actor.StillAdmitted() ? Result<ReferralObservationDetail>.Success(detail) : Promoters.Denied<ReferralObservationDetail>();
    }

    private async Task<ReferralObservationDetail> ProvisionalAsync(ProductAdmission product, ReferralObservationBinding row,
        CancellationToken token)
    {
        var now = clock.UtcNow;
        var code = product.ProductCode;
        DateTimeOffset? through;
        IReadOnlyList<ProductReferralMilestone> evidence;
        if (installments.IsManaged(code))
        {
            var checkpoint = await installments.CheckpointAsync(code, row.AdmissionVersion, token).ConfigureAwait(false);
            through = checkpoint is not null && checkpoint.CompleteThroughUtc <= now ? checkpoint.CompleteThroughUtc : null;
            evidence = through.HasValue
                ? (await installments.WindowAsync(code, row, through.Value, token).ConfigureAwait(false)).Milestones : [];
        }
        else
        {
            var feed = Feeds(product, now).SingleOrDefault(x => x.AdmissionVersion == row.AdmissionVersion);
            through = feed?.CompleteThroughUtc;
            evidence = feed?.Facts ?? [];
        }

        var status = through is null ? "AwaitingEvidence" : now < ReferralObservationRules.ObserveUntil(row) ? "Observing"
            : now < row.HoldUntilUtc ? "Grace" : through < row.HoldUntilUtc ? "AwaitingEvidence" : "PendingVerification";
        var result = ReferralObservationRules.Evaluate(row, evidence, now);
        return Detail(row, status, null, result.Flags, result.ActiveDays, result.InviterPoints, result.RecipientPoints);
    }

    private IReadOnlyList<ProductReferralMilestoneFeed> Feeds(ProductAdmission product, DateTimeOffset now) =>
        source.Read(product.ProductCode).Where(feed => feed.TenantId == product.TenantId && feed.ProductCode == product.ProductCode
            && feed.AdmissionVersion > 0 && feed.CompleteThroughUtc <= now)
            .GroupBy(feed => feed.AdmissionVersion).Where(group => group.Take(2).Count() == 1).Select(group => group.First()).ToArray();

    private static ReferralObservationDetail Detail(ReferralObservationBinding row, string status, DateTimeOffset? verifiedAt,
        int flags, int activeDays, int inviter, int recipient) => new(row.Id, status, row.RegisteredAtUtc,
            ReferralObservationRules.ObserveUntil(row), row.HoldUntilUtc, verifiedAt, ReferralObservationRules.Milestones(flags),
            activeDays, inviter.ToString(CultureInfo.InvariantCulture), recipient.ToString(CultureInfo.InvariantCulture), null, null, null);

    internal async Task VerifyDueAsync(ProductAdmission product, Func<bool> admitted, CancellationToken token)
    {
        if (tenant.Id != product.TenantId || !admitted())
            return;

        if (installments.IsManaged(product.ProductCode))
        {
            await installments.VerifyAsync(product, admitted, token).ConfigureAwait(false);
            return;
        }

        var now = ReferralAttribution.ToUtcPrecision(clock.UtcNow);
        foreach (var feed in Feeds(product, now))
        {
            var rows = await store.ListAsync<ReferralObservationBinding>(
                store.Fetch ? ReferralObservationSql.DueFetch : ReferralObservationSql.DueLimit,
                Args(product.ProductCode, ("AdmissionVersion", feed.AdmissionVersion), ("ThroughUtc", feed.CompleteThroughUtc)), token)
                .ConfigureAwait(false);
            var participants = feed.Facts.ToLookup(fact => fact.ParticipantId);
            foreach (var row in rows)
            {
                if (!admitted())
                    return;
                var result = ReferralObservationRules.Evaluate(row, participants[row.ParticipantId], now);
                var evidence = new ReferralObservationEvidence(feed.CompleteThroughUtc, result.Evidence);
                // 主键竞争只允许一个终态提交，重复工作者沿用持久结果。
                try
                {
                    await store.WriteAsync(ReferralObservationSql.Seal, Args(product.ProductCode, ("Id", row.Id),
                        ("Qualified", result.Qualified ? 1 : 0), ("MilestoneFlags", result.Flags), ("ActiveDays", result.ActiveDays),
                        ("InviterPoints", result.InviterPoints), ("RecipientPoints", result.RecipientPoints),
                        ("EvidenceJson", JsonSerializer.Serialize(evidence, GrowthJsonContext.Default.ReferralObservationEvidence)),
                        ("VerifiedAtUtc", now)), token).ConfigureAwait(false);
                }
                catch (DataCommandException ex) when (ex.Kind == DataCommandFailureKind.UniqueConstraint) { }
            }
        }
    }
}
