using Full.NET.Abstractions.Messaging;
using Full.NET.Composition;
using Full.NET.Modules.Mall;
using Full.NET.Modules.Mall.Features;
using Full.NET.Modules.Points.Contracts;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;

namespace Full.NET.UnitTests.Mall;

[TestClass]
public sealed class MallTests
{
    [TestMethod]
    public void Mall_requires_points_but_no_growth_and_only_worker_consumes_orders()
    {
        var config = new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string, string?>
        {
            ["FullNet:Modules:Enabled:0"] = "Identity",
            ["FullNet:Modules:Enabled:1"] = "Tenancy",
            ["FullNet:Modules:Enabled:2"] = "Points",
            ["FullNet:Modules:Enabled:3"] = "Mall"
        }).Build();
        CollectionAssert.Contains(FullNetModuleSelection.OfficialModuleNames.ToArray(), new MallModule().Name);
        foreach (var profile in new[] { FullNetHostProfile.Api, FullNetHostProfile.Worker, FullNetHostProfile.Migrator })
        {
            var services = new ServiceCollection();
            services.AddFullNetApplicationModules(config, profile);
            Assert.AreEqual(profile == FullNetHostProfile.Api, services.Any(x => x.ServiceType == typeof(MallService)));
            Assert.AreEqual(profile != FullNetHostProfile.Migrator, services.Any(x => x.ServiceType == typeof(IMallLedger)));
            Assert.AreEqual(profile == FullNetHostProfile.Worker, services.Any(x =>
                x.ServiceType == typeof(IIntegrationEventHandler) && x.ImplementationType == typeof(OrderHandler)));
        }
        config["FullNet:Modules:Enabled:2"] = "Settings";
        var failure = Assert.ThrowsExactly<InvalidOperationException>(() =>
            new ServiceCollection().AddFullNetApplicationModules(config, FullNetHostProfile.Api));
        StringAssert.Contains(failure.Message, "Points");
    }

    [TestMethod]
    public void Recovery_only_requeues_matching_open_steps_after_cooldown()
    {
        foreach (var (order, points) in new[]
        {
            ("Pending", "Missing"), ("Pending", "Declined"), ("Pending", "Frozen"),
            ("Granted", "Frozen"), ("Granted", "Consumed"), ("Cancelling", "Released"),
            ("Cancelling", "Missing"), ("Refunding", "Consumed"), ("AppealRefunding", "Refunded")
        })
        {
            Assert.AreEqual("Waiting", MallService.RecoveryDecision(order, points, true));
            Assert.AreEqual("Retry", MallService.RecoveryDecision(order, points, false));
        }
        foreach (var (order, points) in new[]
        {
            ("Pending", "Consumed"), ("Granted", "Missing"), ("Refunding", "Missing"),
            ("AppealRefunding", "Frozen"), ("Cancelling", "Consumed"), ("Completed", "Refunded"),
            ("Pending", "Mismatch"), ("Unknown", "Frozen")
        })
            Assert.AreEqual("Conflict", MallService.RecoveryDecision(order, points, false));
        Assert.AreEqual("Blocked", MallService.RecoveryDecision("Pending", "Unavailable", false));
        Assert.AreEqual("Closed", MallService.RecoveryDecision("AppealRefunded", "Refunded", false));
        Assert.AreEqual("Closed", MallService.RecoveryDecision("Cancelled", "Declined", false));
    }

    [TestMethod]
    public void Prices_and_capacity_are_bounded_canonical_integers()
    {
        Assert.IsTrue(MallService.Valid("9223372036854775807", 0, out var price));
        Assert.AreEqual(long.MaxValue, price);
        foreach (var invalid in new[] { "01", "0", "-1", "1.2", "1e2", "+1", " 40", "9223372036854775808" })
            Assert.IsFalse(MallService.Valid(invalid, 1, out _));
        Assert.IsFalse(MallService.Valid("1", -1, out _));
        Assert.IsFalse(MallService.Valid("1", int.MaxValue, out _));
    }
}
