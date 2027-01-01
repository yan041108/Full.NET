using Full.NET.Data.Abstractions;
using Full.NET.Migrations.DbUp;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using MySqlConnector;

namespace Full.NET.IntegrationTests.Migrations;

public sealed partial class MySqlProtocolEngineBoundaryTests
{
    /// <summary>升级任职职称和人员标签，保留已有的主职位并验证重复迁移。</summary>
    [TestMethod]
    [DataRow(false, DisplayName = "TiDB 组织任职职称增量")]
    [DataRow(true, DisplayName = "OceanBase 组织任职职称增量")]
    public Task Professional_title_upgrades_existing_assignments(bool oceanBase) =>
        WithDatabaseAsync(oceanBase, VerifyProfessionalTitleAsync);

    private static async Task VerifyProfessionalTitleAsync(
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
        command.CommandText = "CREATE DATABASE fn_position_title";
        await command.ExecuteNonQueryAsync(token);
        settings.Database = "fn_position_title";
        await admin.ChangeDatabaseAsync(settings.Database, token);
        var options = new DatabaseOptions
        {
            Provider = oceanBase ? DatabaseProvider.OceanBase : DatabaseProvider.TiDb,
            OceanBaseTenant = oceanBase ? "test" : null,
            ConnectionString = settings.ConnectionString,
            MySqlGuidStorageMode = MySqlGuidStorageMode.Binary16,
        };
        var root = Directory.CreateTempSubdirectory("fullnet-position-title-");
        try
        {
            var manifest = new FrameworkManifestMigrationOptions { ContentRoot = root.FullName };
            var path = Path.Combine(root.FullName, manifest.RelativePath);
            var runner = new DbUpMigrationRunner(Options.Create(options), NullLoggerFactory.Instance,
                Options.Create(new UuidBinaryContractOptions()), Options.Create(new PreV1NamingContractOptions()),
                Options.Create(manifest));
            await File.WriteAllTextAsync(path, """
                {"migrationInventory":{"selectionStatus":"preset-test","scripts":[
                  {"name":"009_UuidBinaryContract.sql"},
                  {"name":"013_OrganizationUnit.sql"},
                  {"name":"025_OrganizationPosition.sql"},
                  {"name":"026_OrganizationUserPosition.sql"},
                  {"name":"035_OrganizationPositionLevel.sql"}]}}
                """, token);
            Assert.AreEqual(1, (await runner.MigrateAsync(token)).ExecutedScriptCount);
            command.CommandText = """
                INSERT INTO fn_organization_position (Id,TenantId,Code,Name,DisplayOrder,CreatedAtUtc)
                VALUES (UNHEX(REPEAT('01',16)),UNHEX(REPEAT('02',16)),'engineer','开发',1,UTC_TIMESTAMP())
                """;
            await command.ExecuteNonQueryAsync(token);
            command.CommandText = """
                INSERT INTO fn_organization_user_position (Id,TenantId,UserId,PositionId,IsPrimary,CreatedAtUtc)
                VALUES (UNHEX(REPEAT('03',16)),UNHEX(REPEAT('02',16)),UNHEX(REPEAT('04',16)),UNHEX(REPEAT('01',16)),1,UTC_TIMESTAMP())
                """;
            await command.ExecuteNonQueryAsync(token);
            await File.WriteAllTextAsync(path, """
                {"migrationInventory":{"selectionStatus":"preset-test","scripts":[
                  {"name":"009_UuidBinaryContract.sql"},
                  {"name":"013_OrganizationUnit.sql"},
                  {"name":"025_OrganizationPosition.sql"},
                  {"name":"026_OrganizationUserPosition.sql"},
                  {"name":"035_OrganizationPositionLevel.sql"},
                  {"name":"392_OrganizationProfessionalTitle.sql"},
                  {"name":"393_OrganizationPersonnelTag.sql"}]}}
                """, token);
            Assert.AreEqual(2, (await runner.MigrateAsync(token)).ExecutedScriptCount);
            Assert.AreEqual(0, (await runner.MigrateAsync(token)).ExecutedScriptCount);
            command.CommandText = "SELECT COUNT(*) FROM fn_organization_position_tag";
            Assert.AreEqual(0L, Convert.ToInt64(await command.ExecuteScalarAsync(token)));
            command.CommandText = "SELECT COUNT(*) FROM fn_organization_user_position WHERE IsPrimary=1 AND ProfessionalTitle IS NULL";
            Assert.AreEqual(1L, Convert.ToInt64(await command.ExecuteScalarAsync(token)));
        }
        finally
        {
            root.Delete(recursive: true);
        }
    }
}
