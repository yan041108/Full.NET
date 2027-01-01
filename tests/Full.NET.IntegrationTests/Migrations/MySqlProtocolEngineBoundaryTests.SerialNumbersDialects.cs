using Dapper;
using Full.NET.Abstractions.Tenancy;
using Full.NET.Data.Abstractions;
using Full.NET.IntegrationTests.SerialNumbers;
using Full.NET.Migrations.DbUp;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using MySqlConnector;

namespace Full.NET.IntegrationTests.Migrations;

public sealed partial class MySqlProtocolEngineBoundaryTests
{
    [TestMethod]
    [DataRow(false, DisplayName = "TiDB 流水号分页、计数与审批")]
    [DataRow(true, DisplayName = "OceanBase 流水号分页、计数与审批")]
    public Task Distributed_serial_numbers_dialects(bool oceanBase) =>
        WithDatabaseAsync(oceanBase, VerifySerialNumbersDialectsAsync);

    private static async Task VerifySerialNumbersDialectsAsync(MySqlConnectionStringBuilder settings, bool oceanBase,
        CancellationToken token)
    {
        const string database = "fullnet_serial_runtime";
        settings.GuidFormat = MySqlGuidFormat.Binary16;
        await using var admin = new MySqlConnection(settings.ConnectionString);
        await admin.OpenAsync(token);
        Task<int> ExecuteAsync(string sql) => admin.ExecuteAsync(new CommandDefinition(sql, cancellationToken: token));
        if (!oceanBase) await ExecuteAsync("SET GLOBAL tidb_enable_check_constraint=ON");
        await ExecuteAsync($"CREATE DATABASE {database}");
        settings.Database = database;

        var root = Directory.CreateTempSubdirectory("fullnet-serial-dialects-");
        try
        {
            var manifest = new FrameworkManifestMigrationOptions { ContentRoot = root.FullName };
            await File.WriteAllTextAsync(Path.Combine(root.FullName, manifest.RelativePath), """
                {"migrationInventory":{"selectionStatus":"preset-test","scripts":[
                  {"name":"009_UuidBinaryContract.sql"},{"name":"039_SerialNumbers.sql"},
                  {"name":"316_SerialRuleApprovalCommands.sql"},{"name":"387_SerialRuleEnableApproval.sql"}]}}
                """, token);
            var migrator = new DbUpMigrationRunner(Options.Create(new DatabaseOptions
            {
                Provider = oceanBase ? DatabaseProvider.OceanBase : DatabaseProvider.TiDb,
                ConnectionString = settings.ConnectionString,
                MySqlGuidStorageMode = MySqlGuidStorageMode.Binary16,
                OceanBaseTenant = oceanBase ? "test" : null,
            }), NullLoggerFactory.Instance, Options.Create(new UuidBinaryContractOptions()),
                Options.Create(new PreV1NamingContractOptions()), Options.Create(manifest));
            Assert.AreEqual(2, (await migrator.MigrateAsync(token)).ExecutedScriptCount);

            settings.UserID = oceanBase ? "serial_runtime@test" : "serial_runtime";
            settings.Password = Guid.NewGuid().ToString("N");
            await ExecuteAsync($"""
                CREATE USER 'serial_runtime'@'%' IDENTIFIED BY '{settings.Password}';
                GRANT SELECT ON {database}.SchemaVersions TO 'serial_runtime'@'%';
                GRANT SELECT ON {database}.fn_uuid_contract_state TO 'serial_runtime'@'%';
                GRANT SELECT, INSERT, UPDATE ON {database}.fn_serialnumbers_rule TO 'serial_runtime'@'%';
                GRANT SELECT, INSERT, UPDATE ON {database}.fn_serialnumbers_counter TO 'serial_runtime'@'%';
                GRANT SELECT, INSERT ON {database}.fn_serialnumbers_allocation TO 'serial_runtime'@'%';
                GRANT SELECT, INSERT, UPDATE ON {database}.fn_serialnumbers_approval_cmd TO 'serial_runtime'@'%';
                """);
            if (oceanBase) await ExecuteAsync("GRANT SELECT ON oceanbase.DBA_OB_TENANTS TO 'serial_runtime'@'%'");

            await using var services = IdentityDatabaseServices(settings, oceanBase, root.FullName)
                .AddScoped<ICurrentTenantContextWriter>(sp => (ICurrentTenantContextWriter)sp.GetRequiredService<ICurrentTenant>())
                .BuildServiceProvider();
            await new SerialNumbersDatabaseScenario().VerifyAsync(services, token);
        }
        finally
        {
            root.Delete(true);
        }
    }
}
