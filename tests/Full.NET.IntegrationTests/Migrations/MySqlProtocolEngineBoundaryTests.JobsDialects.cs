using Dapper;
using Full.NET.Abstractions.Tenancy;
using Full.NET.Data.Abstractions;
using Full.NET.IntegrationTests.Jobs;
using Full.NET.Migrations.DbUp;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using MySqlConnector;

namespace Full.NET.IntegrationTests.Migrations;

public sealed partial class MySqlProtocolEngineBoundaryTests
{
    [TestMethod]
    [DataRow(false, DisplayName = "TiDB Jobs 调度、续扫与租约")]
    [DataRow(true, DisplayName = "OceanBase Jobs 调度、续扫与租约")]
    public Task Distributed_jobs_dialects(bool oceanBase) =>
        WithDatabaseAsync(oceanBase, VerifyJobsDialectsAsync);

    private static async Task VerifyJobsDialectsAsync(MySqlConnectionStringBuilder settings, bool oceanBase,
        CancellationToken token)
    {
        settings.GuidFormat = MySqlGuidFormat.Binary16;
        await using var admin = new MySqlConnection(settings.ConnectionString);
        await admin.OpenAsync(token);
        Task<int> ExecuteAsync(string sql) => admin.ExecuteAsync(new CommandDefinition(sql, cancellationToken: token));
        if (!oceanBase) await ExecuteAsync("SET GLOBAL tidb_enable_check_constraint=ON");
        await ExecuteAsync("CREATE DATABASE fullnet_jobs");
        settings.Database = "fullnet_jobs";
        await admin.ChangeDatabaseAsync(settings.Database, token);

        var root = Directory.CreateTempSubdirectory("fullnet-jobs-dialects-");
        try
        {
            var manifest = new FrameworkManifestMigrationOptions { ContentRoot = root.FullName };
            await File.WriteAllTextAsync(Path.Combine(root.FullName, manifest.RelativePath), """
                {"migrationInventory":{"selectionStatus":"preset-test","scripts":[
                  {"name":"009_UuidBinaryContract.sql"},{"name":"030_JobsDefinitionAndExecution.sql"},
                  {"name":"040_JobsSchedules.sql"},{"name":"097_JobsWorkerHeartbeat.sql"},
                  {"name":"389_JobsExecutionPolicy.sql"},{"name":"390_JobsExecutionChain.sql"},
                  {"name":"391_JobsScheduleChain.sql"},{"name":"394_JobsRuntimePolicy.sql"},
                  {"name":"396_JobsDispatchControl.sql"},{"name":"398_JobsTotalFailureLimit.sql"},
                  {"name":"399_JobsScheduleDescription.sql"},{"name":"417_JobsDefinitionConcurrencyLimit.sql"}]}}
                """, token);
            var runner = new DbUpMigrationRunner(Options.Create(new DatabaseOptions
            {
                Provider = oceanBase ? DatabaseProvider.OceanBase : DatabaseProvider.TiDb,
                ConnectionString = settings.ConnectionString,
                MySqlGuidStorageMode = MySqlGuidStorageMode.Binary16,
                OceanBaseTenant = oceanBase ? "test" : null,
            }), NullLoggerFactory.Instance, Options.Create(new UuidBinaryContractOptions()),
                Options.Create(new PreV1NamingContractOptions()), Options.Create(manifest));
            Assert.AreEqual(9, (await runner.MigrateAsync(token)).ExecutedScriptCount);

            settings.UserID = oceanBase ? "jobs_runtime@test" : "jobs_runtime";
            settings.Password = Guid.NewGuid().ToString("N");
            await ExecuteAsync($"""
                CREATE USER 'jobs_runtime'@'%' IDENTIFIED BY '{settings.Password}';
                GRANT SELECT ON fullnet_jobs.SchemaVersions TO 'jobs_runtime'@'%';
                GRANT SELECT ON fullnet_jobs.fn_uuid_contract_state TO 'jobs_runtime'@'%';
                GRANT SELECT, UPDATE ON fullnet_jobs.fn_jobs_control TO 'jobs_runtime'@'%';
                GRANT SELECT, INSERT, UPDATE ON fullnet_jobs.fn_jobs_definition TO 'jobs_runtime'@'%';
                GRANT SELECT, INSERT, UPDATE ON fullnet_jobs.fn_jobs_schedule TO 'jobs_runtime'@'%';
                GRANT SELECT, INSERT, UPDATE, DELETE ON fullnet_jobs.fn_jobs_execution TO 'jobs_runtime'@'%';
                GRANT SELECT, INSERT, UPDATE, DELETE ON fullnet_jobs.fn_jobs_worker_instance TO 'jobs_runtime'@'%';
                """);
            if (oceanBase) await ExecuteAsync("GRANT SELECT ON oceanbase.DBA_OB_TENANTS TO 'jobs_runtime'@'%'");

            await using var services = IdentityDatabaseServices(settings, oceanBase, root.FullName)
                .AddScoped<ICurrentTenantContextWriter>(sp => (ICurrentTenantContextWriter)sp.GetRequiredService<ICurrentTenant>())
                .BuildServiceProvider();
            await new JobsProviderDatabaseScenario().VerifyAsync(services, token);
        }
        finally
        {
            root.Delete(true);
        }
    }
}
