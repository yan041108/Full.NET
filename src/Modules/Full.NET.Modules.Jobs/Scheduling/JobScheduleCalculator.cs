// 作业调度时间计算器；Cron 与下次触发在 UTC 下求值，供 Worker 领取。
using Cronos;
using Full.NET.Modules.Jobs.Contracts;
using Full.NET.Modules.Jobs.Persistence;

namespace Full.NET.Modules.Jobs.Scheduling;

/// <summary>作业调度时间计算器；Cron 与下次触发在 UTC 下求值，供 Worker 领取。</summary>
internal sealed record JobScheduleDueDecision(
    DateTimeOffset[] Occurrences,
    DateTimeOffset? NextExecutionAtUtc,
    DateTimeOffset? CompletedAtUtc);

internal static class JobScheduleCalculator
{
    internal const int MaxCatchUpRuns = 10;

    // @every 使用 UTC 经过时长，跨天或夏令时不重新对齐；Cron 仍按指定时区日历求值。
    internal static int Interval(string value) =>
        value.StartsWith("@every ", StringComparison.Ordinal) && value.EndsWith('s')
        && int.TryParse(value.AsSpan(7, value.Length - 8), System.Globalization.NumberStyles.None,
            System.Globalization.CultureInfo.InvariantCulture, out var seconds)
        && seconds is >= 1 and <= 31536000 ? seconds : 0;

    internal static CronExpression Parse(string expression)
    {
        var expanded = ExpandCronMacro(expression);
        var fields = expanded.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries);
        return CronExpression.Parse(expanded, fields.Length == 6 ? CronFormat.IncludeSeconds : CronFormat.Standard);
    }

    public static string NormalizeTimeZoneId(string timeZoneId)
    {
        var candidate = timeZoneId?.Trim() ?? string.Empty;
        if (candidate.Length == 0)
        {
            throw new TimeZoneNotFoundException(
                "The time-zone identifier is required.");
        }

        if (string.Equals(candidate, "UTC", StringComparison.OrdinalIgnoreCase)
            || string.Equals(candidate, "Etc/UTC", StringComparison.OrdinalIgnoreCase))
        {
            return "UTC";
        }

        if (TimeZoneInfo.TryConvertWindowsIdToIanaId(
                candidate,
                out var ianaId)
            && !string.IsNullOrWhiteSpace(ianaId))
        {
            _ = TimeZoneInfo.FindSystemTimeZoneById(ianaId);
            return ianaId;
        }

        var zone = TimeZoneInfo.FindSystemTimeZoneById(candidate);
        if (TimeZoneInfo.TryConvertWindowsIdToIanaId(
                zone.Id,
                out ianaId)
            && !string.IsNullOrWhiteSpace(ianaId))
        {
            return ianaId;
        }

        return candidate;
    }

    public static DateTimeOffset GetNextCronOccurrence(
        string cronExpression,
        string timeZoneId,
        DateTimeOffset afterUtc,
        HashSet<DateOnly>? excludedDates = null) =>
        new Recurrence(cronExpression, timeZoneId, afterUtc, excludedDates).Next(afterUtc.ToUniversalTime())
            ?? throw new InvalidOperationException("The cron expression does not have a reachable next occurrence.");

    /// <summary>从最近一次到期时间反向取有限个时间点，避免长时间停机后遍历所有漏跑时刻。</summary>
    public static JobScheduleDueDecision CalculateDue(
        JobScheduleRecord schedule, DateTimeOffset nowUtc, int catchUpLimit = 1, HashSet<DateOnly>? excludedDates = null)
    {
        ArgumentNullException.ThrowIfNull(schedule);
        if (catchUpLimit is < 1 or > MaxCatchUpRuns) throw new ArgumentOutOfRangeException(nameof(catchUpLimit));
        var first = schedule.NextExecutionAtUtc?.ToUniversalTime()
            ?? throw new InvalidOperationException("A due schedule must expose its next execution instant.");
        var now = nowUtc.ToUniversalTime();
        if (first > now) throw new InvalidOperationException("A future schedule cannot be materialized.");
        if (schedule.EndTime is { } end && now > end) return new([], null, end.ToUniversalTime());
        if (schedule.TriggerKind == JobTriggerKinds.OneTime) return new([first], null, now);
        if (schedule.TriggerKind != JobTriggerKinds.Cron || string.IsNullOrWhiteSpace(schedule.CronExpression))
            throw new InvalidOperationException("The schedule trigger is not supported.");

        // 下一次超出窗口只影响游标，窗口内的到期时间仍可派发。
        JobScheduleDueDecision Advance(DateTimeOffset[] occurrences, DateTimeOffset? next) =>
            next is null || next > schedule.EndTime
                ? new(occurrences, null, now) : new(occurrences, next, null);

        var recurrence = new Recurrence(schedule.CronExpression, schedule.TimeZoneId, first, excludedDates);
        var earliest = JobScheduleCalendar.Excludes(excludedDates, first) ? recurrence.Next(first) : first;
        if (earliest is null || earliest > now) return Advance([], earliest);
        var following = recurrence.Next(earliest.Value);
        if (following is null || following > now) return Advance([earliest.Value], following);
        var future = recurrence.Next(now);
        if (schedule.MisfirePolicy == JobMisfirePolicies.Skip) return Advance([], future);
        if (schedule.MisfirePolicy != JobMisfirePolicies.FireOnce)
            throw new InvalidOperationException("The schedule misfire policy is not supported.");

        var recent = new List<DateTimeOffset>(catchUpLimit);
        var cursor = recurrence.Previous(now);
        while (cursor is { } due && due >= earliest && recent.Count < catchUpLimit)
        {
            recent.Add(due);
            if (due == earliest || recent.Count == catchUpLimit) break;
            cursor = recurrence.Previous(due.AddTicks(-1));
        }
        recent.Reverse();
        return Advance(recent.ToArray(), future);
    }

    public static IReadOnlyList<DateTimeOffset> GetNextCronOccurrences(
        string cronExpression,
        string timeZoneId,
        DateTimeOffset afterUtc,
        int count,
        DateTimeOffset? endTime = null,
        HashSet<DateOnly>? excludedDates = null)
    {
        if (count <= 0) throw new ArgumentOutOfRangeException(nameof(count));
        count = Math.Min(count, 10);
        var cursor = afterUtc.ToUniversalTime();
        var recurrence = new Recurrence(cronExpression, timeZoneId, cursor, excludedDates);
        var occurrences = new List<DateTimeOffset>(count);
        for (var index = 0; index < count && !(cursor >= endTime); index++)
        {
            var next = recurrence.Next(cursor);
            if (next is null || next > endTime) break;
            occurrences.Add(next.Value);
            cursor = next.Value;
        }
        return occurrences;
    }

    /// <summary>固定间隔永远沿保存的锚点计算，跨过排除日后仍保持原来的触发节奏。</summary>
    private sealed class Recurrence
    {
        private readonly DateTimeOffset _anchor;
        private readonly long _intervalTicks;
        private readonly CronExpression? _expression;
        private readonly TimeZoneInfo _zone;
        private readonly HashSet<DateOnly>? _excludedDates;

        internal Recurrence(string expression, string zone, DateTimeOffset anchor, HashSet<DateOnly>? excludedDates)
        {
            _anchor = anchor.ToUniversalTime();
            _intervalTicks = Interval(expression) * TimeSpan.TicksPerSecond;
            _expression = _intervalTicks == 0 ? Parse(expression) : null;
            _zone = _expression is null ? TimeZoneInfo.Utc : ResolveTimeZone(zone);
            _excludedDates = excludedDates;
        }

        internal DateTimeOffset? Next(DateTimeOffset after)
        {
            var next = NextUnfiltered(after);
            while (next is { } instant && JobScheduleCalendar.Excludes(_excludedDates, instant))
            {
                // 整日跳跃，秒级表达式也不会按秒扫描排除日。
                var midnight = JobScheduleCalendar.StartOfDay(instant);
                if (DateTimeOffset.MaxValue - midnight < TimeSpan.FromDays(1)) return null;
                next = NextUnfiltered(midnight.AddDays(1).AddTicks(-1));
            }
            return next;
        }

        internal DateTimeOffset? Previous(DateTimeOffset at)
        {
            var previous = PreviousUnfiltered(at);
            while (previous is { } instant && JobScheduleCalendar.Excludes(_excludedDates, instant))
            {
                var midnight = JobScheduleCalendar.StartOfDay(instant);
                if (midnight == DateTimeOffset.MinValue) return null;
                previous = PreviousUnfiltered(midnight.AddTicks(-1));
            }
            return previous;
        }

        private DateTimeOffset? NextUnfiltered(DateTimeOffset after)
        {
            if (_expression is not null) return _expression.GetNextOccurrence(after, _zone)?.ToUniversalTime();
            var remainder = (after - _anchor).Ticks % _intervalTicks;
            var step = _intervalTicks - remainder;
            return DateTimeOffset.MaxValue.UtcTicks - after.UtcTicks < step ? null : after.AddTicks(step);
        }

        private DateTimeOffset? PreviousUnfiltered(DateTimeOffset at)
        {
            if (_expression is not null) return _expression.GetPreviousOccurrence(at, _zone, inclusive: true)?.ToUniversalTime();
            if (at < _anchor) return null;
            return at.AddTicks(-((at - _anchor).Ticks % _intervalTicks));
        }
    }

    public static string ExpandCronMacro(string cronExpression)
    {
        var candidate = cronExpression?.Trim() ?? string.Empty;
        if (candidate.Length == 0)
        {
            throw new InvalidOperationException("The cron expression is required.");
        }

        return candidate.ToLowerInvariant() switch
        {
            "@yearly" or "@annually" => "0 0 1 1 *",
            "@monthly" => "0 0 1 * *",
            "@weekly" => "0 0 * * 0",
            "@daily" => "0 0 * * *",
            "@hourly" => "0 * * * *",
            _ => candidate,
        };
    }

    public static string DescribeCron(string cronExpression)
    {
        var candidate = cronExpression?.Trim() ?? string.Empty;
        if (candidate.Length == 0)
        {
            return "jobs.cron.invalid";
        }

        return candidate.ToLowerInvariant() switch
        {
            "@yearly" or "@annually" => "jobs.cron.macro.yearly",
            "@monthly" => "jobs.cron.macro.monthly",
            "@weekly" => "jobs.cron.macro.weekly",
            "@daily" => "jobs.cron.macro.daily",
            "@hourly" => "jobs.cron.macro.hourly",
            _ => "jobs.cron.custom",
        };
    }

    private static TimeZoneInfo ResolveTimeZone(string timeZoneId)
    {
        var normalized = NormalizeTimeZoneId(timeZoneId);
        return string.Equals(normalized, "UTC", StringComparison.Ordinal)
            ? TimeZoneInfo.Utc
            : TimeZoneInfo.FindSystemTimeZoneById(normalized);
    }
}
