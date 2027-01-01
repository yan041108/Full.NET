using Full.NET.Modules.Jobs.Contracts;
using Full.NET.Modules.Jobs.Persistence;
using Full.NET.Modules.Jobs.Scheduling;

namespace Full.NET.UnitTests.Jobs;

/// <summary>单元测试（后台作业）：Job Schedule Calculator。</summary>
[TestClass]
public sealed class JobScheduleCalculatorTests
{
    [TestMethod]
    public void NormalizeTimeZoneId_ConvertsWindowsIdToCanonicalIanaId()
    {
        var normalized = JobScheduleCalculator.NormalizeTimeZoneId(
            "Eastern Standard Time");

        Assert.AreEqual("America/New_York", normalized);
    }

    [TestMethod]
    public void NormalizeTimeZoneId_RejectsUnknownId()
    {
        Assert.ThrowsExactly<TimeZoneNotFoundException>(() =>
            JobScheduleCalculator.NormalizeTimeZoneId(
                "Full.NET/Unknown-Time-Zone"));
    }

    [TestMethod]
    public void GetNextCronOccurrence_AdjustsSpringDstGapToNextValidInstant()
    {
        var next = JobScheduleCalculator.GetNextCronOccurrence(
            "30 2 * * *",
            "America/New_York",
            Utc(2026, 3, 7, 7, 31));

        Assert.AreEqual(Utc(2026, 3, 8, 7, 0), next);
    }

    [TestMethod]
    public void GetNextCronOccurrence_DoesNotDuplicateFixedTimeDuringAutumnOverlap()
    {
        var first = JobScheduleCalculator.GetNextCronOccurrence(
            "30 1 * * *",
            "America/New_York",
            Utc(2026, 11, 1, 4, 0));
        var second = JobScheduleCalculator.GetNextCronOccurrence(
            "30 1 * * *",
            "America/New_York",
            first);

        Assert.AreEqual(Utc(2026, 11, 1, 5, 30), first);
        Assert.AreEqual(Utc(2026, 11, 2, 6, 30), second);
    }

    [TestMethod]
    public void CalculateDue_CompletesOneTimeScheduleAfterSingleExecution()
    {
        var now = Utc(2026, 7, 31, 0, 10);
        var decision = JobScheduleCalculator.CalculateDue(
            Schedule(
                JobTriggerKinds.OneTime,
                JobMisfirePolicies.FireOnce,
                nextExecutionAtUtc: Utc(2026, 7, 31, 0, 5)),
            now);

        Assert.AreEqual(Utc(2026, 7, 31, 0, 5), decision.Occurrences.Single());
        Assert.IsNull(decision.NextExecutionAtUtc);
        Assert.AreEqual(now, decision.CompletedAtUtc);
    }

    [TestMethod]
    public void CalculateDue_ExecutesNormallyLateCronOccurrence()
    {
        var decision = JobScheduleCalculator.CalculateDue(
            Schedule(
                JobTriggerKinds.Cron,
                JobMisfirePolicies.Skip,
                nextExecutionAtUtc: Utc(2026, 7, 31, 0, 5)),
            Utc(2026, 7, 31, 0, 5, 20));

        Assert.AreEqual(Utc(2026, 7, 31, 0, 5), decision.Occurrences.Single());
        Assert.AreEqual(
            Utc(2026, 7, 31, 0, 6),
            decision.NextExecutionAtUtc);
        Assert.IsNull(decision.CompletedAtUtc);
    }

    [TestMethod]
    public void CalculateDue_SkipDropsBacklogWhenMultipleCronPeriodsWereMissed()
    {
        var decision = JobScheduleCalculator.CalculateDue(
            Schedule(
                JobTriggerKinds.Cron,
                JobMisfirePolicies.Skip,
                nextExecutionAtUtc: Utc(2026, 7, 31, 0, 1)),
            Utc(2026, 7, 31, 0, 5, 20));

        Assert.IsEmpty(decision.Occurrences);
        Assert.AreEqual(
            Utc(2026, 7, 31, 0, 6),
            decision.NextExecutionAtUtc);
    }

    [TestMethod]
    public void CalculateDue_FireOnceCollapsesBacklogToLatestMissedOccurrence()
    {
        var decision = JobScheduleCalculator.CalculateDue(
            Schedule(
                JobTriggerKinds.Cron,
                JobMisfirePolicies.FireOnce,
                nextExecutionAtUtc: Utc(2026, 7, 31, 0, 1)),
            Utc(2026, 7, 31, 0, 5, 20));

        Assert.AreEqual(Utc(2026, 7, 31, 0, 5), decision.Occurrences.Single());
        Assert.AreEqual(
            Utc(2026, 7, 31, 0, 6),
            decision.NextExecutionAtUtc);
    }

    [TestMethod]
    public void ExpandCronMacro_MapsDailyMacroToFivePartExpression()
    {
        Assert.AreEqual("0 0 * * *", JobScheduleCalculator.ExpandCronMacro("@daily"));
    }

    [TestMethod]
    public void DescribeCron_ReturnsStableMachineCodeForMacro()
    {
        Assert.AreEqual("jobs.cron.macro.hourly", JobScheduleCalculator.DescribeCron("@hourly"));
    }

    [TestMethod]
    public void GetNextCronOccurrences_ReturnsRequestedCount()
    {
        var occurrences = JobScheduleCalculator.GetNextCronOccurrences(
            "0 9 * * *",
            "UTC",
            Utc(2026, 8, 17, 0, 0),
            3);

        Assert.HasCount(3, occurrences);
        Assert.IsTrue(occurrences[1] > occurrences[0]);
    }

    /// <summary>用调度端实际解析器校验后台月度生成器，覆盖月界、周末和跳过缺少第五周的月份。</summary>
    [TestMethod]
    [DataRow("0 9 L * *", 2, 28, 0)]
    [DataRow("0 9 LW * *", 2, 27, 0)]
    [DataRow("0 9 1W * *", 2, 2, 0)]
    [DataRow("0 9 15W * *", 2, 16, 0)]
    [DataRow("0 9 31W * *", 3, 31, 0)]
    [DataRow("0 9 * * 1#2", 2, 9, 0)]
    [DataRow("0 9 * * 1#5", 3, 30, 0)]
    [DataRow("0 9 * * 5L", 2, 27, 0)]
    [DataRow("0 9 * * 7L", 2, 22, 0)]
    [DataRow("15 0 9 LW * *", 2, 27, 15)]
    public void MonthlyCalendarExpressions_PreviewMatchesDispatch(
        string expression, int month, int day, int second)
    {
        var start = Utc(2026, 2, 1, 0, 0);
        var expected = Utc(2026, month, day, 1, 0, second);
        const string zone = "Asia/Shanghai";
        var preview = JobScheduleCalculator.GetNextCronOccurrences(expression, zone, start, 1);
        Assert.AreEqual(expected, preview.Single());
        Assert.AreEqual(expected, JobScheduleCalculator.GetNextCronOccurrence(expression, zone, start));
    }

    [TestMethod]
    [DataRow("* * * * *")]
    [DataRow("0 * * * * *")]
    [DataRow("@every 60s")]
    public void CatchUp_TakesNewestDueOccurrencesWithinCursorAndWindow(string expression)
    {
        var start = Utc(2026, 7, 31, 0, 0);
        var now = start.AddMinutes(5).AddSeconds(20);
        var schedule = Schedule(JobTriggerKinds.Cron, JobMisfirePolicies.FireOnce, start.AddMinutes(1));
        schedule.CronExpression = expression;
        var result = JobScheduleCalculator.CalculateDue(schedule, now, 3);
        CollectionAssert.AreEqual(new[] { start.AddMinutes(3), start.AddMinutes(4), start.AddMinutes(5) }, result.Occurrences);
        Assert.AreEqual(start.AddMinutes(6), result.NextExecutionAtUtc);
        Assert.IsNull(result.CompletedAtUtc);

        schedule.EndTime = now.AddSeconds(10);
        var last = JobScheduleCalculator.CalculateDue(schedule, now);
        Assert.AreEqual(start.AddMinutes(5), last.Occurrences.Single());
        Assert.AreEqual(now, last.CompletedAtUtc);
        Assert.IsNull(last.NextExecutionAtUtc);
        schedule.NextExecutionAtUtc = start.AddMinutes(4);
        CollectionAssert.AreEqual(new[] { start.AddMinutes(4), start.AddMinutes(5) },
            JobScheduleCalculator.CalculateDue(schedule, now, 10).Occurrences);
        Assert.IsEmpty(JobScheduleCalculator.CalculateDue(schedule, now.AddMinutes(1), 3).Occurrences);
        schedule.MisfirePolicy = JobMisfirePolicies.Skip;
        Assert.IsEmpty(JobScheduleCalculator.CalculateDue(schedule, now, 3).Occurrences);
    }

    [TestMethod]
    public void CatchUp_SecondIntervalKeepsFractionalAnchorAfterYearsOfBacklog()
    {
        var first = Utc(1900, 1, 1, 0, 0).AddMilliseconds(125);
        var schedule = Schedule(JobTriggerKinds.Cron, JobMisfirePolicies.FireOnce, first);
        schedule.CronExpression = "@every 1s";
        var latest = Utc(2026, 1, 1, 0, 0).AddMilliseconds(125);
        var result = JobScheduleCalculator.CalculateDue(schedule, latest, 10);
        Assert.HasCount(10, result.Occurrences);
        Assert.AreEqual(latest.AddSeconds(-9), result.Occurrences[0]);
        Assert.AreEqual(latest, result.Occurrences[^1]);
        Assert.AreEqual(latest.AddSeconds(1), result.NextExecutionAtUtc);
    }

    [TestMethod]
    [DataRow("@every 3600s", "UTC")]
    [DataRow("0 * * * *", "America/New_York")]
    public void ExcludedDates_AppliesToPreviewAndCatchUp(string expression, string zone)
    {
        var day = Utc(2026, 7, 31, 0, 0);
        var first = day.AddHours(-2);
        var now = day.AddHours(1);
        var dates = new HashSet<DateOnly> { new(2026, 7, 31), new(2026, 8, 1) };
        var expectedNext = day.AddDays(2);
        var schedule = Schedule(JobTriggerKinds.Cron, JobMisfirePolicies.FireOnce, first);
        schedule.CronExpression = expression;
        schedule.TimeZoneId = zone;
        var decision = JobScheduleCalculator.CalculateDue(schedule, now, 10, dates);
        CollectionAssert.AreEqual(new[] { first, first.AddHours(1) }, decision.Occurrences);
        Assert.AreEqual(expectedNext, decision.NextExecutionAtUtc);
        CollectionAssert.AreEqual(new[] { first.AddHours(1), expectedNext, expectedNext.AddHours(1) },
            JobScheduleCalculator.GetNextCronOccurrences(expression, zone, first, 3, excludedDates: dates).ToArray());

        schedule.NextExecutionAtUtc = day;
        var excludedCursor = JobScheduleCalculator.CalculateDue(schedule, now, 10, dates);
        Assert.IsEmpty(excludedCursor.Occurrences);
        Assert.AreEqual(expectedNext, excludedCursor.NextExecutionAtUtc);

        schedule.NextExecutionAtUtc = first.AddHours(1);
        schedule.MisfirePolicy = JobMisfirePolicies.Skip;
        var onlyEligible = JobScheduleCalculator.CalculateDue(schedule, now, 10, dates);
        Assert.AreEqual(first.AddHours(1), onlyEligible.Occurrences.Single());
    }

    [TestMethod]
    public void ExcludedDates_SecondIntervalKeepsOriginalFractionalAnchor()
    {
        var day = Utc(2026, 7, 31, 0, 0);
        var first = day.AddSeconds(-1).AddMilliseconds(125);
        var dates = new HashSet<DateOnly> { new(2026, 7, 31) };
        Assert.AreEqual(day.AddDays(1).AddMilliseconds(125),
            JobScheduleCalculator.GetNextCronOccurrence("@every 1s", "UTC", first, dates));
        Assert.IsFalse(JobScheduleCalendar.TryRead(["2026-02-29"], out _));
        Assert.IsFalse(JobScheduleCalendar.TryRead(["2028-02-29", "2028-02-29"], out _));
        Assert.IsTrue(JobScheduleCalendar.TryRead(["2028-02-29"], out _));
    }

    private static JobScheduleRecord Schedule(
        string triggerKind,
        string misfirePolicy,
        DateTimeOffset nextExecutionAtUtc) =>
        new()
        {
            TriggerKind = triggerKind,
            CronExpression = triggerKind == JobTriggerKinds.Cron
                ? "* * * * *"
                : null,
            TimeZoneId = "UTC",
            MisfirePolicy = misfirePolicy,
            NextExecutionAtUtc = nextExecutionAtUtc,
        };

    private static DateTimeOffset Utc(
        int year,
        int month,
        int day,
        int hour,
        int minute,
        int second = 0) =>
        new(year, month, day, hour, minute, second, TimeSpan.Zero);
}
