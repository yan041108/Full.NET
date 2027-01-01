using Dapper;
using Full.NET.Data.Abstractions;
using Full.NET.Migrations.DbUp;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using MySqlConnector;

namespace Full.NET.IntegrationTests.Migrations;

public sealed partial class MySqlProtocolEngineBoundaryTests
{
    [TestMethod]
    public Task OceanBase_notification_lock_upgrade_resumes_and_rejects_routine_drift() =>
        WithDatabaseAsync(true, (settings, _, token) => VerifyOceanBaseNotificationLockUpgradeAsync(settings, token));

    [TestMethod]
    public Task OceanBase_subscription_lock_preserves_the_binding_preset_and_rejects_drift() =>
        WithDatabaseAsync(true, async (settings, _, token) =>
        {
            await using var admin = new MySqlConnection(settings.ConnectionString);
            await admin.OpenAsync(token);
            CommandDefinition Sql(string text) => new(text, cancellationToken: token);
            await admin.ExecuteAsync(Sql("CREATE DATABASE fullnet_binding_lock"));
            settings.Database = "fullnet_binding_lock";
            await admin.ChangeDatabaseAsync(settings.Database, token);
            var root = Directory.CreateTempSubdirectory("fullnet-binding-lock-");
            try
            {
                var manifest = new FrameworkManifestMigrationOptions { ContentRoot = root.FullName };
                await File.WriteAllTextAsync(Path.Combine(root.FullName, manifest.RelativePath), """
                    {"migrationInventory":{"selectionStatus":"preset-test","scripts":[
                      {"name":"009_UuidBinaryContract.sql"},{"name":"163_WeChatMiniProgramBinding.sql"},
                      {"name":"284_NotificationsSubscriptionGrant.sql"}]}}
                    """, token);
                var runner = new DbUpMigrationRunner(Options.Create(new DatabaseOptions
                {
                    Provider = DatabaseProvider.OceanBase, ConnectionString = settings.ConnectionString,
                    MySqlGuidStorageMode = MySqlGuidStorageMode.Binary16, OceanBaseTenant = "test",
                }), NullLoggerFactory.Instance, Options.Create(new UuidBinaryContractOptions()),
                    Options.Create(new PreV1NamingContractOptions()), Options.Create(manifest));
                Assert.AreEqual(2, (await runner.MigrateAsync(token)).ExecutedScriptCount);
                var baseline = Sql("SELECT ScriptHash FROM SchemaVersions WHERE ScriptNumber=0");
                var original = await admin.QuerySingleAsync<string>(baseline);
                // 在独立空库中还原只有冻结表的旧预设，再验证迁移仅追加绑定锁过程。
                var drop = Sql("DROP PROCEDURE fn_notifications_lock_wechat_binding");
                await admin.ExecuteAsync(drop);
                Assert.AreEqual(1, await admin.ExecuteAsync(Sql("""
                    DELETE FROM SchemaVersions
                    WHERE ScriptName='Full.NET.Migrations.DbUp.Migrations.OceanBase.395_NotificationBindingLock.sql'
                    """)));
                Assert.AreEqual(1, (await runner.MigrateAsync(token)).ExecutedScriptCount);
                Assert.AreEqual(original, await admin.QuerySingleAsync<string>(baseline));
                Assert.AreEqual(0, (await runner.MigrateAsync(token)).ExecutedScriptCount);
                await admin.ExecuteAsync(drop);
                await admin.ExecuteAsync(Sql("""
                    CREATE PROCEDURE fn_notifications_lock_wechat_binding(IN p_Scope VARCHAR(64), IN p_UserId BINARY(16), IN p_AppId VARCHAR(32))
                    SQL SECURITY INVOKER
                    SELECT Id FROM fn_notifications_wechat_miniprogram_binding WHERE UserId=p_UserId
                    """));
                var drift = await Assert.ThrowsExactlyAsync<InvalidOperationException>(() => runner.MigrateAsync(token));
                StringAssert.Contains(drift.Message, "fn_notifications_lock_wechat_binding");
                StringAssert.Contains(drift.Message, "定义发生变化");
            }
            finally
            {
                root.Delete(true);
            }
        });

    private static async Task VerifyOceanBaseNotificationLockUpgradeAsync(
        MySqlConnectionStringBuilder settings, CancellationToken token)
    {
        await using var admin = new MySqlConnection(settings.ConnectionString);
        await admin.OpenAsync(token);
        CommandDefinition Sql(string text) => new(text, cancellationToken: token);
        await admin.ExecuteAsync(Sql("CREATE DATABASE fullnet_notification_locks"));
        settings.Database = "fullnet_notification_locks";
        await admin.ChangeDatabaseAsync(settings.Database, token);

        var root = Directory.CreateTempSubdirectory("fullnet-notification-lock-migration-");
        try
        {
            var manifest = new FrameworkManifestMigrationOptions { ContentRoot = root.FullName };
            await File.WriteAllTextAsync(Path.Combine(root.FullName, manifest.RelativePath), """
                {"migrationInventory":{"selectionStatus":"preset-test","scripts":[
                  {"name":"009_UuidBinaryContract.sql"},{"name":"104_NotificationsPlatformExtension.sql"},
                  {"name":"281_NotificationsQuotaGovernance.sql"}]}}
                """, token);
            var runner = new DbUpMigrationRunner(Options.Create(new DatabaseOptions
            {
                Provider = DatabaseProvider.OceanBase,
                ConnectionString = settings.ConnectionString,
                MySqlGuidStorageMode = MySqlGuidStorageMode.Binary16,
                OceanBaseTenant = "test",
            }), NullLoggerFactory.Instance, Options.Create(new UuidBinaryContractOptions()),
                Options.Create(new PreV1NamingContractOptions()), Options.Create(manifest));

            Assert.AreEqual(2, (await runner.MigrateAsync(token)).ExecutedScriptCount);
            const string baselineQuery = "SELECT ScriptHash FROM SchemaVersions WHERE ScriptNumber=0";
            var baseline = await admin.QuerySingleAsync<string>(Sql(baselineQuery));
            const string increment = "Full.NET.Migrations.DbUp.Migrations.OceanBase.388_NotificationWorkerLocks.sql";
            var record = new { Script = increment };
            Task<int> ChangeProgressAsync(string sql) =>
                admin.ExecuteAsync(new CommandDefinition(sql, record, cancellationToken: token));

            // 还原已安装基线但尚未部署通知增量的状态，本测试库内无业务数据。
            await admin.ExecuteAsync(Sql("DROP PROCEDURE fn_notifications_lock_send_intent"));
            await admin.ExecuteAsync(Sql("DROP PROCEDURE fn_notifications_lock_quota_policy"));
            Assert.AreEqual(1, await ChangeProgressAsync("DELETE FROM SchemaVersions WHERE ScriptName=@Script"));
            Assert.AreEqual(1, (await runner.MigrateAsync(token)).ExecutedScriptCount);
            Assert.AreEqual(baseline, await admin.QuerySingleAsync<string>(Sql(baselineQuery)));

            // 第一条过程已完成记账时只执行第二条，避免重建还在使用的锁定过程。
            await admin.ExecuteAsync(Sql("DROP PROCEDURE fn_notifications_lock_send_intent"));
            Assert.AreEqual(1, await ChangeProgressAsync("""
                UPDATE SchemaVersions SET CompletedSteps=1, DefinitionHashes=LEFT(DefinitionHashes,64)
                WHERE ScriptName=@Script AND ExecutorId IS NULL
                """));
            Assert.AreEqual(1, (await runner.MigrateAsync(token)).ExecutedScriptCount);
            Assert.AreEqual(0, (await runner.MigrateAsync(token)).ExecutedScriptCount);

            await admin.ExecuteAsync(Sql("DROP PROCEDURE fn_notifications_lock_send_intent"));
            await admin.ExecuteAsync(Sql("""
                CREATE PROCEDURE fn_notifications_lock_send_intent(IN p_Id BINARY(16), IN p_TenantScopeKey VARCHAR(64))
                SQL SECURITY INVOKER
                SELECT Id FROM fn_notifications_intent
                WHERE Id = p_Id AND TenantScopeKey = p_TenantScopeKey COLLATE utf8mb4_bin AND StatusKey <> 'revoked'
                FOR UPDATE
                """));
            var drift = await Assert.ThrowsExactlyAsync<InvalidOperationException>(() => runner.MigrateAsync(token));
            StringAssert.Contains(drift.Message, "fn_notifications_lock_send_intent");
            StringAssert.Contains(drift.Message, "定义发生变化");
        }
        finally
        {
            Directory.Delete(root.FullName, recursive: true);
        }
    }
}
