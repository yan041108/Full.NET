using System.Globalization;
using Full.NET.Abstractions.Ids;
using Full.NET.Abstractions.Messaging;
using Full.NET.Abstractions.Results;
using Full.NET.Abstractions.Time;
using Full.NET.Data.Abstractions;
using Full.NET.Messaging.Abstractions;
using Full.NET.Modules.Growth.Domain;
using Full.NET.Modules.Growth.Persistence;
using Full.NET.Modules.Identity.Contracts;
using Full.NET.Modules.Points.Contracts;
using Microsoft.Extensions.Configuration;

namespace Full.NET.Modules.Growth.Features;

internal sealed class IncentiveOptions(IConfiguration configuration)
{
    internal bool Enabled(Guid tenant, string product, string flag) =>
        bool.TryParse(configuration[$"FullNet:Growth:Incentives:{tenant:N}:{product}:{flag}Enabled"], out var enabled) && enabled;
}

internal sealed record GrowthProgress(string Experience, int Level, string[] Achievements);
internal sealed record ContributionInput(Guid SourceId, Guid UserId, string Kind);
internal sealed record ContributionDecision(bool Approve);
internal sealed record ContributionItem(Guid Id, Guid ProgramId, Guid SourceId, Guid UserId, string Kind, string Amount,
    string Status, Guid AuthorId, Guid? ReviewerId, DateTimeOffset CreatedAtUtc, DateTimeOffset? ReviewedAtUtc);

/// <summary>贡献录入与裁决由独立操作员负责。积分通过原件 Outbox 提交，成长值由 Growth 自主管理。</summary>
internal sealed class AdvancedIncentives(IncentiveStore store, GrowthSettlement gate, ICommandTransaction transaction,
    IOutboxWriter outbox, ITenantMemberSelectionDirectory members, IncentiveOptions options, IClock clock, IIdGenerator ids)
{
    private static (int Points, int Experience) Award(string? kind) => kind switch
    {
        "Correction" => (20, 5),
        "Suggestion" => (30, 10),
        "LicensedCourse" => (100, 20),
        _ => (0, 0)
    };

    private static Result<T> Missing<T>() =>
        Result<T>.Failure(new("growth.incentive.unavailable", "Incentive unavailable.", ErrorType.NotFound));

    private static Result<T> Invalid<T>() =>
        Result<T>.Failure(new("growth.incentive.invalid", "Invalid incentive evidence.", ErrorType.Validation));

    private static Result<T> Conflict<T>() =>
        Result<T>.Failure(new("growth.incentive.changed", "Refresh the incentive.", ErrorType.Conflict));

    private static ContributionItem Item(ContributionRow row) => new(row.Id, row.ProgramId, row.SourceId, row.UserId, row.Kind,
        row.Amount.ToString(CultureInfo.InvariantCulture), row.Status, row.AuthorId, row.ReviewerId, row.CreatedAtUtc, row.ReviewedAtUtc);

    private bool Enabled(Participant actor) =>
        actor.StillAdmitted() && options.Enabled(actor.Access.TenantId, actor.Access.ProductCode, "Contributions");

    internal async Task<Result<GrowthProgress>> ProgressAsync(ProductActor actor, CancellationToken token)
    {
        if (!actor.StillAdmitted() || !options.Enabled(actor.Access.TenantId, actor.Access.ProductCode, "Levels"))
            return Missing<GrowthProgress>();
        var value = await store.ExperienceAsync(actor.Access.ProductCode, actor.Binding.UserId, token).ConfigureAwait(false) ?? 0;
        if (!actor.StillAdmitted())
            return Missing<GrowthProgress>();
        var badges = new List<string>(3);
        if (value >= 1) badges.Add("first-activity");
        if (value >= 10) badges.Add("active-member");
        if (value >= 30) badges.Add("dedicated-member");
        return Result<GrowthProgress>.Success(new(value.ToString(CultureInfo.InvariantCulture),
            value >= 30 ? 3 : value >= 10 ? 2 : 1, badges.ToArray()));
    }

    internal async Task<Result<ContributionItem[]>> ListAsync(Participant actor, int page, CancellationToken token)
    {
        if (page is < 1 or > 1_000)
            return Invalid<ContributionItem[]>();
        if (!actor.StillAdmitted())
            return Missing<ContributionItem[]>();
        var rows = await store.ListAsync(actor.Access.ProductCode, actor.Plan.Id, (page - 1) * 20, token).ConfigureAwait(false);
        return actor.StillAdmitted() ? Result<ContributionItem[]>.Success(rows.Select(Item).ToArray()) : Missing<ContributionItem[]>();
    }

    internal async Task<Result<ContributionItem>> SubmitAsync(Participant actor, ContributionInput input, CancellationToken token)
    {
        var (points, _) = Award(input.Kind);
        if (input.SourceId == Guid.Empty || input.UserId == Guid.Empty || points == 0)
            return Invalid<ContributionItem>();
        if (!Enabled(actor))
            return Missing<ContributionItem>();
        var (product, program) = (actor.Access.ProductCode, actor.Plan.Id);
        var author = actor.Binding.UserId;
        Result<ContributionItem> Replay(ContributionRow row) =>
            row.AuthorId == author && row.UserId == input.UserId && row.Kind == input.Kind && actor.StillAdmitted()
                ? Result<ContributionItem>.Success(Item(row)) : Conflict<ContributionItem>();
        if (await store.SourceAsync(product, input.SourceId, token).ConfigureAwait(false) is { } prior)
            return Replay(prior);
        if (!actor.Plan.Accepting || !actor.Access.Users.Contains(input.UserId)
            || await members.FindActiveTenantMemberAsync(input.UserId, token).ConfigureAwait(false) is null)
            return Missing<ContributionItem>();
        await gate.PrepareAsync(product, program, token).ConfigureAwait(false);
        var now = clock.UtcNow;
        var record = new ContributionRow(ids.NewId(), actor.Access.TenantId, product, program, input.UserId, input.SourceId,
            input.Kind, author, null, actor.Access.Version, CheckinRules.Key(DateOnly.FromDateTime(now.UtcDateTime)),
            points, "Reviewing", null, now, null);
        try
        {
            return await transaction.ExecuteResultAsync(async ct =>
            {
                if (!Enabled(actor) || !await gate.EnterAsync(product, program, actor.Plan.Version, ct).ConfigureAwait(false)
                    || await store.InsertAsync(record, ct).ConfigureAwait(false) != 1 || !Enabled(actor))
                    return Conflict<ContributionItem>();
                return Result<ContributionItem>.Success(Item(record));
            }, token).ConfigureAwait(false);
        }
        catch (DataCommandException exception) when (exception.Kind == DataCommandFailureKind.UniqueConstraint)
        {
            return await store.SourceAsync(product, input.SourceId, token).ConfigureAwait(false) is { } winner
                ? Replay(winner) : Conflict<ContributionItem>();
        }
    }

    internal async Task<Result<ContributionItem>> DecideAsync(Participant actor, Guid id, ContributionDecision input,
        CancellationToken token)
    {
        var product = actor.Access.ProductCode;
        var reviewer = actor.Binding.UserId;
        var row = await store.FindAsync(product, id, token).ConfigureAwait(false);
        if (!actor.StillAdmitted() || row is null || row.ProgramId != actor.Plan.Id || row.AdmissionVersion != actor.Access.Version)
            return Missing<ContributionItem>();
        if (row.AuthorId == reviewer || row.UserId == reviewer)
            return Conflict<ContributionItem>();
        if (row.Status != "Reviewing")
        {
            var originalApproval = row.GrantId.HasValue || row.Status == "Submitted";
            return row.ReviewerId == reviewer && originalApproval == input.Approve
                ? Result<ContributionItem>.Success(Item(row)) : Conflict<ContributionItem>();
        }
        var levels = options.Enabled(actor.Access.TenantId, product, "Levels");
        if (input.Approve)
        {
            if (!actor.Plan.Accepting || !actor.Access.Users.Contains(row.UserId)
                || await members.FindActiveTenantMemberAsync(row.UserId, token).ConfigureAwait(false) is null)
                return Conflict<ContributionItem>();
            if (levels)
                await store.PrepareAsync(product, row.UserId, ids.NewId(), token).ConfigureAwait(false);
        }
        await gate.PrepareAsync(product, row.ProgramId, token).ConfigureAwait(false);
        var next = input.Approve ? "Submitted" : "Rejected";
        var now = clock.UtcNow;
        return await transaction.ExecuteResultAsync(async ct =>
        {
            if (!actor.StillAdmitted() || !await gate.EnterAsync(product, row.ProgramId, actor.Plan.Version, ct).ConfigureAwait(false)
                || await store.DecideAsync(row, reviewer, next, now, ct).ConfigureAwait(false) != 1)
                return Conflict<ContributionItem>();
            if (input.Approve)
            {
                if (levels)
                    await store.TouchAsync(product, row.UserId, Award(row.Kind).Experience, ct).ConfigureAwait(false);
                await outbox.AddAsync(GrowthRewardEvents.Requested, 1, row.Reward(),
                    IntegrationEventMetadata.Create(row.Id.ToString("D"), "fullnet.growth"), ct).ConfigureAwait(false);
            }
            return actor.StillAdmitted()
                ? Result<ContributionItem>.Success(Item(row with { ReviewerId = reviewer, Status = next, ReviewedAtUtc = now }))
                : Conflict<ContributionItem>();
        }, token).ConfigureAwait(false);
    }
}
