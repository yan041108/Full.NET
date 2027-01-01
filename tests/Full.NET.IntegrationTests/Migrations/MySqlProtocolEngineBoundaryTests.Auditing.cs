using Dapper;
using Full.NET.Data.Abstractions;
using Full.NET.IntegrationTests.Auditing;
using Full.NET.Migrations.DbUp;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using MySqlConnector;

namespace Full.NET.IntegrationTests.Migrations;

public sealed partial class MySqlProtocolEngineBoundaryTests
{
    [TestMethod]
    [DataRow(false, DisplayName = "TiDB 审计分页、导出与过期清理")]
    [DataRow(true, DisplayName = "OceanBase 审计分页、导出与过期清理")]
    public Task Distributed_auditing_dialects(bool oceanBase) =>
        WithDatabaseAsync(oceanBase, VerifyAuditingDialectsAsync);

    private static async Task VerifyAuditingDialectsAsync(
        MySqlConnectionStringBuilder settings, bool oceanBase, CancellationToken token)
    {
        settings.GuidFormat = MySqlGuidFormat.Binary16;
        await using var admin = new MySqlConnection(settings.ConnectionString);
        await admin.OpenAsync(token);
        Task<int> ExecuteAsync(string sql) => admin.ExecuteAsync(new CommandDefinition(sql, cancellationToken: token));
        if (!oceanBase) await ExecuteAsync("SET GLOBAL tidb_enable_check_constraint=ON");
        await ExecuteAsync("CREATE DATABASE fullnet_auditing");
        settings.Database = "fullnet_auditing";
        await admin.ChangeDatabaseAsync(settings.Database, token);

        var root = Directory.CreateTempSubdirectory("fullnet-auditing-preset-");
        try
        {
            var manifest = new FrameworkManifestMigrationOptions { ContentRoot = root.FullName };
            await File.WriteAllTextAsync(Path.Combine(root.FullName, manifest.RelativePath), """
                {"migrationInventory":{"selectionStatus":"preset-test","scripts":[
                  {"name":"009_UuidBinaryContract.sql"},{"name":"022_AuditingAccessLog.sql"},
                  {"name":"023_AuditingOperationLog.sql"},{"name":"024_AuditingExceptionLog.sql"},
                  {"name":"043_AuditingOutboundCall.sql"},{"name":"239_AuditingOperationLogContext.sql"}]}}
                """, token);
            var runner = new DbUpMigrationRunner(Options.Create(new DatabaseOptions
            {
                Provider = oceanBase ? DatabaseProvider.OceanBase : DatabaseProvider.TiDb,
                ConnectionString = settings.ConnectionString,
                MySqlGuidStorageMode = MySqlGuidStorageMode.Binary16,
                OceanBaseTenant = oceanBase ? "test" : null,
            }), NullLoggerFactory.Instance, Options.Create(new UuidBinaryContractOptions()),
                Options.Create(new PreV1NamingContractOptions()), Options.Create(manifest));
            Assert.AreEqual(1, (await runner.MigrateAsync(token)).ExecutedScriptCount);

            settings.UserID = oceanBase ? "auditing_runtime@test" : "auditing_runtime";
            settings.Password = Guid.NewGuid().ToString("N");
            await ExecuteAsync($"""
                CREATE USER 'auditing_runtime'@'%' IDENTIFIED BY '{settings.Password}';
                GRANT SELECT ON fullnet_auditing.SchemaVersions TO 'auditing_runtime'@'%';
                GRANT SELECT ON fullnet_auditing.fn_uuid_contract_state TO 'auditing_runtime'@'%';
                GRANT SELECT, INSERT, UPDATE ON fullnet_auditing.fn_auditing_details_cleanup_state TO 'auditing_runtime'@'%';
                GRANT SELECT, INSERT, UPDATE, DELETE ON fullnet_auditing.fn_auditing_operation_log TO 'auditing_runtime'@'%';
                """);
            foreach (var table in new[] { "fn_auditing_access_log", "fn_auditing_exception_log", "fn_auditing_outbound_call" })
                await ExecuteAsync($"GRANT SELECT, INSERT, DELETE ON fullnet_auditing.{table} TO 'auditing_runtime'@'%'");
            if (oceanBase) await ExecuteAsync("GRANT SELECT ON oceanbase.DBA_OB_TENANTS TO 'auditing_runtime'@'%'");

            await using var services = IdentityDatabaseServices(settings, oceanBase, root.FullName).BuildServiceProvider();
            await using var scope = services.CreateAsyncScope();
            await new AuditingProviderDatabaseScenario().VerifyAsync(scope.ServiceProvider, token);
        }
        finally
        {
            root.Delete(true);
        }
    }
}
