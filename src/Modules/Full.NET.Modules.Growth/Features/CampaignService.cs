using System.Globalization;
using Full.NET.Abstractions.Ids;
using Full.NET.Abstractions.Messaging;
using Full.NET.Abstractions.Results;
using Full.NET.Abstractions.Time;
using Full.NET.Data.Abstractions;
using Full.NET.Modules.Growth.Persistence;
using Full.NET.Modules.Points.Contracts;

namespace Full.NET.Modules.Growth.Features;

internal sealed record CampaignDraft(Guid RequestId, Guid ProgramId, int SourceVersion,
    string StartsAtUtc, string EndsAtUtc, string LoginAmount, string WorkflowAmount, string BudgetLimit, Guid? LearningCourseId = null,
    string? RegionCode = null, string StackingMode = "Independent");
internal sealed record CampaignCommand(Guid ProgramId, int VersionNo);
internal sealed record CampaignReview(Guid ProgramId, int VersionNo, bool? Approve);
internal sealed record CampaignSource(int Version, string TimeZoneId, DateTimeOffset FromUtc, DateTimeOffset UntilUtc,
    string? LoginClient, Guid? WorkflowVersionId, string? BusinessType, Guid? LearningCourseId, string[] AllowedRegions);
internal sealed record CampaignItem(Guid Id, Guid ProgramId, int VersionNo, int SourceVersion, string TimeZoneId,
    string? LoginClient, Guid? WorkflowVersionId, string? BusinessType, DateTimeOffset StartsAtUtc,
    DateTimeOffset EndsAtUtc, string LoginAmount, string WorkflowAmount, string Status, Guid CreatedById,
    DateTimeOffset CreatedAtUtc, string SampleLogins, string SampleWorkflows, string EstimatedPoints,
    DateTimeOffset? SimulatedAtUtc, Guid? ReviewedById, DateTimeOffset? ReviewedAtUtc,
    Guid? StoppedById, DateTimeOffset? StoppedAtUtc, Guid? ArchivedById, DateTimeOffset? ArchivedAtUtc,
    Guid? LearningCourseId, string SampleLearning, string BudgetLimit, string? RegionCode, string StackingMode);
internal sealed record CampaignBudget(Guid CampaignId, Guid ProgramId, string BudgetLimit, string Reserved, string Issued, string Remaining);
internal sealed record CampaignPage(Guid ProgramId, CampaignSource[] Sources, CampaignItem[] Items, int? NextBefore);
internal enum CampaignAction { Simulate, Publish, Reject, Stop, Archive }

/// <summary>部署配置授权事实来源，业务发布只能收紧区间。试算只读取历史样本，不创建奖励或预占预算。</summary>
internal sealed class CampaignService(CampaignStore store, DailyTaskRules rules, IClock clock,
    IIdGenerator ids, ICommandTransaction transaction, ICampaignSpendReader spending)
{
    private DateTimeOffset Now => CampaignRow.AtPrecision(clock.UtcNow);

    private static string Number(long amount) => amount.ToString(CultureInfo.InvariantCulture);

    private static Result<CampaignItem> Conflict() => Result<CampaignItem>.Failure(
        new("growth.campaign.changed", "Refresh the campaign list.", ErrorType.Conflict));

    private static Result<CampaignItem> Invalid() => Result<CampaignItem>.Failure(
        new("growth.campaign.invalid", "Invalid campaign parameters.", ErrorType.Validation));

    private static Result<CampaignItem> Denied() => Result<CampaignItem>.Failure(
        new("growth.campaign.denied", "Independent review required.", ErrorType.Forbidden));

    private static bool Instant(string? text, out DateTimeOffset value) =>
        DateTimeOffset.TryParseExact(text, "yyyy-MM-dd'T'HH:mm:ss'Z'", CultureInfo.InvariantCulture,
            DateTimeStyles.AssumeUniversal | DateTimeStyles.AdjustToUniversal, out value);

    internal static bool ValidAmounts(DailyRule source, string? login, string? workflow, Guid? course = null) =>
        login is { Length: 1 } && login[0] is >= '0' and <= '4'
        && workflow is { Length: 1 } && workflow[0] is >= '0' and <= '4'
        && (login != "0" || workflow != "0" || course.HasValue)
        && (!course.HasValue || (course != Guid.Empty && course == source.LearningCourseId))
        && (login == "0" || source.LoginClient is not null)
        && (workflow == "0" || source.WorkflowVersion.HasValue);

    private static string Status(CampaignRow row, DateTimeOffset now) => row.Status switch
    {
        "Published" when now < row.StartsAtUtc => "Scheduled",
        "Published" when now >= row.EndsAtUtc => "Ended",
        "Published" => "Active",
        _ => row.Status
    };

    private CampaignItem Item(CampaignRow row) => new(row.Id, row.ProgramId, row.VersionNo, row.SourceVersion,
        row.TimeZoneId, row.LoginClient, row.WorkflowVersionId, row.BusinessType, row.StartsAtUtc, row.EndsAtUtc,
        Number(row.LoginAmount), Number(row.WorkflowAmount), Status(row, Now), row.CreatedById,
        row.CreatedAtUtc, Number(row.SampleLogins), Number(row.SampleWorkflows), Number(row.Estimate),
        row.SimulatedAtUtc, row.ReviewedById, row.ReviewedAtUtc, row.StoppedById, row.StoppedAtUtc,
        row.ArchivedById, row.ArchivedAtUtc, row.LearningCourseId, Number(row.SampleLearning), Number(row.BudgetLimit),
        row.RegionCode, row.StackingMode);

    private IEnumerable<DailyRule> Sources(Participant actor) => rules.Read().Where(x =>
        x.TenantId == actor.Access.TenantId && x.Product == actor.Access.ProductCode
        && x.ProgramId == actor.Plan.Id && x.AdmissionVersion == actor.Access.Version);

    internal async Task<Result<CampaignPage>> ListAsync(Participant actor, int? before, CancellationToken token)
    {
        if (before is <= 0)
            return Result<CampaignPage>.Failure(new("growth.campaign.invalid", "Invalid cursor.", ErrorType.Validation));
        var product = actor.Access.ProductCode;
        var last = await store.LatestAsync(product, token).ConfigureAwait(false);
        var high = Math.Min(last, before.HasValue ? before.Value - 1 : last);
        var low = Math.Max(0, high - 30);
        var rows = await store.RecentAsync(product, low, high, token).ConfigureAwait(false);
        var sources = Sources(actor).Select(x => new CampaignSource(x.Version, x.Zone.Id, x.From, x.Until,
            x.LoginClient, x.WorkflowVersion, x.BusinessType, x.LearningCourseId, x.AllowedRegions?.Split(',') ?? [])).ToArray();
        return actor.StillAdmitted() ? Result<CampaignPage>.Success(new(actor.Plan.Id, sources,
            rows.Select(Item).ToArray(), low == 0 ? null : low + 1))
            : Result<CampaignPage>.Failure(new("growth.campaign.denied", "Access denied.", ErrorType.Forbidden));
    }

    internal static bool ValidBudget(string? text, out long limit)
    {
        limit = 0;
        return text is { Length: > 0 and <= 19 } && text[0] != '0'
            && long.TryParse(text, NumberStyles.None, CultureInfo.InvariantCulture, out limit) && limit > 0
            && Number(limit) == text;
    }

    /// <summary>只允许查询当前计划内已知的活动。单独按需读积分原单，列表翻页不逐项跨模块查询。</summary>
    internal async Task<Result<CampaignBudget>> BudgetAsync(Participant actor, Guid id, CancellationToken token)
    {
        static Result<CampaignBudget> Changed() => Result<CampaignBudget>.Failure(
            new("growth.campaign.changed", "Refresh the campaign list.", ErrorType.Conflict));
        var row = await store.FindAsync(actor.Access.ProductCode, id, token).ConfigureAwait(false);
        if (row is null || row.ProgramId != actor.Plan.Id || row.TenantId != actor.Access.TenantId
            || row.BudgetLimit <= 0 || !actor.StillAdmitted())
            return Changed();
        var used = await spending.ReadAsync(row.ProductCode, row.ProgramId, new(id, row.BudgetLimit), token)
            .ConfigureAwait(false);
        if (!actor.StillAdmitted() || used.Conflicts != 0 || used.Issued < 0 || used.Reserved < 0
            || used.Issued > row.BudgetLimit || used.Reserved > row.BudgetLimit - used.Issued)
            return Changed();
        return Result<CampaignBudget>.Success(new(id, row.ProgramId, Number(row.BudgetLimit),
            Number(used.Reserved), Number(used.Issued), Number(row.BudgetLimit - used.Issued - used.Reserved)));
    }

    internal async Task<Result<CampaignItem>> CreateAsync(Participant actor, CampaignDraft input, CancellationToken token)
    {
        if (!actor.Plan.Accepting || input.ProgramId != actor.Plan.Id || !actor.StillAdmitted())
            return Conflict();
        var source = Sources(actor).SingleOrDefault(x => x.Version == input.SourceVersion);
        if (input.RequestId == Guid.Empty || source is null || !ValidAmounts(source, input.LoginAmount, input.WorkflowAmount, input.LearningCourseId)
            || !CampaignEligibility.Allowed(source, input.RegionCode)
            || !CampaignEligibility.ValidMode(input.StackingMode, input.LoginAmount != "0", input.WorkflowAmount != "0",
                input.LearningCourseId.HasValue)
            || !ValidBudget(input.BudgetLimit, out var limit)
            || !Instant(input.StartsAtUtc, out var start) || !Instant(input.EndsAtUtc, out var end)
            || start >= end || start < source.From || end > source.Until)
            return Invalid();
        var user = actor.Binding.UserId;
        var login = input.LoginAmount[0] - '0';
        var workflow = input.WorkflowAmount[0] - '0';
        Result<CampaignItem> Replay(CampaignRow? row) => row is not null && row.CreatedById == user
            && row.RegionCode == input.RegionCode && row.StackingMode == input.StackingMode
            && row.Matches(source) && row.BudgetLimit == limit && row.StartsAtUtc == start && row.EndsAtUtc == end
            && row.LoginAmount == login && row.WorkflowAmount == workflow && row.LearningCourseId == input.LearningCourseId && actor.StillAdmitted()
                ? Result<CampaignItem>.Success(Item(row)) : Conflict();
        try
        {
            return await transaction.ExecuteResultAsync<CampaignItem>(async ct =>
            {
                var existing = await store.RequestAsync(source.Product, input.RequestId, ct).ConfigureAwait(false);
                if (existing is not null)
                    return Replay(existing);
                var now = Now;
                if (end <= now)
                    return Invalid();
                var id = ids.NewId();
                var version = checked(await store.LatestAsync(source.Product, ct).ConfigureAwait(false) + 1);
                var row = new CampaignRow(id, source.TenantId, source.Product, input.ProgramId, input.RequestId, id,
                    version, source.AdmissionVersion, source.Version, source.Zone.Id, source.LoginClient,
                    source.WorkflowVersion, input.LearningCourseId, source.BusinessType, start, end, login, workflow, "Draft",
                    user, now, 0, 0, 0, null, null, null, null, null, null, null, limit, input.RegionCode, input.StackingMode);
                if (await store.InsertAsync(row, ct).ConfigureAwait(false) != 1 || !actor.StillAdmitted()
                    || !Sources(actor).Contains(source))
                    return Conflict();
                return Result<CampaignItem>.Success(Item(row));
            }, token).ConfigureAwait(false);
        }
        catch (DataCommandException ex) when (ex.Kind == DataCommandFailureKind.UniqueConstraint)
        {
            return Replay(await store.RequestAsync(source.Product, input.RequestId, token).ConfigureAwait(false));
        }
    }

    internal async Task<Result<CampaignItem>> ChangeAsync(Participant actor, Guid id, CampaignCommand input,
        CampaignAction action, CancellationToken token)
    {
        if (id == Guid.Empty || input.VersionNo <= 0 || input.ProgramId == Guid.Empty)
            return Invalid();
        try
        {
            return await transaction.ExecuteResultAsync<CampaignItem>(async ct =>
            {
                var product = actor.Access.ProductCode;
                var row = await store.FindAsync(product, id, ct).ConfigureAwait(false);
                if (row is null || row.VersionNo != input.VersionNo || input.ProgramId != row.ProgramId || !actor.StillAdmitted())
                    return Conflict();
                var user = actor.Binding.UserId;
                var now = Now;
                var needsSource = action is CampaignAction.Simulate or CampaignAction.Publish;
                if (needsSource && (row.BudgetLimit <= 0 || !actor.Plan.Accepting || !Sources(actor).Any(row.Matches) || row.EndsAtUtc <= now))
                    return Conflict();
                CampaignRow next;
                switch (action)
                {
                    case CampaignAction.Simulate when row.Status == "Draft":
                        if (row.CreatedById != user)
                            return Denied();
                        next = row with
                        {
                            Status = "Simulated", SimulatedAtUtc = now,
                            SampleLogins = await store.SampleAsync(row, "Login", now, ct).ConfigureAwait(false),
                            SampleWorkflows = await store.SampleAsync(row, "Workflow", now, ct).ConfigureAwait(false),
                            SampleLearning = row.LearningCourseId.HasValue
                                ? await store.SampleAsync(row, "Learning", now, ct).ConfigureAwait(false) : 0
                        };
                        break;
                    case CampaignAction.Publish when row.Status == "Simulated":
                    case CampaignAction.Reject when row.Status == "Simulated":
                        if (row.CreatedById == user)
                            return Denied();
                        next = row with { Status = "Rejected", ReviewedAtUtc = now, ReviewedById = user };
                        if (action == CampaignAction.Publish)
                        {
                            // 同一产品以发布顺序串接。竞争者写相同前驱时由唯一键裁决，禁止事后覆盖已发布版本。
                            var head = await store.HeadAsync(product, ct).ConfigureAwait(false);
                            if (head is not null && (head.VersionNo >= row.VersionNo || head.TimeZoneId != row.TimeZoneId
                                || await store.BlocksAsync(row, ct).ConfigureAwait(false)))
                                return Conflict();
                            next = next with { Status = "Published", SlotId = head?.Id ?? row.TenantId };
                        }
                        break;
                    case CampaignAction.Stop when row.Status == "Published" && row.EndsAtUtc > now:
                        next = row with { Status = "Stopped", StoppedAtUtc = now, StoppedById = user };
                        break;
                    case CampaignAction.Archive when row.Status == "Stopped" || (row.Status == "Published" && row.EndsAtUtc <= now):
                        next = row with { Status = "Archived", ArchivedAtUtc = now, ArchivedById = user };
                        break;
                    default:
                        return Conflict();
                }
                if (await store.ChangeAsync(next, row.Status, ct).ConfigureAwait(false) != 1
                    || !actor.StillAdmitted() || (needsSource && !Sources(actor).Any(row.Matches)))
                    return Conflict();
                return Result<CampaignItem>.Success(Item(next));
            }, token).ConfigureAwait(false);
        }
        catch (DataCommandException ex) when (ex.Kind == DataCommandFailureKind.UniqueConstraint)
        {
            return Conflict();
        }
    }
}
