using Dapper;
using Full.NET.Abstractions.Tenancy;
using Full.NET.Data.Abstractions;
using Full.NET.IntegrationTests.Reporting;
using Full.NET.Migrations.DbUp;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using MySqlConnector;

namespace Full.NET.IntegrationTests.Migrations;

public sealed partial class MySqlProtocolEngineBoundaryTests
{
    [TestMethod]
    [DataRow(false, DisplayName = "TiDB 报表分页、授权与导出领取")]
    [DataRow(true, DisplayName = "OceanBase 报表分页、授权与导出领取")]
    public Task Distributed_reporting_dialects(bool oceanBase) =>
        WithDatabaseAsync(oceanBase, VerifyReportingDialectsAsync);

    private static async Task VerifyReportingDialectsAsync(MySqlConnectionStringBuilder settings, bool oceanBase,
        CancellationToken token)
    {
        const string database = "fullnet_reporting";
        settings.GuidFormat = MySqlGuidFormat.Binary16;
        await using var admin = new MySqlConnection(settings.ConnectionString);
        await admin.OpenAsync(token);
        Task<int> ExecuteAsync(string sql) => admin.ExecuteAsync(new CommandDefinition(sql, cancellationToken: token));
        if (!oceanBase) await ExecuteAsync("SET GLOBAL tidb_enable_check_constraint=ON");
        await ExecuteAsync($"CREATE DATABASE {database}");
        settings.Database = database;

        var root = Directory.CreateTempSubdirectory("fullnet-reporting-dialects-");
        try
        {
            var manifest = new FrameworkManifestMigrationOptions { ContentRoot = root.FullName };
            await File.WriteAllTextAsync(Path.Combine(root.FullName, manifest.RelativePath), """
                {"migrationInventory":{"selectionStatus":"preset-test","scripts":[
                  {"name":"009_UuidBinaryContract.sql"},{"name":"175_ReportingDataSource.sql"},{"name":"177_ReportingDefinition.sql"},
                  {"name":"180_ReportingExportTask.sql"},{"name":"353_ReportingTenantPublication.sql"},
                  {"name":"364_ReportingVersionTenantGrant.sql"}]}}
                """, token);
            var migrator = new DbUpMigrationRunner(Options.Create(new DatabaseOptions
            {
                Provider = oceanBase ? DatabaseProvider.OceanBase : DatabaseProvider.TiDb,
                ConnectionString = settings.ConnectionString,
                MySqlGuidStorageMode = MySqlGuidStorageMode.Binary16,
                OceanBaseTenant = oceanBase ? "test" : null,
            }), NullLoggerFactory.Instance, Options.Create(new UuidBinaryContractOptions()),
                Options.Create(new PreV1NamingContractOptions()), Options.Create(manifest));
            Assert.AreEqual(1, (await migrator.MigrateAsync(token)).ExecutedScriptCount);

            settings.UserID = oceanBase ? "reporting_runtime@test" : "reporting_runtime";
            settings.Password = Guid.NewGuid().ToString("N");
            await ExecuteAsync($"""
                CREATE USER 'reporting_runtime'@'%' IDENTIFIED BY '{settings.Password}';
                GRANT SELECT ON {database}.SchemaVersions TO 'reporting_runtime'@'%';
                GRANT SELECT ON {database}.fn_uuid_contract_state TO 'reporting_runtime'@'%';
                GRANT SELECT, INSERT ON {database}.fn_reporting_group TO 'reporting_runtime'@'%';
                GRANT SELECT, INSERT ON {database}.fn_reporting_data_source TO 'reporting_runtime'@'%';
                GRANT SELECT, INSERT, UPDATE ON {database}.fn_reporting_definition TO 'reporting_runtime'@'%';
                GRANT SELECT, INSERT ON {database}.fn_reporting_definition_version TO 'reporting_runtime'@'%';
                GRANT SELECT, INSERT, UPDATE ON {database}.fn_reporting_definition_tenant_grant TO 'reporting_runtime'@'%';
                GRANT SELECT ON {database}.fn_reporting_definition_version_tenant_grant TO 'reporting_runtime'@'%';
                GRANT SELECT, INSERT, UPDATE ON {database}.fn_reporting_export_task TO 'reporting_runtime'@'%';
                """);
            if (oceanBase) await ExecuteAsync("GRANT SELECT ON oceanbase.DBA_OB_TENANTS TO 'reporting_runtime'@'%'");

            var scenario = new ReportingProviderDatabaseScenario();
            await using var services = IdentityDatabaseServices(settings, oceanBase, root.FullName)
                .AddScoped<ICurrentTenantContextWriter>(sp => (ICurrentTenantContextWriter)sp.GetRequiredService<ICurrentTenant>())
                .AddSingleton(scenario.Tenants)
                .BuildServiceProvider();
            await scenario.VerifyAsync(services, token);
        }
        finally
        {
            root.Delete(true);
        }
    }
}
