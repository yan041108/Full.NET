using Dapper;
using Full.NET.Data.Abstractions;
using Full.NET.IntegrationTests.Files;
using Full.NET.Migrations.DbUp;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using MySqlConnector;

namespace Full.NET.IntegrationTests.Migrations;

public sealed partial class MySqlProtocolEngineBoundaryTests
{
    [TestMethod]
    [DataRow(false, DisplayName = "TiDB 文件目录、对账及读取能力")]
    [DataRow(true, DisplayName = "OceanBase 文件目录、对账及读取能力")]
    public Task Distributed_files_dialects(bool oceanBase) =>
        WithDatabaseAsync(oceanBase, VerifyFilesDialectsAsync);

    private static async Task VerifyFilesDialectsAsync(MySqlConnectionStringBuilder settings, bool oceanBase,
        CancellationToken token)
    {
        settings.GuidFormat = MySqlGuidFormat.Binary16;
        await using var admin = new MySqlConnection(settings.ConnectionString);
        await admin.OpenAsync(token);
        Task<int> ExecuteAsync(string sql) => admin.ExecuteAsync(new CommandDefinition(sql, cancellationToken: token));
        if (!oceanBase) await ExecuteAsync("SET GLOBAL tidb_enable_check_constraint=ON");
        await ExecuteAsync("CREATE DATABASE fullnet_files");
        settings.Database = "fullnet_files";
        await admin.ChangeDatabaseAsync(settings.Database, token);

        var root = Directory.CreateTempSubdirectory("fullnet-files-preset-");
        try
        {
            var manifest = new FrameworkManifestMigrationOptions { ContentRoot = root.FullName };
            await File.WriteAllTextAsync(Path.Combine(root.FullName, manifest.RelativePath), """
                {"migrationInventory":{"selectionStatus":"preset-test","scripts":[
                  {"name":"009_UuidBinaryContract.sql"},{"name":"027_FilesFile.sql"},
                  {"name":"085_FilesFileReferenceClaim.sql"},{"name":"130_FilesFolder.sql"},
                  {"name":"202_TenantResourceFile.sql"},{"name":"338_WorkflowFileReadCapabilities.sql"}]}}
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

            settings.UserID = oceanBase ? "files_runtime@test" : "files_runtime";
            settings.Password = Guid.NewGuid().ToString("N");
            await ExecuteAsync($"""
                CREATE USER 'files_runtime'@'%' IDENTIFIED BY '{settings.Password}';
                GRANT SELECT ON fullnet_files.SchemaVersions TO 'files_runtime'@'%';
                GRANT SELECT ON fullnet_files.fn_uuid_contract_state TO 'files_runtime'@'%';
                GRANT SELECT, INSERT ON fullnet_files.fn_files_folder TO 'files_runtime'@'%';
                GRANT SELECT, INSERT, UPDATE ON fullnet_files.fn_files_file_reference_claim TO 'files_runtime'@'%';
                GRANT SELECT, INSERT, UPDATE ON fullnet_files.fn_files_read_capability TO 'files_runtime'@'%';
                """);
            // 只给实际回收文件对象与墓碑的表授予删除权限。
            foreach (var table in new[] { "file", "tenant_resource_file" })
                await ExecuteAsync($"GRANT SELECT, INSERT, UPDATE, DELETE ON fullnet_files.fn_files_{table} TO 'files_runtime'@'%'");
            if (oceanBase) await ExecuteAsync("GRANT SELECT ON oceanbase.DBA_OB_TENANTS TO 'files_runtime'@'%'");

            await using var services = IdentityDatabaseServices(settings, oceanBase, root.FullName).BuildServiceProvider();
            await new FilesProviderDatabaseScenario().VerifyAsync(services, token);
        }
        finally
        {
            root.Delete(true);
        }
    }
}
