using System.Globalization;
using Full.NET.Abstractions.Ids;
using Full.NET.Abstractions.Messaging;
using Full.NET.Abstractions.Results;
using Full.NET.Abstractions.Time;
using Full.NET.Data.Abstractions;
using Full.NET.Messaging.Abstractions;
using Full.NET.Modules.Growth.Domain;
using Full.NET.Modules.Growth.Persistence;
using Full.NET.Modules.Points.Contracts;

namespace Full.NET.Modules.Growth.Features;

internal sealed record CheckinScope(Guid TenantId, string ProductCode, Guid ProgramId, Guid UserId,
    int AdmissionVersion, TimeZoneInfo Zone, bool Enabled, Func<bool> StillAdmitted, int ProgramVersion);
internal sealed record CheckinInput(Guid RequestId, Guid ProgramId, int ActivityDate);
internal sealed record CheckinItem(Guid Id, int ActivityDate, int StreakDay, string Amount, string Status, Guid? GrantId);
internal sealed record CheckinCalendar(Guid ProgramId, Guid RequestId, string TimeZoneId, int Today, int StreakDay,
    string TodayAmount, bool CanCheckin, CheckinItem[] Days, int? MakeupDate, Guid? MakeupRequestId);

/// <summary>服务端决定日期和分值。只写增长表和本模块 Outbox，不将积分调用纳入本地事务。</summary>
internal sealed class CheckinService(CheckinStore store, GrowthSettlement gate, ICommandTransaction transaction,
    IOutboxWriter outbox, IIdGenerator ids, IClock clock, IncentiveStore incentives, IncentiveOptions options)
{
    private static CheckinItem Item(CheckinRow row) => new(row.Id, row.ActivityDate, row.StreakDay,
        row.Amount.ToString(CultureInfo.InvariantCulture), row.Status, row.GrantId);

    private static Result<CheckinItem> Conflict() =>
        Result<CheckinItem>.Failure(new("growth.checkin.changed", "Refresh the check-in calendar.", ErrorType.Conflict));

    private Task<IReadOnlyList<CheckinRow>> DaysAsync(CheckinScope scope, DateOnly day, CancellationToken token) =>
        store.ListAsync(scope.ProductCode, scope.ProgramId, scope.UserId, CheckinRules.Key(day.AddDays(-30)),
            CheckinRules.Key(day), token);

    internal async Task<Result<CheckinCalendar>> CalendarAsync(CheckinScope scope, CancellationToken token)
    {
        var date = CheckinRules.Day(clock.UtcNow, scope.Zone);
        var today = CheckinRules.Key(date);
        var days = await DaysAsync(scope, date, token).ConfigureAwait(false);
        var latest = days.FirstOrDefault();
        var done = latest?.ActivityDate == today;
        var streak = done ? latest!.StreakDay : CheckinRules.Next(date, latest?.ActivityDate, latest?.StreakDay);
        var yesterday = CheckinRules.Key(date.AddDays(-1));
        var canMakeup = !done && latest?.ActivityDate == CheckinRules.Key(date.AddDays(-2))
            && latest.TimeZoneId == scope.Zone.Id && scope.Enabled
            && options.Enabled(scope.TenantId, scope.ProductCode, "Makeups")
            && !await store.UsedInOtherProgramAsync(scope.ProductCode, scope.ProgramId, scope.UserId, yesterday, token).ConfigureAwait(false)
            && scope.StillAdmitted();
        return Result<CheckinCalendar>.Success(new(scope.ProgramId, ids.NewId(), scope.Zone.Id, today, done ? streak : streak - 1,
            CheckinRules.Reward(streak).ToString(CultureInfo.InvariantCulture),
            !done && scope.Enabled && !await store.UsedInOtherProgramAsync(scope.ProductCode, scope.ProgramId,
                scope.UserId, today, token).ConfigureAwait(false) && scope.StillAdmitted(), days.Select(Item).ToArray(),
            canMakeup ? yesterday : null, canMakeup ? ids.NewId() : null));
    }

    internal Task<Result<CheckinItem>> SubmitAsync(CheckinScope scope, CheckinInput input, CancellationToken token) =>
        SaveAsync(scope, input, false, token);

    internal Task<Result<CheckinItem>> MakeupAsync(CheckinScope scope, CheckinInput input, CancellationToken token) =>
        SaveAsync(scope, input, true, token);

    private async Task<Result<CheckinItem>> SaveAsync(CheckinScope scope, CheckinInput input, bool makeup, CancellationToken token)
    {
        if (input.RequestId == Guid.Empty || input.ProgramId != scope.ProgramId)
            return Conflict();
        var replay = await store.FindRequestAsync(scope.ProductCode, scope.UserId, input.RequestId, token).ConfigureAwait(false);
        if (replay is not null)
            return scope.StillAdmitted() ? Replay(replay, input) : Conflict();
        await gate.PrepareAsync(scope.ProductCode, scope.ProgramId, token).ConfigureAwait(false);
        var lockCheckin = options.Enabled(scope.TenantId, scope.ProductCode, "Makeups");
        var recordExperience = options.Enabled(scope.TenantId, scope.ProductCode, "Levels");
        var track = lockCheckin || recordExperience;
        if (track)
            await incentives.PrepareAsync(scope.ProductCode, scope.UserId, ids.NewId(), token).ConfigureAwait(false);
        var instant = clock.UtcNow;
        var date = CheckinRules.Day(instant, scope.Zone);
        var day = makeup ? date.AddDays(-1) : date;
        var dayKey = CheckinRules.Key(day);
        try
        {
            return await transaction.ExecuteResultAsync<CheckinItem>(async ct =>
            {
                if (!await gate.EnterAsync(scope.ProductCode, scope.ProgramId, scope.ProgramVersion, ct).ConfigureAwait(false))
                    return Conflict();
                // 按用户串行裁决补签和今天的签到。既有活动日和已经核定的里程碑金额不修改。
                if (track)
                    await incentives.TouchAsync(scope.ProductCode, scope.UserId, 0, ct).ConfigureAwait(false);
                var original = await store.FindRequestAsync(scope.ProductCode, scope.UserId, input.RequestId, ct).ConfigureAwait(false);
                if (original is not null)
                    return Replay(original, input);
                // 多端同时签到用活动日收敛；跨午夜的旧请求不得占用新一天的名额。
                if (dayKey != input.ActivityDate || !scope.Enabled || !scope.StillAdmitted() || makeup && !lockCheckin)
                    return Conflict();
                var days = await DaysAsync(scope, date, ct).ConfigureAwait(false);
                var latest = days.FirstOrDefault();
                if (latest?.ActivityDate == dayKey)
                    return Result<CheckinItem>.Success(Item(latest));
                if ((latest is not null && latest.TimeZoneId != scope.Zone.Id)
                    || makeup && latest?.ActivityDate != CheckinRules.Key(day.AddDays(-1))
                    || await store.UsedInOtherProgramAsync(scope.ProductCode, scope.ProgramId, scope.UserId, dayKey, ct)
                        .ConfigureAwait(false))
                    return Conflict();
                var streak = CheckinRules.Next(day, latest?.ActivityDate, latest?.StreakDay);
                var row = new CheckinRow(ids.NewId(), scope.TenantId, scope.ProductCode, scope.ProgramId,
                    scope.UserId, input.RequestId, scope.AdmissionVersion, scope.Zone.Id, dayKey,
                    streak, CheckinRules.Reward(streak), "Submitted", null, instant);
                if (await store.InsertAsync(row, ct).ConfigureAwait(false) != 1)
                    return Conflict();
                if (recordExperience)
                    await incentives.TouchAsync(scope.ProductCode, scope.UserId, 1, ct).ConfigureAwait(false);
                await outbox.AddAsync(GrowthRewardEvents.Requested, 1, row.Reward(),
                    IntegrationEventMetadata.Create(row.Id.ToString("D"), "fullnet.growth"), ct).ConfigureAwait(false);
                if (!scope.StillAdmitted() || CheckinRules.Day(clock.UtcNow, scope.Zone) != date
                    || lockCheckin != options.Enabled(scope.TenantId, scope.ProductCode, "Makeups")
                    || recordExperience != options.Enabled(scope.TenantId, scope.ProductCode, "Levels"))
                    return Conflict();
                return Result<CheckinItem>.Success(Item(row));
            }, token).ConfigureAwait(false);
        }
        catch (DataCommandException ex) when (ex.Kind == DataCommandFailureKind.UniqueConstraint)
        {
            // 唯一键竞争的败方只能在原事务回滚后查胜方，兼容 PostgreSQL 的失败事务语义。
            var original = await store.FindRequestAsync(scope.ProductCode, scope.UserId, input.RequestId, token).ConfigureAwait(false);
            if (original is not null)
                return Replay(original, input);
            var winner = (await DaysAsync(scope, date, token).ConfigureAwait(false))
                .FirstOrDefault(row => row.ActivityDate == input.ActivityDate);
            return winner is not null ? Result<CheckinItem>.Success(Item(winner)) : Conflict();
        }
    }

    private static Result<CheckinItem> Replay(CheckinRow row, CheckinInput input) =>
        row.ProgramId == input.ProgramId && row.ActivityDate == input.ActivityDate
            ? Result<CheckinItem>.Success(Item(row)) : Conflict();
}
