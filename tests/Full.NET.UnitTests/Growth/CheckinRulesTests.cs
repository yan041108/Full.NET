using Full.NET.Abstractions.Messaging;
using Full.NET.Composition;
using Full.NET.Modules.Growth.Domain;
using Full.NET.Modules.Growth.Features;
using Full.NET.Modules.Points.Features;
using Full.NET.Modules.Points.Contracts;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;

namespace Full.NET.UnitTests.Growth;

[TestClass]
public sealed class CheckinRulesTests
{
    [TestMethod]
    public void Thirty_day_checkin_cycle_is_295_and_resets_after_gap_or_milestone()
    {
        var start = new DateOnly(2026, 12, 15);
        int? previous = null;
        var streak = 0;
        var sum = 0;
        for (var i = 0; i < 30; i++)
        {
            var date = start.AddDays(i);
            streak = CheckinRules.Next(date, previous, streak);
            Assert.AreEqual(i + 1, streak);
            sum += CheckinRules.Reward(streak);
            previous = CheckinRules.Key(date);
        }
        Assert.AreEqual(295, sum);
        Assert.AreEqual(1, CheckinRules.Next(start.AddDays(30), previous, streak));
        Assert.AreEqual(1, CheckinRules.Next(start.AddDays(31), previous, 6));
        Assert.AreEqual(3, CheckinRules.Reward(1));
        Assert.AreEqual(103, CheckinRules.Reward(30));
    }

    [TestMethod]
    public void Local_midnight_and_clock_changes_use_calendar_days()
    {
        var ny = TimeZoneInfo.FindSystemTimeZoneById("America/New_York");
        var sh = TimeZoneInfo.FindSystemTimeZoneById("Asia/Shanghai");
        var instant = new DateTimeOffset(2026, 3, 8, 16, 0, 0, TimeSpan.Zero);
        Assert.AreEqual(20260309, CheckinRules.Key(CheckinRules.Day(instant, sh)));
        Assert.AreEqual(20260308, CheckinRules.Key(CheckinRules.Day(instant.AddSeconds(-1), sh)));
        Assert.AreEqual(20260308, CheckinRules.Key(CheckinRules.Day(instant, ny)));
        var before = new DateTimeOffset(2026, 3, 8, 5, 0, 0, TimeSpan.Zero);
        Assert.AreEqual(3, CheckinRules.Next(CheckinRules.Day(before.AddHours(23), ny),
            CheckinRules.Key(CheckinRules.Day(before, ny)), 2));
        var repeated = new DateTimeOffset(2026, 11, 1, 5, 30, 0, TimeSpan.Zero);
        Assert.AreEqual(CheckinRules.Day(repeated, ny), CheckinRules.Day(repeated.AddHours(1), ny));
    }

    [TestMethod]
    public void Task_rules_bind_each_login_client_once_and_reject_overlapping_versions()
    {
        var config = new ConfigurationBuilder().AddInMemoryCollection().Build();
        var rules = new DailyTaskRules(config);
        Assert.IsEmpty(rules.Read());
        var tenant = Guid.CreateVersion7();
        var program = Guid.CreateVersion7();
        for (var i = 0; i < 2; i++)
        {
            var item = config.GetSection($"FullNet:Growth:Tasks:{i}");
            item["TenantId"] = tenant.ToString();
            item["ProductCode"] = "alpha";
            item["ProgramId"] = program.ToString();
            item["TimeZoneId"] = "Asia/Shanghai";
            item["Enabled"] = "true";
            item["Version"] = i == 0 ? "1" : "2";
            item["AdmissionVersion"] = "1";
            item["LoginClientId"] = "mobile";
            item["FromUtc"] = "2026-01-01T00:00:00Z";
            item["UntilUtc"] = "2027-01-01T00:00:00Z";
            if (i == 0)
            {
                var first = rules.Read().Single();
                Assert.IsTrue(first.Covers(first.From));
                Assert.IsFalse(first.Covers(first.Until));
            }
        }
        Assert.IsEmpty(rules.Read());
        var other = config.GetSection("FullNet:Growth:Tasks:1");
        other["TenantId"] = Guid.CreateVersion7().ToString();
        Assert.IsEmpty(rules.Read());
        other["LoginClientId"] = "second";
        Assert.HasCount(2, rules.Read());
        other["TimeZoneId"] = "Invalid/Zone";
        Assert.AreEqual(tenant, rules.Read().Single().TenantId);
        other["TimeZoneId"] = "UTC";
        other["LoginClientId"] = "mobile";
        other["WorkflowDefinitionVersionId"] = Guid.CreateVersion7().ToString();
        other["BusinessType"] = "course";
        var independent = rules.Read().Single();
        Assert.IsNull(independent.LoginClient);
        Assert.IsNotNull(independent.WorkflowVersion);
    }

    [TestMethod]
    public void Campaign_amounts_are_bounded_and_cannot_enable_an_untrusted_source()
    {
        var source = new DailyRule(Guid.CreateVersion7(), "education", Guid.CreateVersion7(), 1, 1,
            DateTimeOffset.UnixEpoch, DateTimeOffset.MaxValue, TimeZoneInfo.Utc, "web", Guid.CreateVersion7(), "course");
        Assert.IsTrue(CampaignService.ValidAmounts(source, "4", "4"));
        Assert.IsTrue(CampaignService.ValidAmounts(source with { LoginClient = null }, "0", "1"));
        Assert.IsTrue(CampaignService.ValidAmounts(source with { WorkflowVersion = null }, "2", "0"));
        Assert.IsFalse(CampaignService.ValidAmounts(source with { LoginClient = null }, "1", "1"));
        Assert.IsFalse(CampaignService.ValidAmounts(source with { WorkflowVersion = null }, "1", "1"));
        Assert.IsFalse(CampaignService.ValidAmounts(source, "0", "0"));
        foreach (var invalid in new string?[] { null, "", "-1", "02", "5", "a", "２" })
        {
            Assert.IsFalse(CampaignService.ValidAmounts(source, invalid, "1"));
            Assert.IsFalse(CampaignService.ValidAmounts(source, "1", invalid));
        }
    }

    [TestMethod]
    public void Only_combined_worker_owns_the_growth_routes()
    {
        var config = new ConfigurationBuilder().AddInMemoryCollection().Build();
        config["FullNet:Modules:Enabled:0"] = "Identity";
        config["FullNet:Modules:Enabled:1"] = "Tenancy";
        config["FullNet:Modules:Enabled:2"] = "Points";
        var standalone = new ServiceCollection();
        standalone.AddFullNetApplicationModules(config, FullNetHostProfile.Worker);
        Assert.IsFalse(standalone.Any(x => x.ImplementationType == typeof(GrowthRewardHandler)
            || x.ImplementationType == typeof(LoginEntryHandler) || x.ImplementationType == typeof(GrowthReceiptHandler) || x.ServiceType == typeof(GrowthReceiptWriter)));
        Assert.IsFalse(standalone.Any(x => x.ServiceType == typeof(IGrowthSettlement)));
        config["FullNet:Modules:Enabled:3"] = "Growth";
        foreach (var role in new[] { FullNetHostProfile.Worker, FullNetHostProfile.Api, FullNetHostProfile.Migrator })
        {
            var services = new ServiceCollection();
            services.AddFullNetApplicationModules(config, role);
            foreach (var handler in new[] { typeof(GrowthRewardHandler), typeof(GrowthReceiptHandler), typeof(LoginEntryHandler) })
                Assert.AreEqual(role == FullNetHostProfile.Worker ? 1 : 0, services.Count(x =>
                    x.ServiceType == typeof(IIntegrationEventHandler) && x.ImplementationType == handler));
            Assert.AreEqual(role == FullNetHostProfile.Api, services.Any(x => x.ServiceType == typeof(CheckinService)));
            Assert.AreEqual(role == FullNetHostProfile.Api, services.Any(x => x.ServiceType == typeof(LoginEntry)));
            Assert.AreEqual(role == FullNetHostProfile.Migrator ? 0 : 1, services.Count(x => x.ServiceType == typeof(IGrowthSettlement)));
        }
        config["FullNet:Modules:Enabled:2"] = "Settings";
        Assert.ThrowsExactly<InvalidOperationException>(() =>
            new ServiceCollection().AddFullNetApplicationModules(config, FullNetHostProfile.Worker));
    }
}
