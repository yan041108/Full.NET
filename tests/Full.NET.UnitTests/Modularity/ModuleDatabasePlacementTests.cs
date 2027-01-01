using Full.NET.Composition;

namespace Full.NET.UnitTests.Modularity;

/// <summary>检查组合根归属，无连接和真实凭据。</summary>
[TestClass]
public sealed class ModuleDatabasePlacementTests
{
    [TestMethod]
    public void Single_covers_every_compiled_preset_without_unknown_fallback()
    {
        foreach (var modules in new[] { FullNetModuleSelection.OfficialModuleNames, FullNetModuleSelection.MinimalPresetModuleNames,
            FullNetModuleSelection.PlatformPresetModuleNames, FullNetModuleSelection.SaasPresetModuleNames,
            FullNetModuleSelection.EnterprisePresetModuleNames, FullNetModuleSelection.ContentPresetModuleNames })
        {
            var placement = ModuleDatabasePlacement.Single(modules);
            foreach (var module in modules) Assert.AreEqual("default", placement.PrimaryFor(module));
            Assert.ThrowsExactly<InvalidOperationException>(() => placement.PrimaryFor("identity"));
            Assert.ThrowsExactly<InvalidOperationException>(() => placement.PrimaryFor("Unknown"));
        }
    }

    [TestMethod]
    public void Explicit_groups_are_frozen_and_follow_the_query_catalog()
    {
        string[] core = ["Identity", "Organization"];
        string[] enabled = [.. core, "Notifications"];
        var placement = ModuleDatabasePlacement.Create(enabled, [
            new("platform", "core-write", core), new("notify", "notify-write", ["Notifications"])]);
        core[0] = "Notifications";
        Assert.AreEqual("core-write", placement.PrimaryFor("Identity"));
        Assert.AreEqual("core-write", placement.PrimaryFor("Organization"));
        Assert.AreEqual("notify-write", placement.PrimaryFor("Notifications"));
        Assert.ThrowsExactly<InvalidOperationException>(() => ModuleDatabasePlacement.Create(enabled, [
            new("platform", "core-write", ["Identity"]), new("notify", "notify-write", ["Organization", "Notifications"])]));
    }

    [TestMethod]
    public void Invalid_mappings_fail_before_connection_resolution()
    {
        static void Reject(params ModuleDatabaseGroup[] groups) =>
            Assert.ThrowsExactly<InvalidOperationException>(() => ModuleDatabasePlacement.Create(["Identity", "Notifications"], groups));
        var core = new ModuleDatabaseGroup("core", "primary", ["Identity"]);
        Reject();
        Reject(core);
        Reject(core, new("notify", "secondary", ["Notifications", "Jobs"]));
        Reject(core, new("notify", "secondary", ["Notifications", "Identity"]));
        Reject(core, new("notify", "secondary", ["Notifications"]), new("other", "unused", []));
        Reject(core, new("core", "secondary", ["Notifications"]));
        Reject(core, new("notify", "primary", ["Notifications"]));
        Reject(core, new("notify", "Secondary", ["Notifications"]));
        Reject(core, new(new string('n', 64), "secondary", ["Notifications"]));
        Assert.ThrowsExactly<InvalidOperationException>(() => ModuleDatabasePlacement.Single(["Identity", "Unknown"]));
        Assert.ThrowsExactly<InvalidOperationException>(() => ModuleDatabasePlacement.Single(["Identity", "Identity"]));
    }
}
