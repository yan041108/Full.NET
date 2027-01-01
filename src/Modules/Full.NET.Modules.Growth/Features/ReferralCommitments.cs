using System.Globalization;
using Full.NET.Abstractions.Results;
using Full.NET.Abstractions.Time;
using Full.NET.Data.Abstractions;
using Full.NET.Messaging.Abstractions;
using Full.NET.Modules.Growth.Persistence;
using Full.NET.Modules.Points.Contracts;
using Full.NET.Modules.Tenancy.Contracts;
using Microsoft.Extensions.Configuration;
using static Full.NET.Modules.Growth.Persistence.PromoterStore;

namespace Full.NET.Modules.Growth.Features;

internal sealed record ReferralCampaignPolicy(Guid CampaignId, Guid ProgramId, DateTimeOffset StartsAtUtc,
    DateTimeOffset EndsAtUtc, long InviterPoints, long RecipientPoints, long InviterBudget, long RecipientBudget);
internal sealed record ReferralBudgetDetail(Guid Id, Guid ProgramId, Guid CampaignId, string Status,
    string InviterPoints, string RecipientPoints, DateTimeOffset HoldUntilUtc);
internal sealed record ReferralSettlementDetail(string InviterIssued, string RecipientIssued,
    string InviterReleased, string RecipientReleased, DateTimeOffset SettledAtUtc);
internal sealed record ReferralInstallmentDetail(string InviterIssued, string RecipientIssued);

/// <summary>固定试点的活动版本，写入归属事务后，积分侧只能按保存的原始额度处理。</summary>
internal sealed class ReferralCommitments(PromoterStore store, IConfiguration configuration, IClock clock,
    IPointsProgramReader programs, IReferralBudgetReader budgets, IOutboxWriter outbox) : IReferralCommitmentSource
{
    public Task<ReferralCommitment?> ReadAsync(string productCode, Guid bindingId, CancellationToken token) =>
        store.FindAsync<ReferralCommitment>(ReferralCommitmentSql.Read, Args(productCode, ("Id", bindingId)), token);

    private ReferralCampaignPolicy? Current(ProductAdmission product, DateTimeOffset now)
    {
        var entries = configuration.GetSection("FullNet:Growth:ReferralCampaigns").GetChildren()
            .Where(entry => Guid.TryParse(entry["TenantId"], out var id) && id == product.TenantId
                && entry["ProductCode"] == product.ProductCode).Take(2).ToArray();
        if (entries is not [var entry] || !bool.TryParse(entry["Enabled"], out var enabled) || !enabled
            || !Guid.TryParse(entry["CampaignId"], out var campaign) || campaign == Guid.Empty
            || !Guid.TryParse(entry["ProgramId"], out var program) || program == Guid.Empty
            || !Time(entry["StartsAtUtc"], out var starts) || !Time(entry["EndsAtUtc"], out var ends)
            || now < starts || now >= ends
            || !Amount(entry["InviterPoints"], out var inviterPoints) || inviterPoints is < 1 or > 100
            || !Amount(entry["RecipientPoints"], out var recipientPoints) || recipientPoints is < 1 or > 30
            || !Amount(entry["InviterBudget"], out var inviterBudget) || inviterBudget < inviterPoints
            || !Amount(entry["RecipientBudget"], out var recipientBudget) || recipientBudget < recipientPoints)
            return null;
        return new(campaign, program, starts, ends, inviterPoints, recipientPoints, inviterBudget, recipientBudget);
    }

    private static bool Time(string? text, out DateTimeOffset utc) => DateTimeOffset.TryParseExact(text,
        "yyyy-MM-dd'T'HH:mm:ss'Z'", CultureInfo.InvariantCulture, DateTimeStyles.AssumeUniversal, out utc);
    private static bool Amount(string? text, out long amount) => long.TryParse(text, NumberStyles.None, CultureInfo.InvariantCulture, out amount);

    internal async Task<ReferralCampaignPolicy?> PrepareAsync(ProductActor actor, CancellationToken token)
    {
        var policy = Current(actor.Access, clock.UtcNow);
        if (policy is null)
            return null;
        var current = await programs.GetCurrentAsync(actor.Access.ProductCode, actor.Access.Version, token).ConfigureAwait(false);
        return current is { Accepting: true } && current.Id == policy.ProgramId && actor.StillAdmitted() ? policy : null;
    }

    internal async Task<bool> AppendAsync(ProductActor actor, ReferralCampaignPolicy? policy, Guid bindingId,
        ReferralLinkEvidence link, DateTimeOffset now, CancellationToken token)
    {
        if (policy is null || Current(actor.Access, now) != policy)
            return false;
        var utc = now.ToUniversalTime();
        var product = actor.Access.ProductCode;
        var day = utc.Year * 10000 + utc.Month * 100 + utc.Day;
        if (!await store.WriteAsync(ReferralCommitmentSql.Insert, Args(product, ("Id", bindingId),
            ("ProgramId", policy.ProgramId), ("CampaignId", policy.CampaignId), ("InviterId", link.UserId),
            ("RecipientId", actor.Binding.UserId), ("InviterParticipantId", link.ParticipantId),
            ("AdmissionVersion", actor.Access.Version), ("ActivityDay", day), ("HoldUntilUtc", utc.AddDays(10)),
            ("InviterPoints", policy.InviterPoints), ("RecipientPoints", policy.RecipientPoints),
            ("InviterBudget", policy.InviterBudget), ("RecipientBudget", policy.RecipientBudget)), token).ConfigureAwait(false))
            throw new InvalidOperationException("Referral budget origin was not saved.");

        await outbox.AddAsync(ReferralBudgetRequested.Type, 1,
            new ReferralBudgetRequested(actor.Access.TenantId, product, bindingId),
            IntegrationEventMetadata.Create(bindingId.ToString("D"), "fullnet.growth"), token).ConfigureAwait(false);
        return true;
    }

    private async Task<string> StatusAsync(ReferralCommitment item, CancellationToken token) =>
        await budgets.StatusAsync(item, token).ConfigureAwait(false) ?? "Pending";

    internal async Task<string> MineAsync(string productCode, Guid bindingId, CancellationToken token) =>
        await ReadAsync(productCode, bindingId, token).ConfigureAwait(false) is { } item
            ? await StatusAsync(item, token).ConfigureAwait(false) : "NotOffered";

    internal async Task<ReferralSettlementDetail?> SettlementAsync(string product, Guid id, CancellationToken token)
    {
        var item = await ReadAsync(product, id, token).ConfigureAwait(false);
        if (item is null || await budgets.SettlementAsync(item, token).ConfigureAwait(false) is not { } receipt)
            return null;
        return new(Format(receipt.InviterIssued), Format(receipt.RecipientIssued),
            Format(item.InviterPoints - receipt.InviterIssued), Format(item.RecipientPoints - receipt.RecipientIssued), receipt.SettledAtUtc);
    }

    internal async Task<ReferralInstallmentDetail?> InstallmentsAsync(string product, Guid id, CancellationToken token)
    {
        var item = await ReadAsync(product, id, token).ConfigureAwait(false);
        if (item is null || await budgets.InstallmentsAsync(item, token).ConfigureAwait(false) is not { } paid
            || paid.InviterIssued + paid.RecipientIssued == 0)
            return null;
        return new(Format(paid.InviterIssued), Format(paid.RecipientIssued));
    }

    private static string Format(long amount) => amount.ToString(CultureInfo.InvariantCulture);

    internal async Task<Result<ReferralBudgetDetail>> DetailAsync(ProductActor actor, Guid id, CancellationToken token)
    {
        var item = id == Guid.Empty ? null : await ReadAsync(actor.Access.ProductCode, id, token).ConfigureAwait(false);
        var status = item is null ? null : await StatusAsync(item, token).ConfigureAwait(false);
        if (!actor.StillAdmitted())
            return Promoters.Denied<ReferralBudgetDetail>();
        if (item is null || status is null)
            return Result<ReferralBudgetDetail>.Failure(new("growth.referral_budget.missing", "Referral budget unavailable.", ErrorType.NotFound));
        return Result<ReferralBudgetDetail>.Success(new(item.Id, item.ProgramId, item.CampaignId, status,
            item.InviterPoints.ToString(CultureInfo.InvariantCulture), item.RecipientPoints.ToString(CultureInfo.InvariantCulture), item.HoldUntilUtc));
    }
}
