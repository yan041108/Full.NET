using System.Text.Json;
using Full.NET.Abstractions.Ids;
using Full.NET.Abstractions.Messaging;
using Full.NET.Abstractions.Results;
using Full.NET.Abstractions.Time;
using Full.NET.Data.Abstractions;
using Full.NET.Messaging.Abstractions;
using Full.NET.Modules.Growth.Persistence;
using Full.NET.Modules.Growth.Serialization;
using Full.NET.Modules.Points.Contracts;
using Full.NET.Modules.Tenancy.Contracts;
using static Full.NET.Modules.Growth.Persistence.PromoterStore;

namespace Full.NET.Modules.Growth.Features;

internal sealed record ReferralCaseNote(string Reason);
internal sealed record ReferralCaseDecision(string Outcome, string Note);
internal sealed record ReferralReviewDetail(Guid BindingId, string Status, DateTimeOffset ReviewDueAtUtc,
    string? Reason, DateTimeOffset? FlaggedAtUtc, string? Note, DateTimeOffset? ReviewedAtUtc);
internal sealed record ReferralAppealDetail(Guid Id, Guid BindingId, string Status, DateTimeOffset AppealUntilUtc,
    string Reason, DateTimeOffset CreatedAtUtc, string? Note, DateTimeOffset? ReviewedAtUtc,
    int InviterSupplement, int RecipientSupplement, DateTimeOffset? PaidAtUtc);

/// <summary>按原绑定处理独立风控和申诉。审批人员不提供发放金额或受益账号。</summary>
internal sealed class ReferralCases(PromoterStore store, ReferralCommitments commitments, IReferralBudgetReader budgets,
    IReferralAppealReader payments, IProductReferralMilestoneSource facts, ReferralInstallments installments, IIdGenerator ids, IClock clock,
    ICommandTransaction transaction, IOutboxWriter outbox) : IReferralAppealSource
{
    private static DateTimeOffset ReviewDue(ReferralCommitment origin) => origin.HoldUntilUtc.AddDays(7);
    private static DateTimeOffset AppealUntil(ReferralCommitment origin) => origin.HoldUntilUtc.AddDays(14);
    private DateTimeOffset Now() => ReferralAttribution.ToUtcPrecision(clock.UtcNow);

    private static Result<T> Found<T>(T value) => Result<T>.Success(value);
    private static Result<T> Missing<T>() => Result<T>.Failure(new(
        "growth.referral_case.missing", "Referral case unavailable.", ErrorType.NotFound));
    private static Result<T> Invalid<T>() => Result<T>.Failure(new(
        "growth.referral_case.invalid", "Referral case input is invalid.", ErrorType.Validation));
    private static Result<T> Conflict<T>() => Result<T>.Failure(new(
        "growth.referral_case.conflict", "Referral case cannot be changed in its current state.", ErrorType.Conflict));

    private static bool Text(string? value) => !string.IsNullOrWhiteSpace(value) && value.Length <= 240 && !value.Any(char.IsControl);
    private static bool Valid(ReferralCaseDecision input) => input.Outcome is "Approve" or "Reject" && Text(input.Note);
    private static bool Beneficiary(ReferralCommitment origin, Guid user) => origin.InviterId == user || origin.RecipientId == user;

    private Task<ReferralCommitment?> OriginAsync(ProductActor actor, Guid id, CancellationToken token) =>
        actor.StillAdmitted() && id != Guid.Empty
            ? commitments.ReadAsync(actor.Access.ProductCode, id, token) : Task.FromResult<ReferralCommitment?>(null);

    internal Task<ReferralReviewRow?> ReviewRowAsync(string product, Guid binding, CancellationToken token) =>
        store.FindAsync<ReferralReviewRow>(ReferralCaseSql.Review, Args(product, ("Id", binding)), token);

    private Task<ReferralAppealRow?> AppealRowAsync(string product, Guid id, CancellationToken token) =>
        store.FindAsync<ReferralAppealRow>(ReferralCaseSql.AppealById, Args(product, ("Id", id)), token);

    private Task<ReferralAppealRow?> AppealForBindingAsync(ReferralCommitment origin, CancellationToken token) =>
        store.FindAsync<ReferralAppealRow>(ReferralCaseSql.AppealByBinding, Args(origin.ProductCode, ("BindingId", origin.Id)), token);

    private async Task<Result<T>> WriteAsync<T>(ProductActor actor, Func<CancellationToken, Task<Result<T>>> action, CancellationToken token)
    {
        if (!actor.StillAdmitted())
            return Promoters.Denied<T>();
        try
        {
            return await transaction.ExecuteResultAsync(async ct =>
            {
                var result = await action(ct).ConfigureAwait(false);
                return actor.StillAdmitted() ? result : Promoters.Denied<T>();
            }, token).ConfigureAwait(false);
        }
        catch (DataCommandException ex) when (ex.Kind == DataCommandFailureKind.UniqueConstraint)
        {
            return Conflict<T>();
        }
    }

    private ReferralReviewDetail Project(ReferralCommitment origin, ReferralReviewRow? row) =>
        new(origin.Id, row?.Status == "Pending" && Now() >= ReviewDue(origin) ? "Overdue" : row?.Status ?? "Open",
            ReviewDue(origin), row?.Reason, row?.FlaggedAtUtc, row?.Note, row?.ReviewedAtUtc);

    internal async Task<Result<ReferralReviewDetail>> ReviewAsync(ProductActor actor, Guid id, CancellationToken token)
    {
        var origin = await OriginAsync(actor, id, token).ConfigureAwait(false);
        if (origin is null)
            return Missing<ReferralReviewDetail>();
        var row = await ReviewRowAsync(origin.ProductCode, id, token).ConfigureAwait(false);
        return actor.StillAdmitted() ? Found(Project(origin, row)) : Promoters.Denied<ReferralReviewDetail>();
    }

    internal async Task<Result<ReferralReviewDetail>> FlagAsync(ProductActor actor, Guid id, ReferralCaseNote input, CancellationToken token)
    {
        if (!Text(input.Reason))
            return Invalid<ReferralReviewDetail>();
        var origin = await OriginAsync(actor, id, token).ConfigureAwait(false);
        if (origin is null)
            return Missing<ReferralReviewDetail>();
        var user = actor.Binding.UserId;
        if (Beneficiary(origin, user))
            return Promoters.Denied<ReferralReviewDetail>();
        var existing = await ReviewRowAsync(origin.ProductCode, id, token).ConfigureAwait(false);
        if (existing is not null)
            return existing.FlaggedById == user && existing.Reason == input.Reason && actor.StillAdmitted()
                ? Found(Project(origin, existing)) : Conflict<ReferralReviewDetail>();
        var now = Now();
        var budget = await budgets.StatusAsync(origin, token).ConfigureAwait(false);
        if (budget != "Reserved" || now >= ReviewDue(origin))
            return Conflict<ReferralReviewDetail>();

        var result = await WriteAsync<ReferralReviewDetail>(actor, async ct =>
        {
            if (!await store.WriteAsync(ReferralCaseSql.Flag, Args(origin.ProductCode, ("Id", id), ("ActorId", user),
                ("Reason", input.Reason), ("Now", now)), ct).ConfigureAwait(false))
                return Conflict<ReferralReviewDetail>();
            return Found(Project(origin, new("Pending", user, input.Reason, now, null, null, null)));
        }, token).ConfigureAwait(false);
        if (result.IsSuccess)
            return result;
        var prior = await ReviewRowAsync(origin.ProductCode, id, token).ConfigureAwait(false);
        return prior is not null && prior.FlaggedById == user && prior.Reason == input.Reason && actor.StillAdmitted()
            ? Found(Project(origin, prior)) : result;
    }

    internal async Task<Result<ReferralReviewDetail>> DecideReviewAsync(ProductActor actor, Guid id,
        ReferralCaseDecision input, CancellationToken token)
    {
        if (!Valid(input))
            return Invalid<ReferralReviewDetail>();
        var origin = await OriginAsync(actor, id, token).ConfigureAwait(false);
        if (origin is null)
            return Missing<ReferralReviewDetail>();
        var code = origin.ProductCode;
        var user = actor.Binding.UserId;
        var prior = await ReviewRowAsync(code, id, token).ConfigureAwait(false);
        if (Beneficiary(origin, user) || prior?.FlaggedById == user)
            return Promoters.Denied<ReferralReviewDetail>();
        if (prior is null || await VerifiedAsync(origin, token).ConfigureAwait(false) is null)
            return Conflict<ReferralReviewDetail>();

        var status = input.Outcome == "Approve" ? "Approved" : "Rejected";
        var now = Now();
        var result = await WriteAsync<ReferralReviewDetail>(actor, async ct =>
        {
            if (!await store.WriteAsync(ReferralCaseSql.DecideReview, Args(code, ("Id", id), ("Status", status),
                ("ReviewerId", user), ("Note", input.Note), ("Now", now)), ct).ConfigureAwait(false))
                return Conflict<ReferralReviewDetail>();
            return Found(Project(origin, prior with { Status = status, ReviewerId = user, Note = input.Note, ReviewedAtUtc = now }));
        }, token).ConfigureAwait(false);
        if (result.IsSuccess)
            return result;
        var winner = await ReviewRowAsync(code, id, token).ConfigureAwait(false);
        return winner is not null && winner.Status == status && winner.ReviewerId == user && winner.Note == input.Note && actor.StillAdmitted()
            ? Found(Project(origin, winner)) : result;
    }

    private async Task<ReferralAppealDetail> AppealDetailAsync(ReferralCommitment origin, ReferralAppealRow row, CancellationToken token)
    {
        var payment = row.Status == "Approved"
            ? await payments.ReadPaymentAsync(origin, row.Id, token).ConfigureAwait(false) : null;
        return new(row.Id, origin.Id, payment?.Status ?? row.Status, AppealUntil(origin), row.Reason, row.CreatedAtUtc,
            row.Note, row.ReviewedAtUtc, payment?.InviterPoints ?? 0, payment?.RecipientPoints ?? 0, payment?.PaidAtUtc);
    }

    internal async Task<Result<ReferralAppealDetail>> AppealAsync(ProductActor actor, Guid binding, bool mine, CancellationToken token)
    {
        var origin = await OriginAsync(actor, binding, token).ConfigureAwait(false);
        if (origin is null || (mine && !Beneficiary(origin, actor.Binding.UserId))
            || await AppealForBindingAsync(origin, token).ConfigureAwait(false) is not { } row
            || (mine && row.UserId != actor.Binding.UserId))
            return Missing<ReferralAppealDetail>();
        var result = await AppealDetailAsync(origin, row, token).ConfigureAwait(false);
        return actor.StillAdmitted() ? Found(result) : Promoters.Denied<ReferralAppealDetail>();
    }

    internal async Task<Result<ReferralAppealDetail>> SubmitAppealAsync(ProductActor actor, Guid binding,
        ReferralCaseNote input, CancellationToken token)
    {
        if (!Text(input.Reason))
            return Invalid<ReferralAppealDetail>();
        var origin = await OriginAsync(actor, binding, token).ConfigureAwait(false);
        var user = actor.Binding.UserId;
        if (origin is null || !Beneficiary(origin, user))
            return Missing<ReferralAppealDetail>();

        async Task<Result<ReferralAppealDetail>> Replay(ReferralAppealRow row)
        {
            if (row.UserId != user || row.Reason != input.Reason)
                return Conflict<ReferralAppealDetail>();
            var detail = await AppealDetailAsync(origin, row, token).ConfigureAwait(false);
            return actor.StillAdmitted() ? Found(detail) : Promoters.Denied<ReferralAppealDetail>();
        }

        if (await AppealForBindingAsync(origin, token).ConfigureAwait(false) is { } prior)
            return await Replay(prior).ConfigureAwait(false);
        var now = Now();
        if (now >= AppealUntil(origin) || await budgets.SettlementAsync(origin, token).ConfigureAwait(false) is null)
            return Conflict<ReferralAppealDetail>();

        var id = ids.NewId();
        var result = await WriteAsync<ReferralAppealDetail>(actor, async ct =>
        {
            if (Now() >= AppealUntil(origin))
                return Conflict<ReferralAppealDetail>();
            if (!await store.WriteAsync(ReferralCaseSql.CreateAppeal, Args(origin.ProductCode, ("Id", id),
                ("BindingId", origin.Id), ("UserId", user), ("Reason", input.Reason), ("Now", now)), ct).ConfigureAwait(false))
                return Conflict<ReferralAppealDetail>();
            return Found(new ReferralAppealDetail(id, origin.Id, "Pending", AppealUntil(origin), input.Reason, now, null, null, 0, 0, null));
        }, token).ConfigureAwait(false);
        return !result.IsSuccess && await AppealForBindingAsync(origin, token).ConfigureAwait(false) is { } winner
            ? await Replay(winner).ConfigureAwait(false) : result;
    }

    internal async Task<Result<ReferralAppealDetail>> DecideAppealAsync(ProductActor actor, Guid id,
        ReferralCaseDecision input, CancellationToken token)
    {
        if (!Valid(input))
            return Invalid<ReferralAppealDetail>();
        var code = actor.Access.ProductCode;
        if (!actor.StillAdmitted() || await AppealRowAsync(code, id, token).ConfigureAwait(false) is not { } row
            || await OriginAsync(actor, row.BindingId, token).ConfigureAwait(false) is not { } origin)
            return Missing<ReferralAppealDetail>();
        var user = actor.Binding.UserId;
        var review = await ReviewRowAsync(code, origin.Id, token).ConfigureAwait(false);
        if (Beneficiary(origin, user) || review?.FlaggedById == user || review?.ReviewerId == user)
            return Promoters.Denied<ReferralAppealDetail>();

        var status = input.Outcome == "Approve" ? "Approved" : "Rejected";
        bool IsReplay(ReferralAppealRow prior) =>
            prior.Status == status && prior.ReviewerId == user && prior.Note == input.Note;
        if (row.Status != "Pending")
        {
            var detail = IsReplay(row) ? await AppealDetailAsync(origin, row, token).ConfigureAwait(false) : null;
            return detail is not null && actor.StillAdmitted() ? Found(detail) : Conflict<ReferralAppealDetail>();
        }

        var now = Now();
        var inviter = 0;
        var recipient = 0;
        string? evidenceJson = null;
        if (status == "Approved")
        {
            var original = await budgets.SettlementAsync(origin, token).ConfigureAwait(false);
            var evidence = await EvaluateAppealAsync(origin, now, token).ConfigureAwait(false);
            if (original is null || evidence is null || !evidence.Value.Result.Qualified
                || (evidence.Value.Result.InviterPoints <= original.InviterIssued && evidence.Value.Result.RecipientPoints <= original.RecipientIssued))
                return Conflict<ReferralAppealDetail>();
            inviter = (int)Math.Max(original.InviterIssued, evidence.Value.Result.InviterPoints);
            recipient = (int)Math.Max(original.RecipientIssued, evidence.Value.Result.RecipientPoints);
            evidenceJson = JsonSerializer.Serialize(new ReferralObservationEvidence(evidence.Value.Through, evidence.Value.Result.Evidence),
                GrowthJsonContext.Default.ReferralObservationEvidence);
        }

        var result = await WriteAsync<bool>(actor, async ct =>
        {
            if (!await store.WriteAsync(ReferralCaseSql.DecideAppeal, Args(code, ("Id", id), ("Status", status),
                ("ReviewerId", user), ("Note", input.Note), ("Now", now), ("InviterEntitled", inviter),
                ("RecipientEntitled", recipient), ("EvidenceJson", evidenceJson)), ct).ConfigureAwait(false))
                return Conflict<bool>();
            if (status == "Approved")
                await outbox.AddAsync(ReferralAppealApproved.Type, 1, new ReferralAppealApproved(origin.TenantId, code, id),
                    IntegrationEventMetadata.Create(origin.Id.ToString("D"), "fullnet.growth"), ct).ConfigureAwait(false);
            return Found(true);
        }, token).ConfigureAwait(false);
        var winner = await AppealRowAsync(code, id, token).ConfigureAwait(false);
        if (winner is null || (!result.IsSuccess && !IsReplay(winner)) || !actor.StillAdmitted())
            return Conflict<ReferralAppealDetail>();
        var response = await AppealDetailAsync(origin, winner, token).ConfigureAwait(false);
        return actor.StillAdmitted() ? Found(response) : Promoters.Denied<ReferralAppealDetail>();
    }

    private Task<VerifiedReferralObservation?> VerifiedAsync(ReferralCommitment origin, CancellationToken token) =>
        store.FindAsync<VerifiedReferralObservation>(ReferralObservationSql.Verified, Args(origin.ProductCode, ("Id", origin.Id)), token);

    private async Task<(DateTimeOffset Through, ReferralMilestoneEvaluation Result)?> EvaluateAppealAsync(
        ReferralCommitment origin, DateTimeOffset now, CancellationToken token)
    {
        var binding = await store.FindAsync<ReferralObservationBinding>(ReferralObservationSql.Read,
            Args(origin.ProductCode, ("Id", origin.Id)), token).ConfigureAwait(false);
        var json = await store.FindAsync<string>(ReferralCaseSql.SealedProof, Args(origin.ProductCode, ("Id", origin.Id)), token)
            .ConfigureAwait(false);
        if (binding is null || json is null)
            return null;
        var sealedEvidence = JsonSerializer.Deserialize(json, GrowthJsonContext.Default.ReferralObservationEvidence);
        if (sealedEvidence is null)
            return null;
        var code = origin.ProductCode;
        DateTimeOffset through;
        IReadOnlyList<ProductReferralMilestone> incoming;
        if (installments.IsManaged(code))
        {
            var checkpoint = await installments.CheckpointAsync(code, origin.AdmissionVersion, token).ConfigureAwait(false);
            if (checkpoint is null || checkpoint.CompleteThroughUtc < sealedEvidence.CompleteThroughUtc || checkpoint.CompleteThroughUtc > now)
                return null;
            through = checkpoint.CompleteThroughUtc;
            incoming = (await installments.WindowAsync(code, binding, through, token).ConfigureAwait(false)).Milestones;
        }
        else
        {
            var feeds = facts.Read(code).Where(feed => feed.TenantId == origin.TenantId && feed.ProductCode == code
                && feed.AdmissionVersion == origin.AdmissionVersion && feed.CompleteThroughUtc >= sealedEvidence.CompleteThroughUtc
                && feed.CompleteThroughUtc <= now).Take(2).ToArray();
            if (feeds is not [var feed])
                return null;
            through = feed.CompleteThroughUtc;
            incoming = feed.Facts;
        }

        // 保留已封存的入选原件。申诉补入原观察期内发生且在申诉窗内可信收件的事实。
        var basis = sealedEvidence.Facts.Select(fact => new ProductReferralMilestone(fact.Id, binding.RecipientId,
            binding.ParticipantId, Enum.Parse<ProductReferralMilestoneKind>(fact.Kind), fact.OccurredAtUtc, fact.ReceivedAtUtc));
        var verifiedFacts = basis.Concat(incoming.Where(fact => fact.UserId == binding.RecipientId
            && fact.ParticipantId == binding.ParticipantId && fact.ReceivedAtUtc <= through))
            .GroupBy(fact => fact.Id).Select(group => group.Distinct().Take(2).ToArray()).ToArray();
        if (verifiedFacts.Any(group => group.Length != 1))
            return null;
        var evaluation = ReferralObservationRules.Evaluate(binding with { HoldUntilUtc = AppealUntil(origin) },
            verifiedFacts.Select(group => group[0]), now);
        return (through, evaluation);
    }

    public Task<IReadOnlyList<Guid>> ReadArchiveAppealsAsync(string productCode, Guid programId, Guid? afterId, CancellationToken token) =>
        store.ListAsync<Guid>(store.Fetch ? ReferralCaseSql.ArchiveFetch : ReferralCaseSql.ArchiveLimit,
            Args(productCode, ("ProgramId", programId), ("AfterId", afterId)), token);

    public async Task<ReferralAppealAward?> ReadApprovedAsync(string productCode, Guid appealId, CancellationToken token)
    {
        var row = await AppealRowAsync(productCode, appealId, token).ConfigureAwait(false);
        if (row is not { Status: "Approved", ReviewedAtUtc: { } decided, ReviewerId: { } reviewer }
            || await commitments.ReadAsync(productCode, row.BindingId, token).ConfigureAwait(false) is not { } origin
            || !Beneficiary(origin, row.UserId) || Beneficiary(origin, reviewer))
            return null;
        return new(origin, row.Id, row.InviterEntitled, row.RecipientEntitled, decided);
    }
}
