using Full.NET.Abstractions.Tenancy;
using Full.NET.Abstractions.Time;
using Full.NET.Modules.Growth.Features;
using Full.NET.Modules.Tenancy.Features;
using Microsoft.Extensions.Configuration;

namespace Full.NET.UnitTests.Growth;

[TestClass]
public sealed class LearningTests
{
    [TestMethod]
    public void Only_completed_course_facts_in_the_current_tenant_and_admission_are_eligible()
    {
        var config = new ConfigurationBuilder().AddInMemoryCollection().Build();
        var current = new CurrentTenantAccessor();
        var scope = (ICurrentTenantContextWriter)current;
        var source = new ProductLearningSource(current, config, new SystemClock());
        var tenant = Guid.CreateVersion7();
        var record = config.GetSection("FullNet:Tenancy:LearningCompletions:0");
        record["TenantId"] = tenant.ToString();
        record["ProductCode"] = "school";
        record["Id"] = Guid.CreateVersion7().ToString();
        record["UserId"] = Guid.CreateVersion7().ToString();
        record["CourseId"] = Guid.CreateVersion7().ToString();
        record["AdmissionVersion"] = "1";
        record["OccurredAtUtc"] = "2020-01-01T00:00:00Z";
        scope.SetTenant(new(tenant, "a", "A"));
        Assert.IsEmpty(source.List("school", 1));
        record["Completed"] = "true";
        Assert.HasCount(1, source.List("school", 1));
        Assert.IsEmpty(source.List("school", 2));
        Assert.IsEmpty(source.List("other", 1));
        scope.SetTenant(new(Guid.CreateVersion7(), "b", "B"));
        Assert.IsEmpty(source.List("school", 1));
        scope.SetTenant(new(tenant, "a", "A"));
        var replay = config.GetSection("FullNet:Tenancy:LearningCompletions:1");
        foreach (var field in record.GetChildren())
            replay[field.Key] = field.Value;
        Assert.HasCount(1, source.List("school", 1));
        replay["ProductCode"] = "other";
        Assert.IsEmpty(source.List("school", 1));
        Assert.IsEmpty(source.List("other", 1));
        replay["ProductCode"] = "school";
        replay["UserId"] = Guid.CreateVersion7().ToString();
        Assert.IsEmpty(source.List("school", 1));
        replay["Id"] = Guid.CreateVersion7().ToString();
        record["OccurredAtUtc"] = "2100-01-01T00:00:00Z";
        replay["CourseId"] = Guid.Empty.ToString();
        Assert.IsEmpty(source.List("school", 1));
    }

    [TestMethod]
    public void Campaign_budget_is_a_positive_canonical_64_bit_amount()
    {
        foreach (var invalid in new string?[] { null, "", "0", "01", "+1", "1.0", " 1", "1e3", "２", "9223372036854775808" })
            Assert.IsFalse(CampaignService.ValidBudget(invalid, out _));
        Assert.IsTrue(CampaignService.ValidBudget("9223372036854775807", out var limit));
        Assert.AreEqual(long.MaxValue, limit);
    }

    [TestMethod]
    public void Learning_only_campaign_requires_the_authorized_course()
    {
        var config = new ConfigurationBuilder().AddInMemoryCollection().Build();
        var item = config.GetSection("FullNet:Growth:Tasks:0");
        item["TenantId"] = Guid.CreateVersion7().ToString();
        item["ProductCode"] = "school";
        item["ProgramId"] = Guid.CreateVersion7().ToString();
        item["TimeZoneId"] = "Asia/Shanghai";
        item["Enabled"] = "true";
        item["Version"] = "2";
        item["AdmissionVersion"] = "1";
        item["FromUtc"] = "2026-01-01T00:00:00Z";
        item["UntilUtc"] = "2027-01-01T00:00:00Z";
        var rules = new DailyTaskRules(config);
        Assert.IsEmpty(rules.Read());
        var course = Guid.CreateVersion7();
        item["LearningCourseId"] = course.ToString();
        var rule = rules.Read().Single();
        Assert.IsTrue(CampaignService.ValidAmounts(rule, "0", "0", course));
        Assert.IsFalse(CampaignService.ValidAmounts(rule, "0", "0", Guid.CreateVersion7()));
        Assert.IsFalse(CampaignService.ValidAmounts(rule, "0", "0"));
        Assert.IsFalse(CampaignService.ValidAmounts(rule, "1", "0", course));
        var checkin = config.GetSection("FullNet:Growth:Checkins:0");
        checkin["TenantId"] = item["TenantId"];
        checkin["ProductCode"] = "school";
        checkin["Enabled"] = "true";
        checkin["TimeZoneId"] = "UTC";
        Assert.IsEmpty(rules.Read());
        checkin["TimeZoneId"] = item["TimeZoneId"];
        Assert.HasCount(1, rules.Read());
        item["LearningCourseId"] = "invalid";
        Assert.IsEmpty(rules.Read());
    }
}
