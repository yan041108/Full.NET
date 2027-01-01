using Full.NET.Abstractions.Messaging;
using Full.NET.Abstractions.Tenancy;
using Full.NET.Abstractions.Time;
using Full.NET.Composition;
using Full.NET.Modules.Growth.Features;
using Full.NET.Modules.Identity.HostUsers;
using Full.NET.Modules.Organization.Features.RegistrationAssignments;
using Full.NET.Modules.Tenancy.Features;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;

namespace Full.NET.UnitTests.Growth;

[TestClass]
public sealed class ActivationTests
{
    [TestMethod]
    public void Product_activation_requires_explicit_first_fact_and_unique_account_evidence()
    {
        var config = new ConfigurationBuilder().AddInMemoryCollection().Build();
        var context = new CurrentTenantAccessor();
        var scope = (ICurrentTenantContextWriter)context;
        var tenant = Guid.CreateVersion7();
        var user = Guid.CreateVersion7();
        var participant = Guid.CreateVersion7();
        var source = new ProductActivationSource(context, config, new SystemClock());
        var directory = new ProductParticipantDirectory(context, config, new SystemClock());
        var fact = config.GetSection("FullNet:Tenancy:ProductActivations:0");
        var identity = config.GetSection("FullNet:Identity:ProductParticipants:0");
        foreach (var entry in new[] { fact, identity })
        {
            entry["TenantId"] = tenant.ToString();
            entry["ProductCode"] = "alpha";
            entry["UserId"] = user.ToString();
            entry["ParticipantId"] = participant.ToString();
        }
        identity["ValidUntilUtc"] = "2100-01-01T00:00:00Z";
        identity["State"] = "Verified";
        fact["Id"] = Guid.CreateVersion7().ToString();
        fact["AdmissionVersion"] = "1";
        fact["OccurredAtUtc"] = "2020-01-01T00:00:00Z";
        scope.SetTenant(new(tenant, "a", "A"));
        Assert.IsEmpty(source.List("alpha", 1));
        fact["FirstActivation"] = "true";
        Assert.AreEqual(participant, directory.Verified("alpha")[user].Current.ParticipantId);
        Assert.AreEqual(participant, source.List("alpha", 1).Single().ParticipantId);
        Assert.IsEmpty(source.List("beta", 1));
        Assert.IsEmpty(source.List("alpha", 2));
        Assert.IsEmpty(directory.Verified("beta"));
        scope.SetTenant(new(Guid.CreateVersion7(), "b", "B"));
        Assert.IsEmpty(source.List("alpha", 1));
        Assert.IsEmpty(directory.Verified("alpha"));
        scope.SetTenant(new(tenant, "a", "A"));
        var other = config.GetSection("FullNet:Identity:ProductParticipants:1");
        foreach (var field in identity.GetChildren())
            other[field.Key] = field.Value;
        other["UserId"] = Guid.CreateVersion7().ToString();
        Assert.IsEmpty(directory.Verified("alpha"));
        var duplicate = config.GetSection("FullNet:Tenancy:ProductActivations:1");
        foreach (var field in fact.GetChildren())
            duplicate[field.Key] = field.Value;
        Assert.HasCount(1, source.List("alpha", 1));
        duplicate["Id"] = Guid.CreateVersion7().ToString();
        Assert.IsEmpty(source.List("alpha", 1));
    }

    [TestMethod]
    public void Merged_identity_requires_disjoint_complete_and_unexpired_proof()
    {
        var config = new ConfigurationBuilder().AddInMemoryCollection().Build();
        var current = new CurrentTenantAccessor();
        var tenant = Guid.CreateVersion7();
        ((ICurrentTenantContextWriter)current).SetTenant(new(tenant, "a", "A"));
        var directory = new ProductParticipantDirectory(current, config, new SystemClock());
        var user = Guid.CreateVersion7();
        var retired = Guid.CreateVersion7();
        var person = Guid.CreateVersion7();
        var proof = config.GetSection("FullNet:Identity:ProductParticipants:0");
        proof["TenantId"] = tenant.ToString();
        proof["ProductCode"] = "alpha";
        proof["State"] = "MergePending";
        proof["UserId"] = user.ToString();
        proof["ParticipantId"] = Guid.CreateVersion7().ToString();
        proof["ValidUntilUtc"] = "2100-01-01T00:00:00Z";
        proof["MergedFrom:0:UserId"] = retired.ToString();
        proof["MergedFrom:0:ParticipantId"] = person.ToString();
        Assert.IsEmpty(directory.Verified("alpha"));
        proof["State"] = "Verified";
        var group = directory.Verified("alpha").Single();
        Assert.AreEqual(user, group.Key);
        Assert.AreEqual(person, group.Value.MergedFrom.Single().ParticipantId);
        proof["MergedFrom:0:ParticipantId"] = "";
        Assert.IsEmpty(directory.Verified("alpha"));
        proof["MergedFrom:0:ParticipantId"] = person.ToString();
        proof["MergedFrom:0:UserId"] = user.ToString();
        Assert.IsEmpty(directory.Verified("alpha"));
        proof["MergedFrom:0:UserId"] = retired.ToString();
        var other = config.GetSection("FullNet:Identity:ProductParticipants:1");
        other["TenantId"] = tenant.ToString();
        other["ProductCode"] = "beta";
        other["UserId"] = retired.ToString();
        other["ParticipantId"] = Guid.CreateVersion7().ToString();
        other["ValidUntilUtc"] = "2020-01-01T00:00:00Z";
        other["State"] = "Verified";
        Assert.HasCount(1, directory.Verified("alpha"));
        other["ProductCode"] = "alpha";
        Assert.IsEmpty(directory.Verified("alpha"));
        other["UserId"] = Guid.CreateVersion7().ToString();
        other["ParticipantId"] = person.ToString();
        Assert.IsEmpty(directory.Verified("alpha"));
        other["TenantId"] = Guid.CreateVersion7().ToString();
        Assert.HasCount(1, directory.Verified("alpha"));
        proof["ValidUntilUtc"] = "2020-01-01T00:00:00Z";
        Assert.IsEmpty(directory.Verified("alpha"));
        proof["ValidUntilUtc"] = "2100-01-01T00:00:00Z";
        proof["MergedFrom:0:MergedFrom:0:UserId"] = Guid.CreateVersion7().ToString();
        Assert.IsEmpty(directory.Verified("alpha"));
    }

    [TestMethod]
    public void Merge_case_review_requires_matching_terminal_receipts_and_escalates_duplicate_credit()
    {
        var one = new CaseClaim(Guid.CreateVersion7(), Guid.CreateVersion7(), 20261230, "Approved", "Approved", true);
        var two = one with { RewardId = Guid.CreateVersion7() };
        Assert.AreEqual("Wait", MergeCases.Decision([one]));
        Assert.AreEqual("Escalate", MergeCases.Decision([one, two]));
        Assert.AreEqual("Wait", MergeCases.Decision([one, two with { Aligned = false }]));
        Assert.AreEqual("Wait", MergeCases.Decision([one, two with { PointsStatus = "Rejected" }]));
        Assert.AreEqual("Wait", MergeCases.Decision([one, two with { Status = "Pending", PointsStatus = "Pending" }]));
        foreach (var status in new[] { "Rejected", "Unavailable", "NoBudget" })
            Assert.AreEqual("Retain", MergeCases.Decision([one, two with { Status = status, PointsStatus = status }]));
    }

    [TestMethod]
    public void Complete_merge_proof_is_order_independent_and_has_a_bounded_history()
    {
        var config = new ConfigurationBuilder().AddInMemoryCollection().Build();
        var current = new CurrentTenantAccessor();
        var tenant = Guid.CreateVersion7();
        ((ICurrentTenantContextWriter)current).SetTenant(new(tenant, "a", "A"));
        var directory = new ProductParticipantDirectory(current, config, new SystemClock());
        var user = Guid.CreateVersion7();
        var proof = config.GetSection("FullNet:Identity:ProductParticipants:0");
        proof["TenantId"] = tenant.ToString();
        proof["ProductCode"] = "alpha";
        proof["State"] = "Verified";
        proof["UserId"] = user.ToString();
        proof["ParticipantId"] = Guid.CreateVersion7().ToString();
        proof["ValidUntilUtc"] = "2100-01-01T00:00:00Z";
        for (var i = 0; i < 15; i++)
        {
            proof[$"MergedFrom:{i}:UserId"] = Guid.CreateVersion7().ToString();
            proof[$"MergedFrom:{i}:ParticipantId"] = Guid.CreateVersion7().ToString();
        }
        var first = directory.Verified("alpha")[user];
        Assert.HasCount(15, first.MergedFrom);
        foreach (var key in new[] { "UserId", "ParticipantId" })
        {
            var a = $"MergedFrom:0:{key}";
            var b = $"MergedFrom:14:{key}";
            (proof[a], proof[b]) = (proof[b], proof[a]);
        }
        CollectionAssert.AreEqual(first.MergedFrom.ToArray(), directory.Verified("alpha")[user].MergedFrom.ToArray());
        proof["MergedFrom:15:UserId"] = Guid.CreateVersion7().ToString();
        proof["MergedFrom:15:ParticipantId"] = Guid.CreateVersion7().ToString();
        Assert.IsEmpty(directory.Verified("alpha"));
    }

    [TestMethod]
    public void Member_activation_stays_with_organization_and_product_scan_only_runs_in_worker()
    {
        var config = new ConfigurationBuilder().AddInMemoryCollection().Build();
        var names = new[] { "Identity", "Tenancy", "Organization", "Points", "Growth" };
        for (var index = 0; index < names.Length; index++)
            config[$"FullNet:Modules:Enabled:{index}"] = names[index];
        foreach (var profile in new[] { FullNetHostProfile.Api, FullNetHostProfile.Worker, FullNetHostProfile.Migrator })
        {
            var services = new ServiceCollection();
            services.AddFullNetApplicationModules(config, profile);
            var worker = profile == FullNetHostProfile.Worker;
            Assert.AreEqual(worker ? 1 : 0, services.Count(x => x.ServiceType == typeof(IHostedService)
                && x.ImplementationType == typeof(ActivationWorker)));
            if (!worker)
                continue;
            Assert.AreEqual(1, services.Count(x => x.ServiceType == typeof(IIntegrationEventHandler)
                && x.ImplementationType == typeof(RegistrationMemberActivatedHandler)));
            var growthHandlers = services.Where(x => x.ServiceType == typeof(IIntegrationEventHandler)
                && x.ImplementationType?.Assembly == typeof(ActivationWorker).Assembly).Select(x => x.ImplementationType!).ToArray();
            CollectionAssert.AreEquivalent(new[] { typeof(GrowthReceiptHandler), typeof(LoginEntryHandler) }, growthHandlers);
        }
    }
}
