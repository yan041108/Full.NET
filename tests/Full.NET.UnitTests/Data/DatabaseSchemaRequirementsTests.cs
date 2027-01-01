using Full.NET.Data.Abstractions;

namespace Full.NET.UnitTests.Data;

/// <summary>就绪探针与 Migrator 使用同一套完整或预设迁移要求。</summary>
[TestClass]
public sealed class DatabaseSchemaRequirementsTests
{
    [TestMethod]
    [DataRow(DatabaseProvider.TiDb)]
    [DataRow(DatabaseProvider.OceanBase)]
    public void Distributed_increment_keeps_baseline_identity_and_excludes_other_repairs(DatabaseProvider provider)
    {
        const string contract = "009_UuidBinaryContract.sql";
        const string files = "130_FilesFolder.sql";
        const string increment = "385_RegionsTreeRevision.sql";
        var initial = DatabaseSchemaRequirements.ProviderScripts(provider, [contract, files]);
        var upgraded = DatabaseSchemaRequirements.ProviderScripts(provider, [contract, files, increment]);
        Assert.AreEqual(1, initial.Length);
        Assert.AreEqual(2, upgraded.Length);
        Assert.AreEqual(initial[0], upgraded[0]);
        StringAssert.StartsWith(initial[0], $"Full.NET.Migrations.DbUp.Baselines.{provider}.sql.");
        Assert.AreEqual($"Full.NET.Migrations.DbUp.Migrations.{provider}.{increment}", upgraded[1]);
        Assert.ThrowsExactly<InvalidOperationException>(() => DatabaseSchemaRequirements.ProviderScripts(provider, [increment]));

        const string serialRules = "039_SerialNumbers.sql";
        const string serialCommands = "316_SerialRuleApprovalCommands.sql";
        const string serialEnableApproval = "387_SerialRuleEnableApproval.sql";
        var approvalBaseline = DatabaseSchemaRequirements.ProviderScripts(provider, [contract, serialRules, serialCommands]);
        var approvalUpgrade = DatabaseSchemaRequirements.ProviderScripts(provider, [contract, serialRules, serialCommands, serialEnableApproval]);
        CollectionAssert.AreEqual(new[] { approvalBaseline[0], $"Full.NET.Migrations.DbUp.Migrations.{provider}.{serialEnableApproval}" },
            approvalUpgrade);
        Assert.ThrowsExactly<InvalidOperationException>(() =>
            DatabaseSchemaRequirements.ProviderScripts(provider, [contract, serialRules, serialEnableApproval]));
    }

    [TestMethod]
    public void OceanBase_binding_lock_follows_subscription_grants_and_requires_the_binding_table()
    {
        const string uuid = "009_UuidBinaryContract.sql";
        const string binding = "163_WeChatMiniProgramBinding.sql";
        const string grants = "284_NotificationsSubscriptionGrant.sql";
        var scripts = DatabaseSchemaRequirements.ProviderScripts(DatabaseProvider.OceanBase, [uuid, binding, grants]);
        Assert.HasCount(2, scripts);
        Assert.AreEqual("Full.NET.Migrations.DbUp.Migrations.OceanBase.395_NotificationBindingLock.sql", scripts[1]);
        Assert.HasCount(1, DatabaseSchemaRequirements.ProviderScripts(DatabaseProvider.OceanBase, [uuid, binding]));
        Assert.HasCount(1, DatabaseSchemaRequirements.ProviderScripts(DatabaseProvider.TiDb, [uuid, binding, grants]));
        Assert.ThrowsExactly<InvalidOperationException>(() =>
            DatabaseSchemaRequirements.ProviderScripts(DatabaseProvider.OceanBase, [uuid, grants]));
    }

    [TestMethod]
    public void OceanBase_notification_locks_follow_the_quota_preset_without_changing_its_baseline()
    {
        const string uuid = "009_UuidBinaryContract.sql";
        const string intent = "104_NotificationsPlatformExtension.sql";
        const string quota = "281_NotificationsQuotaGovernance.sql";
        const string upgrade = "Full.NET.Migrations.DbUp.Migrations.OceanBase.388_NotificationWorkerLocks.sql";
        var oceanBase = DatabaseSchemaRequirements.ProviderScripts(DatabaseProvider.OceanBase, [uuid, intent, quota]);
        Assert.HasCount(2, oceanBase);
        Assert.AreEqual(upgrade, oceanBase[1]);
        StringAssert.EndsWith(oceanBase[0], Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(
            System.Text.Encoding.UTF8.GetBytes(string.Join("\n", uuid, intent, quota)))));
        Assert.HasCount(1, DatabaseSchemaRequirements.ProviderScripts(DatabaseProvider.OceanBase, [uuid, intent]));
        Assert.HasCount(1, DatabaseSchemaRequirements.ProviderScripts(DatabaseProvider.TiDb, [uuid, intent, quota]));
        Assert.ThrowsExactly<InvalidOperationException>(() =>
            DatabaseSchemaRequirements.ProviderScripts(DatabaseProvider.OceanBase, [uuid, quota]));
    }

    [TestMethod]
    [DataRow(DatabaseProvider.TiDb)]
    [DataRow(DatabaseProvider.OceanBase)]
    public void Activity_increments_require_their_owning_tables(DatabaseProvider provider)
    {
        const string uuid = "009_UuidBinaryContract.sql";
        const string learning = "411_GrowthLearning.sql";
        const string daily = "412_PointsDailyTasks.sql";
        const string campaign = "413_GrowthCampaignBudget.sql";
        const string budget = "414_PointsCampaignBudget.sql";
        const string holds = "416_PointsRedemptions.sql";
        Assert.ThrowsExactly<InvalidOperationException>(() =>
            DatabaseSchemaRequirements.ProviderScripts(provider, [uuid, holds, "405_GrowthCampaigns.sql"]));
        const string eligibility = "415_GrowthEligibility.sql";
        Assert.ThrowsExactly<InvalidOperationException>(() =>
            DatabaseSchemaRequirements.ProviderScripts(provider, [uuid, eligibility, "400_PointsFoundation.sql"]));
        Assert.ThrowsExactly<InvalidOperationException>(() =>
            DatabaseSchemaRequirements.ProviderScripts(provider, [uuid, campaign, "400_PointsFoundation.sql"]));
        Assert.ThrowsExactly<InvalidOperationException>(() =>
            DatabaseSchemaRequirements.ProviderScripts(provider, [uuid, budget, "405_GrowthCampaigns.sql"]));
        Assert.ThrowsExactly<InvalidOperationException>(() =>
            DatabaseSchemaRequirements.ProviderScripts(provider, [uuid, learning, "400_PointsFoundation.sql"]));
        Assert.ThrowsExactly<InvalidOperationException>(() =>
            DatabaseSchemaRequirements.ProviderScripts(provider, [uuid, daily, "405_GrowthCampaigns.sql"]));
        var scripts = DatabaseSchemaRequirements.ProviderScripts(provider,
            [uuid, daily, learning, campaign, budget, eligibility, holds, "400_PointsFoundation.sql", "405_GrowthCampaigns.sql"]);
        Assert.HasCount(9, scripts);
        StringAssert.EndsWith(scripts[^6], learning);
        StringAssert.EndsWith(scripts[^5], daily);
        StringAssert.EndsWith(scripts[^4], campaign);
        StringAssert.EndsWith(scripts[^3], budget);
        StringAssert.EndsWith(scripts[^2], eligibility);
        StringAssert.EndsWith(scripts[^1], holds);
    }

    [TestMethod]
    [DataRow(DatabaseProvider.SqlServer)]
    [DataRow(DatabaseProvider.MySql)]
    public void Latest_release_migration_is_required_and_preset_is_respected(DatabaseProvider provider)
    {
        var root = Path.Combine(Path.GetTempPath(), "fullnet-schema-test-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(root);
        try
        {
            var options = new FrameworkManifestMigrationOptions { ContentRoot = root };
            var all = DatabaseSchemaRequirements.Read(provider, options);
            Assert.IsTrue(all.Any(name => name.EndsWith("322_PaymentOrderIdempotency.sql", StringComparison.Ordinal)));
            File.WriteAllText(Path.Combine(root, "framework-manifest.json"),
                """{"migrationInventory":{"selectionStatus":"preset-test","scripts":[{"name":"322_PaymentOrderIdempotency.sql"}]}}""");
            var subset = DatabaseSchemaRequirements.Read(provider, options);
            Assert.AreEqual(1, subset.Count);
            Assert.IsTrue(all.Contains(subset.Single()));
            File.WriteAllText(Path.Combine(root, "framework-manifest.json"),
                """{"migrationInventory":{"selectionStatus":"preset-test","scripts":[{"name":"999_Missing.sql"}]}}""");
            Assert.ThrowsExactly<InvalidOperationException>(() => DatabaseSchemaRequirements.Read(provider, options));
        }
        finally { Directory.Delete(root, recursive: true); }
    }
}
