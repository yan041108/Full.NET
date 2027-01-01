using Full.NET.Data.Abstractions;
using Full.NET.Migrations.DbUp;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using MySqlConnector;

namespace Full.NET.IntegrationTests.Migrations;

public sealed partial class MySqlProtocolEngineBoundaryTests
{
    /// <summary>在最小 Jobs 预设上升级执行策略与任务链，核对已存在的定义及重复迁移记账。</summary>
    [TestMethod]
    [DataRow(false, DisplayName = "TiDB 任务执行策略增量")]
    [DataRow(true, DisplayName = "OceanBase 任务执行策略增量")]
    public Task Jobs_execution_policy_upgrades_existing_definitions(bool oceanBase) =>
        WithDatabaseAsync(oceanBase, VerifyJobsExecutionPolicyAsync);

    private static async Task VerifyJobsExecutionPolicyAsync(
        MySqlConnectionStringBuilder settings, bool oceanBase, CancellationToken token)
    {
        await using var admin = new MySqlConnection(settings.ConnectionString);
        await admin.OpenAsync(token);
        await using var command = admin.CreateCommand();
        if (!oceanBase)
        {
            command.CommandText = "SET GLOBAL tidb_enable_check_constraint = ON";
            await command.ExecuteNonQueryAsync(token);
        }
        command.CommandText = "CREATE DATABASE fn_jobs_policy";
        await command.ExecuteNonQueryAsync(token);
        settings.Database = "fn_jobs_policy";
        await admin.ChangeDatabaseAsync(settings.Database, token);
        var options = new DatabaseOptions
        {
            Provider = oceanBase ? DatabaseProvider.OceanBase : DatabaseProvider.TiDb,
            OceanBaseTenant = oceanBase ? "test" : null,
            ConnectionString = settings.ConnectionString,
            MySqlGuidStorageMode = MySqlGuidStorageMode.Binary16,
        };
        var root = Directory.CreateTempSubdirectory("fullnet-jobs-policy-");
        try
        {
            var manifest = new FrameworkManifestMigrationOptions { ContentRoot = root.FullName };
            var path = Path.Combine(root.FullName, manifest.RelativePath);
            var runner = new DbUpMigrationRunner(Options.Create(options), NullLoggerFactory.Instance,
                Options.Create(new UuidBinaryContractOptions()), Options.Create(new PreV1NamingContractOptions()),
                Options.Create(manifest));
            await File.WriteAllTextAsync(path, """
                {"migrationInventory":{"selectionStatus":"preset-test","scripts":[
                  {"name":"009_UuidBinaryContract.sql"},{"name":"030_JobsDefinitionAndExecution.sql"},
                  {"name":"040_JobsSchedules.sql"}]}}
                """, token);
            Assert.AreEqual(1, (await runner.MigrateAsync(token)).ExecutedScriptCount);
            command.CommandText = """
                INSERT INTO fn_jobs_definition (Id,JobKey,DisplayName,IsEnabled,CreatedAtUtc,CreatedByUserId)
                VALUES (UNHEX('01989abcdef070008000000000000010'),'jobs.policy','策略测试',1,UTC_TIMESTAMP(6),
                    UNHEX('01989abcdef070008000000000000011'))
                """;
            await command.ExecuteNonQueryAsync(token);
            await File.WriteAllTextAsync(path, """
                {"migrationInventory":{"selectionStatus":"preset-test","scripts":[
                  {"name":"009_UuidBinaryContract.sql"},{"name":"030_JobsDefinitionAndExecution.sql"},
                  {"name":"040_JobsSchedules.sql"},{"name":"389_JobsExecutionPolicy.sql"},
                  {"name":"390_JobsExecutionChain.sql"},{"name":"391_JobsScheduleChain.sql"},{"name":"394_JobsRuntimePolicy.sql"},
                  {"name":"396_JobsDispatchControl.sql"},{"name":"398_JobsTotalFailureLimit.sql"},{"name":"399_JobsScheduleDescription.sql"},
                  {"name":"417_JobsDefinitionConcurrencyLimit.sql"}]}}
                """, token);
            Assert.AreEqual(8, (await runner.MigrateAsync(token)).ExecutedScriptCount);
            Assert.AreEqual(0, (await runner.MigrateAsync(token)).ExecutedScriptCount);
            command.CommandText = "SELECT COUNT(*) FROM fn_jobs_control WHERE ControlKey=1 AND DispatchMode='running' AND Version=1";
            Assert.AreEqual(1L, Convert.ToInt64(await command.ExecuteScalarAsync(token)));
            command.CommandText = "SELECT COUNT(*) FROM fn_jobs_trigger_receipt";
            Assert.AreEqual(0L, Convert.ToInt64(await command.ExecuteScalarAsync(token)));
            command.CommandText = "SELECT COUNT(*) FROM fn_jobs_execution WHERE ChainJson IS NOT NULL";
            Assert.AreEqual(0L, Convert.ToInt64(await command.ExecuteScalarAsync(token)));
            command.CommandText = "SELECT COUNT(*) FROM fn_jobs_schedule WHERE SuccessorIdsJson IS NOT NULL OR TotalFailureLimit IS NOT NULL OR Description IS NOT NULL";
            Assert.AreEqual(0L, Convert.ToInt64(await command.ExecuteScalarAsync(token)));
            command.CommandText = """
                SELECT COUNT(*) FROM fn_jobs_definition WHERE JobKey='jobs.policy'
                    AND RetryCount IS NULL AND RetryDelaySeconds IS NULL AND ExecutionTimeoutSeconds IS NULL
                    AND MaxConcurrentExecutions IS NULL
                """;
            Assert.AreEqual(1L, Convert.ToInt64(await command.ExecuteScalarAsync(token)));
        }
        finally
        {
            root.Delete(recursive: true);
        }
    }
}
