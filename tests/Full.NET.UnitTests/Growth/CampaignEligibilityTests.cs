using Full.NET.Abstractions.Tenancy;
using Full.NET.Modules.Growth.Features;
using Full.NET.Modules.Tenancy.Features;
using Microsoft.Extensions.Configuration;

namespace Full.NET.UnitTests.Growth;

[TestClass]
public sealed class CampaignEligibilityTests
{
    [TestMethod]
    public void Region_evidence_must_be_unique_verified_and_valid_at_the_occurrence()
    {
        var config = new ConfigurationBuilder().AddInMemoryCollection().Build();
        var current = new CurrentTenantAccessor();
        var scope = (ICurrentTenantContextWriter)current;
        var tenant = Guid.CreateVersion7();
        var user = Guid.CreateVersion7();
        var at = new DateTimeOffset(2026, 12, 30, 0, 0, 0, TimeSpan.Zero);
        var source = new ProductRegionDirectory(current, config);
        bool Matches() => source.Matches("school", 2, user, at, "CN-SH");
        scope.SetTenant(new(tenant, "a", "A"));
        Assert.IsFalse(Matches());
        var record = config.GetSection("FullNet:Tenancy:ProductRegions:0");
        record["TenantId"] = tenant.ToString();
        record["UserId"] = user.ToString();
        record["ProductCode"] = "school";
        record["RegionCode"] = "CN-SH";
        record["AdmissionVersion"] = "2";
        record["FromUtc"] = "2026-12-30T00:00:00Z";
        record["UntilUtc"] = "2026-12-31T00:00:00Z";
        Assert.IsFalse(Matches());
        record["Verified"] = "true";
        Assert.IsTrue(Matches());
        Assert.IsFalse(source.Matches("other", 2, user, at, "CN-SH"));
        Assert.IsFalse(source.Matches("school", 1, user, at, "CN-SH"));
        Assert.IsFalse(source.Matches("school", 2, Guid.CreateVersion7(), at, "CN-SH"));
        Assert.IsFalse(source.Matches("school", 2, user, at, "CN-BJ"));
        Assert.IsFalse(source.Matches("school", 2, user, at.AddTicks(-1), "CN-SH"));
        Assert.IsFalse(source.Matches("school", 2, user, at.AddDays(1), "CN-SH"));
        scope.SetTenant(new(Guid.CreateVersion7(), "b", "B"));
        Assert.IsFalse(Matches());
        scope.SetTenant(new(tenant, "a", "A"));
        var next = config.GetSection("FullNet:Tenancy:ProductRegions:1");
        foreach (var field in record.GetChildren())
            next[field.Key] = field.Value;
        Assert.IsFalse(Matches());
        next["FromUtc"] = "2026-12-30T12:00:00Z";
        Assert.IsTrue(Matches());
        next["UntilUtc"] = "invalid";
        Assert.IsFalse(Matches());
    }

    [TestMethod]
    public void Campaign_choices_require_canonical_regions_and_enabled_group_members()
    {
        Assert.IsTrue(CampaignEligibility.ValidRegions(null));
        Assert.IsTrue(CampaignEligibility.ValidRegions("CN-SH,US,AA-1"));
        foreach (var invalid in new[] { "", "CN,CN", "cn", "US, CN", "2A", "CN-", "CN--SH", "CN,", new string('A', 17),
            string.Join(",", Enumerable.Range(1, 33).Select(index => $"R{index}")) })
            Assert.IsFalse(CampaignEligibility.ValidRegions(invalid));
        Assert.IsTrue(CampaignEligibility.ValidMode("Independent", true, false, false));
        Assert.IsTrue(CampaignEligibility.ValidMode("LoginWorkflow", true, true, false));
        Assert.IsTrue(CampaignEligibility.ValidMode("LoginLearning", true, false, true));
        Assert.IsTrue(CampaignEligibility.ValidMode("WorkflowLearning", false, true, true));
        Assert.IsTrue(CampaignEligibility.ValidMode("Exclusive", true, true, true));
        Assert.IsFalse(CampaignEligibility.ValidMode("LoginLearning", true, true, false));
        Assert.IsFalse(CampaignEligibility.ValidMode("Exclusive", false, true, true));
        Assert.IsFalse(CampaignEligibility.ValidMode("other", true, true, true));
    }
}
