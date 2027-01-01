using Full.NET.Abstractions.Tenancy;
using Full.NET.Composition;
using Full.NET.Modules.Points;
using Full.NET.Modules.Points.Domain;
using Full.NET.Modules.Points.Features;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Full.NET.Modules.Points.Persistence;
using Full.NET.Modules.Tenancy.Features;
using Microsoft.Extensions.Configuration;

namespace Full.NET.UnitTests.Points;

[TestClass]
public sealed class PointsTests
{
    [TestMethod]
    public void Official_module_needs_only_identity_and_tenancy()
    {
        var module = new PointsModule();
        CollectionAssert.Contains(FullNetModuleSelection.OfficialModuleNames.ToArray(), module.Name);
        CollectionAssert.AreEquivalent(new[] { "Identity", "Tenancy" }, module.Dependencies.ToArray());
    }

    [TestMethod]
    public void Points_profiles_resolve_only_the_declared_roles_and_fail_without_tenancy()
    {
        var config = new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string, string?>
        {
            ["FullNet:Modules:Enabled:0"] = "Identity",
            ["FullNet:Modules:Enabled:1"] = "Tenancy",
            ["FullNet:Modules:Enabled:2"] = "Points"
        }).Build();
        foreach (var profile in new[] { FullNetHostProfile.Api, FullNetHostProfile.Worker, FullNetHostProfile.Migrator })
        {
            var services = new ServiceCollection();
            services.AddFullNetApplicationModules(config, profile);
            Assert.AreEqual(profile == FullNetHostProfile.Api, services.Any(x => x.ServiceType == typeof(PointsAccess)));
            Assert.AreEqual(profile != FullNetHostProfile.Migrator, services.Any(x => x.ServiceType == typeof(PointsService)));
            Assert.AreEqual(profile == FullNetHostProfile.Worker, services.Any(x =>
                x.ServiceType == typeof(IHostedService) && x.ImplementationType == typeof(PointsExpiryWorker)));
        }
        config["FullNet:Modules:Enabled:1"] = "Settings";
        var failure = Assert.ThrowsExactly<InvalidOperationException>(() =>
            new ServiceCollection().AddFullNetApplicationModules(config, FullNetHostProfile.Api));
        StringAssert.Contains(failure.Message, "Tenancy");
    }

    [TestMethod]
    public void Product_requires_unique_site_client_and_current_tenant_grant()
    {
        var tenant = Guid.CreateVersion7();
        var user = Guid.CreateVersion7();
        var current = new CurrentTenantAccessor();
        current.SetTenant(new(tenant, "a", "A"));
        var config = new ConfigurationBuilder().AddInMemoryCollection().Build();
        var source = new ProductAdmissionDirectory(config, current);
        Assert.IsNull(source.Resolve("a.test", "mobile", user));
        for (int i = 0; i < 2; i++)
        {
            var key = $"FullNet:Tenancy:Products:{i}:";
            config[key + "Code"] = i == 0 ? "first" : "second";
            config[key + "ClientId"] = "mobile";
            config[key + "Host"] = i == 0 ? "a.test" : "b.test";
            config[key + "Users:0"] = user.ToString();
            config[key + "TenantId"] = tenant.ToString();
            config[key + "Enabled"] = "true";
            config[key + "Version"] = "1";
        }
        Assert.AreEqual("first", source.Resolve("a.test", "mobile", user)?.ProductCode);
        Assert.AreEqual("second", source.Resolve("b.test", "mobile", user)?.ProductCode);
        Assert.IsNull(source.Resolve("a.test", "web", user));
        Assert.IsNull(source.Resolve("a.test", "mobile", Guid.CreateVersion7()));
        config["FullNet:Tenancy:Products:1:Host"] = "a.test";
        Assert.IsNull(source.Resolve("a.test", "mobile", user));
        config["FullNet:Tenancy:Products:0:Enabled"] = "false";
        Assert.AreEqual("second", source.Resolve("a.test", "mobile", user)?.ProductCode);
        current.SetTenant(new(Guid.CreateVersion7(), "b", "B"));
        Assert.IsNull(source.Resolve("a.test", "mobile", user));
    }

    [TestMethod]
    public void Reserve_and_approval_reject_overflow_self_approval_and_invalid_transitions()
    {
        var actor = Guid.CreateVersion7();
        var plan = new ProgramRow(actor, actor, "test", actor, actor, actor, null, long.MaxValue, 50,
            long.MaxValue - 150, 365, "Draft", 1, 1, DateTimeOffset.UtcNow);
        Assert.IsFalse(PointsRules.Allows(plan, actor, "Active"));
        Assert.IsTrue(PointsRules.Allows(plan, Guid.CreateVersion7(), "Active"));
        Assert.IsFalse(PointsRules.Allows(plan, actor, "Archived"));
        Assert.IsFalse(PointsRules.CanReserve(plan, 1));
        Assert.IsTrue(PointsRules.CanReserve(plan with { Status = "Active" }, 100));
        Assert.IsFalse(PointsRules.CanReserve(plan with { Status = "Active" }, long.MaxValue));
        Assert.IsTrue(PointsRules.TryAmount("9223372036854775807", out _));
        foreach (var value in new[] { "0", "01", "-1", "1e2", " 3", "9223372036854775808" })
            Assert.IsFalse(PointsRules.TryAmount(value, out _));
    }

    [TestMethod]
    public void Replay_requires_contiguous_entries_and_nonnegative_intermediate_balances()
    {
        var id = Guid.CreateVersion7();
        var row = new LedgerRow(id, id, "test", id, id, id, 1, id, id, "Reserve", 0, 100, DateTimeOffset.UtcNow);
        var replay = new WalletReplay();
        Assert.IsTrue(replay.Append(row));
        Assert.IsFalse(replay.Append(row));
        Assert.IsFalse(replay.Append(row with { SequenceNo = 3 }));
        Assert.IsFalse(replay.Append(row with { SequenceNo = 2, PendingDelta = -101 }));
        Assert.IsTrue(replay.Append(row with { SequenceNo = 2, PendingDelta = -100, AvailableDelta = 100 }));
        Assert.AreEqual(100L, replay.Available);
        Assert.AreEqual(0L, replay.Pending);
        var hold = row with { SequenceNo = 3, EntryKind = "Freeze", AvailableDelta = -100, FrozenDelta = 100, PendingDelta = 0 };
        Assert.IsTrue(replay.Append(hold));
        Assert.AreEqual(100L, replay.Frozen);
        Assert.AreEqual(0L, replay.Available);
        var release = hold with { SequenceNo = 4, EntryKind = "Released", AvailableDelta = 40, FrozenDelta = -100, ExpiredAmount = 60 };
        Assert.IsFalse(replay.Append(release with { FrozenDelta = -101 }));
        Assert.IsFalse(replay.Append(release with { ExpiredAmount = -1 }));
        Assert.IsTrue(replay.Append(release));
        Assert.AreEqual(0L, replay.Frozen);
        Assert.AreEqual(40L, replay.Available);
        var debt = row with { SequenceNo = 5, EntryKind = "Debt", PendingDelta = 0, DebtDelta = 60 };
        Assert.IsTrue(replay.Append(debt));
        var offset = debt with { SequenceNo = 6, EntryKind = "DebtOffset", DebtDelta = -40 };
        Assert.IsFalse(replay.Append(offset));
        Assert.IsTrue(replay.Append(offset with { AvailableDelta = -40 }));
        var clear = debt with { SequenceNo = 7, EntryKind = "DebtCleared", DebtDelta = -20 };
        Assert.IsFalse(replay.Append(clear with { DebtDelta = -21 }));
        Assert.IsTrue(replay.Append(clear));
        Assert.AreEqual(0L, replay.Debt);
    }
}
