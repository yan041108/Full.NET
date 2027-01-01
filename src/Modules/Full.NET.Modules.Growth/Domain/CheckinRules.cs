namespace Full.NET.Modules.Growth.Domain;

/// <summary>首版签到规则。按活动日而非经过小时数判断连续性，周期结束或断签都从第一天开始。</summary>
internal static class CheckinRules
{
    internal static DateOnly Day(DateTimeOffset instant, TimeZoneInfo zone) =>
        DateOnly.FromDateTime(TimeZoneInfo.ConvertTime(instant, zone).DateTime);

    internal static int Key(DateOnly day) => day.Year * 10000 + day.Month * 100 + day.Day;

    internal static int Next(DateOnly today, int? previous, int? streak) =>
        previous == Key(today.AddDays(-1)) && streak is > 0 and < 30 ? streak.Value + 1 : 1;

    internal static int Reward(int day) => 3 + (day switch
    {
        3 => 5, 7 => 20, 14 => 30, 21 => 50, 30 => 100,
        >= 1 and <= 30 => 0,
        _ => throw new ArgumentOutOfRangeException(nameof(day))
    });
}
