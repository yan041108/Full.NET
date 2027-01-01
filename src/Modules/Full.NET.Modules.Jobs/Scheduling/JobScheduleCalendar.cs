using System.Globalization;

namespace Full.NET.Modules.Jobs.Scheduling;

/// <summary>计划级 UTC 排除日。日期数量受策略 JSON 列宽约束。</summary>
internal static class JobScheduleCalendar
{
    internal const int MaxExcludedDates = 50;

    internal static bool TryRead(string[]? values, out HashSet<DateOnly>? dates)
    {
        dates = null;
        if (values is null or { Length: 0 }) return true;
        if (values.Length > MaxExcludedDates) return false;
        dates = new HashSet<DateOnly>(values.Length);
        foreach (var value in values)
        {
            if (!DateOnly.TryParseExact(value, "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out var date) ||
                !dates.Add(date))
                return false;
        }
        return true;
    }

    internal static bool Excludes(HashSet<DateOnly>? dates, DateTimeOffset instant) =>
        dates?.Contains(DateOnly.FromDateTime(instant.UtcDateTime)) == true;

    internal static DateTimeOffset StartOfDay(DateTimeOffset instant) => new(instant.UtcDateTime.Date, TimeSpan.Zero);
}
