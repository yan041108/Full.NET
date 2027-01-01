using System.Globalization;
using Full.NET.Abstractions.Time;
using Full.NET.Modules.Growth.Domain;
using Full.NET.Modules.Growth.Persistence;
using Full.NET.Modules.Identity.Contracts;
using Full.NET.Modules.Tenancy.Contracts;

namespace Full.NET.Modules.Growth.Features;

internal sealed record LoginConfirmation(Guid ProgramId, int RuleVersion, int ActivityDate);
internal sealed record TaskResult(Guid Id, string Kind, int ActivityDate, string Amount, string Status, Guid? GrantId);
internal sealed record TaskCalendar(Guid ProgramId, int RuleVersion, int Today, string TimeZoneId,
    bool LoginEnabled, bool LoginQueued, bool CanConfirm, bool WorkflowEnabled, string LoginAmount, string WorkflowAmount, string LearningAmount,
    string StackingMode, bool GroupClaimed, TaskResult[] Days);

/// <summary>查询只读。显式确认只提交所见规则和活动日，不接受客户提供的业务凭证。</summary>
internal sealed class DailyTasks(DailyTaskRules rules, DailyTaskRecorder recorder, DailyTaskStore store,
    IInteractiveLoginEvidence logins, IClock clock, CampaignStore campaigns, LoginEntryStore entries,
    DailySlotStore slots, IProductRegionDirectory regions)
{
    private static TaskResult Map(DailyTaskRow row) => new(row.Id, row.Kind, row.ActivityDate,
        row.Amount.ToString(CultureInfo.InvariantCulture), row.Status, row.GrantId);

    internal async Task<InteractiveLogin?> LoginAsync(Participant actor, DailyRule rule, DateOnly day, CancellationToken token)
    {
        if (!actor.Plan.Accepting || rule.LoginClient is null)
            return null;
        var fact = await logins.FindAsync(actor.Binding, rule.LoginClient, token).ConfigureAwait(false);
        return fact is not null && rule.Covers(fact.OccurredAtUtc) && CheckinRules.Day(fact.OccurredAtUtc, rule.Zone) == day
            ? fact : null;
    }

    internal async Task<TaskCalendar?> CalendarAsync(Participant actor, CancellationToken token)
    {
        var now = clock.UtcNow;
        if (rules.Current(actor, now) is not { } rule)
            return null;
        var day = CheckinRules.Day(now, rule.Zone);
        var today = CheckinRules.Key(day);
        var rows = await store.ListAsync(rule.Product, rule.ProgramId, actor.Binding.UserId,
            CheckinRules.Key(day.AddDays(-30)), today, token).ConfigureAwait(false);
        var campaign = await campaigns.EffectiveAsync(rule, now, token).ConfigureAwait(false);
        if (campaign is not null && (campaign.BudgetLimit <= 0 || !campaign.Eligible(regions, actor.Binding.UserId, now)))
            campaign = null;
        var claimed = campaign is { StackingMode: not "Independent" }
            && await slots.OwnerAsync(rule.Product, actor.Binding.UserId, today, token).ConfigureAwait(false) is not null;
        int Available(string kind, int amount) => claimed && campaign!.Grouped(kind) ? 0 : amount;
        var login = Available("Login", campaign?.LoginAmount ?? 0);
        var workflow = Available("Workflow", campaign?.WorkflowAmount ?? 0);
        var learning = Available("Learning", campaign?.LearningAmount ?? 0);
        var done = rows.Any(x => x.ActivityDate == today && x.Kind == "Login");
        var queued = !done && (await entries.DayAsync(rule.Product, actor.Binding.UserId, today, token)
            .ConfigureAwait(false))?.ProgramId == rule.ProgramId;
        var canConfirm = campaign is not null && login > 0 && !done && !queued
            && await LoginAsync(actor, rule, day, token).ConfigureAwait(false) is { } fact
            && campaign.Eligible(regions, actor.Binding.UserId, fact.OccurredAtUtc)
            && fact.OccurredAtUtc >= campaign.StartsAtUtc && fact.OccurredAtUtc >= campaign.ReviewedAtUtc;
        return actor.StillAdmitted() ? new(rule.ProgramId, campaign?.VersionNo ?? 0, today, rule.Zone.Id, login > 0,
            queued, canConfirm, workflow > 0, login.ToString(CultureInfo.InvariantCulture), workflow.ToString(CultureInfo.InvariantCulture),
            learning.ToString(CultureInfo.InvariantCulture), campaign?.StackingMode ?? "Independent", claimed, rows.Select(Map).ToArray()) : null;
    }

    internal async Task<TaskResult?> ConfirmAsync(Participant actor, LoginConfirmation input, CancellationToken token)
    {
        var now = clock.UtcNow;
        if (rules.Current(actor, now) is not { } rule || input.ProgramId != rule.ProgramId || input.RuleVersion <= 0)
            return null;
        var day = CheckinRules.Day(now, rule.Zone);
        var campaign = await campaigns.EffectiveAsync(rule, now, token).ConfigureAwait(false);
        if (campaign is null || campaign.BudgetLimit <= 0 || campaign.VersionNo != input.RuleVersion || campaign.LoginAmount == 0
            || input.ActivityDate != CheckinRules.Key(day)
            || await LoginAsync(actor, rule, day, token).ConfigureAwait(false) is not { } fact)
            return null;
        // 已记录的进入凭证固定当天首次符合条件的登录。手动路径不能借后续登录替换其活动版本。
        var prior = await entries.DayAsync(rule.Product, actor.Binding.UserId, input.ActivityDate, token).ConfigureAwait(false);
        if (prior is not null && (prior.SourceId != fact.Id || prior.RuleVersion != input.RuleVersion
            || prior.ProgramId != input.ProgramId || prior.AdmissionVersion != rule.AdmissionVersion))
            return null;
        var row = await recorder.RecordAsync(rule, actor.Binding.UserId, "Login", fact.Id, fact.OccurredAtUtc,
            actor.StillAdmitted, token, input.RuleVersion, prior).ConfigureAwait(false);
        return row is null ? null : Map(row);
    }
}
