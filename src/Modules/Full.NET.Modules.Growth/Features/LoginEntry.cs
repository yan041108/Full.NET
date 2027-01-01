using Full.NET.Abstractions.Ids;
using Full.NET.Abstractions.Messaging;
using Full.NET.Abstractions.Results;
using Full.NET.Abstractions.Tenancy;
using Full.NET.Abstractions.Time;
using Full.NET.Data.Abstractions;
using Full.NET.Messaging.Abstractions;
using Full.NET.Modules.Growth.Domain;
using Full.NET.Modules.Growth.Persistence;
using Full.NET.Modules.Identity.Contracts;
using Full.NET.Modules.Tenancy.Contracts;
using MemoryPack;

namespace Full.NET.Modules.Growth.Features;

internal sealed record LoginEntryResult(bool Recorded);

/// <summary>消息只负责定位可信原件，消费端不能从消息取得用户或金额。</summary>
[MemoryPackable]
internal sealed partial record LoginEntryRecorded(Guid TenantId, string ProductCode, Guid EntryId)
{
    internal const string EventType = "fullnet.growth.login_entry.recorded";
}

/// <summary>用户实际进入产品后由独立请求记录凭证。认证、租户切换和只读查询均不写奖励。</summary>
internal sealed class LoginEntry(GrowthSettlement gate, DailyTaskRules rules, DailyTasks tasks, LoginEntryStore entries,
    CampaignStore campaigns, IClock clock, IIdGenerator ids, ICommandTransaction transaction, IOutboxWriter outbox,
    DailySlotStore slots, IProductRegionDirectory regions, DailyTaskStore originals)
{
    private static Result<LoginEntryResult> Done(bool recorded) => Result<LoginEntryResult>.Success(new(recorded));
    private static Result<LoginEntryResult> Changed() => Result<LoginEntryResult>.Failure(
        new("growth.login_entry.changed", "Product access changed.", ErrorType.Conflict));

    internal async Task<Result<LoginEntryResult>> CaptureAsync(Participant actor, CancellationToken token)
    {
        var now = CampaignRow.AtPrecision(clock.UtcNow);
        if (rules.Current(actor, now) is not { LoginClient: not null } rule)
            return Done(false);
        var day = CheckinRules.Day(now, rule.Zone);
        if (await tasks.LoginAsync(actor, rule, day, token).ConfigureAwait(false) is not { } fact
            || fact.OccurredAtUtc > now)
            return Done(false);
        var date = CheckinRules.Key(day);
        var user = actor.Binding.UserId;
        await gate.PrepareAsync(rule.Product, rule.ProgramId, token).ConfigureAwait(false);
        var claiming = false;
        bool Valid() => actor.StillAdmitted() && rules.Read().Contains(rule);
        Result<LoginEntryResult> Replay(LoginEntryRow? row) => row is not null && row.ProgramId == rule.ProgramId
            && row.AdmissionVersion == rule.AdmissionVersion && Valid() ? Done(true) : Changed();
        try
        {
            return await transaction.ExecuteResultAsync<LoginEntryResult>(async ct =>
            {
                if (!Valid())
                    return Changed();
                var prior = await entries.DayAsync(rule.Product, user, date, ct).ConfigureAwait(false);
                if (prior is not null)
                    return Replay(prior);
                var campaign = await campaigns.EffectiveAsync(rule, now, ct).ConfigureAwait(false);
                if (campaign is not { LoginAmount: > 0, BudgetLimit: > 0 } || fact.OccurredAtUtc < campaign.StartsAtUtc
                    || fact.OccurredAtUtc < campaign.ReviewedAtUtc || !campaign.Eligible(regions, user, fact.OccurredAtUtc))
                    return Done(false);
                var row = new LoginEntryRow(ids.NewId(), rule.TenantId, rule.Product, rule.ProgramId, user,
                    fact.Id, rule.AdmissionVersion, campaign.VersionNo, date, fact.OccurredAtUtc, now);
                if (!await gate.EnterAsync(rule.Product, rule.ProgramId, actor.Plan.Version, ct).ConfigureAwait(false))
                    return Changed();
                if (campaign.Grouped("Login"))
                {
                    // 旧版本已手动确认的登录不得在同日换版后再次占用互斥组。
                    if (await originals.WinnerAsync(rule.Product, user, "Login", date, fact.Id, ct).ConfigureAwait(false) is not null)
                        return Done(false);
                    if (await slots.OwnerAsync(rule.Product, user, date, ct).ConfigureAwait(false) is not null)
                    {
                        var registered = await entries.DayAsync(rule.Product, user, date, ct).ConfigureAwait(false);
                        return registered is null ? Done(false) : Replay(registered);
                    }
                    claiming = true;
                    await slots.ClaimAsync(campaign, user, date, "Login", fact.Id, ct).ConfigureAwait(false);
                    claiming = false;
                }
                if (await entries.InsertAsync(row, ct).ConfigureAwait(false) != 1)
                    return Changed();
                await outbox.AddAsync(LoginEntryRecorded.EventType, 1,
                    new LoginEntryRecorded(row.TenantId, row.ProductCode, row.Id),
                    IntegrationEventMetadata.Create(row.Id.ToString("D"), "fullnet.growth"), ct).ConfigureAwait(false);
                return Valid() && campaign.Eligible(regions, user, fact.OccurredAtUtc) ? Done(true) : Changed();
            }, token).ConfigureAwait(false);
        }
        catch (DataCommandException ex) when (ex.Kind == DataCommandFailureKind.UniqueConstraint)
        {
            var registered = await entries.DayAsync(rule.Product, user, date, token).ConfigureAwait(false);
            if (registered is null && claiming && await slots.OwnerAsync(rule.Product, user, date, token).ConfigureAwait(false) is not null)
                return Done(false);
            return Replay(registered);
        }
    }
}

/// <summary>持久凭证已在十分钟窗口内核实，允许跨日重投。仍需通过当前成员和准入检查，不能凭事件补造登录。</summary>
internal sealed class LoginEntryHandler(IIntegrationEventSerializer serializer, ICurrentTenant tenant, LoginEntryStore entries,
    DailyTaskStore tasks, DailyTaskRules rules, DailyTaskRecorder recorder, IProductAdmission products,
    ITenantMemberSelectionDirectory members) : IIntegrationEventHandler
{
    public string EventType => LoginEntryRecorded.EventType;
    public int SchemaVersion => 1;
    public IntegrationEventIdempotencyStrategy IdempotencyStrategy => IntegrationEventIdempotencyStrategy.NaturallyIdempotent;

    public async Task HandleAsync(IntegrationEventContext context, ReadOnlyMemory<byte> payload, CancellationToken cancellationToken)
    {
        var message = serializer.Deserialize<LoginEntryRecorded>(payload);
        if (context.MessageType != EventType || context.SchemaVersion != SchemaVersion || context.MessageId == Guid.Empty
            || message.TenantId == Guid.Empty || message.TenantId != tenant.Id || context.TenantId != tenant.Id
            || message.EntryId == Guid.Empty || string.IsNullOrWhiteSpace(message.ProductCode))
            throw new InvalidOperationException("growth.login_entry.invalid");
        var row = await entries.FindAsync(message.ProductCode, message.EntryId, cancellationToken).ConfigureAwait(false);
        if (row is null || row.ProductCode != message.ProductCode || row.TenantId != message.TenantId
            || row.OccurredAtUtc > row.CreatedAtUtc || row.CreatedAtUtc - row.OccurredAtUtc > TimeSpan.FromMinutes(10))
            throw new InvalidOperationException("growth.login_entry.unverified");

        // 手动确认或另一实例已提交时，原奖励和 Outbox 已在同一事务落地，无需再依赖旧部署配置。
        var winner = await tasks.WinnerAsync(row.ProductCode, row.UserId, "Login", row.ActivityDate,
            row.SourceId, cancellationToken).ConfigureAwait(false);
        if (winner is not null && winner.ActivityDate == row.ActivityDate)
            return;

        var rule = rules.Read().SingleOrDefault(x => x.TenantId == row.TenantId && x.Product == row.ProductCode
            && x.AdmissionVersion == row.AdmissionVersion && x.ProgramId == row.ProgramId && x.LoginClient is not null
            && x.Covers(row.OccurredAtUtc) && x.Covers(row.CreatedAtUtc));
        bool Admitted() => products.MaintenanceScopes().Any(x => x.TenantId == row.TenantId
            && x.ProductCode == row.ProductCode && x.Version == row.AdmissionVersion && x.Users.Contains(row.UserId));
        if (rule is null || !Admitted()
            || CheckinRules.Key(CheckinRules.Day(row.OccurredAtUtc, rule.Zone)) != row.ActivityDate
            || CheckinRules.Key(CheckinRules.Day(row.CreatedAtUtc, rule.Zone)) != row.ActivityDate
            || await members.FindActiveTenantMemberAsync(row.UserId, cancellationToken).ConfigureAwait(false) is null
            || await recorder.RecordAsync(rule, row.UserId, "Login", row.SourceId, row.OccurredAtUtc, Admitted,
                cancellationToken, row.RuleVersion, row).ConfigureAwait(false) is null)
            throw new InvalidOperationException("growth.login_entry.retry_required");
    }

    public Task HandleAsync(ReadOnlyMemory<byte> payload, CancellationToken cancellationToken) =>
        throw new InvalidOperationException("growth.login_entry.context_required");
}
