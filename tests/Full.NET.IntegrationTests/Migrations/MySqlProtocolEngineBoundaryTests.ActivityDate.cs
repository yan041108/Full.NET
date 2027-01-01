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
    [DataRow(false, DisplayName = "TiDB 历史活动日回填与索引漂移")]
    [DataRow(true, DisplayName = "OceanBase 历史活动日回填与索引漂移")]
    public Task Activity_date_upgrade_tracks_the_index_and_backfills_existing_rows(bool oceanBase) =>
        WithDatabaseAsync(oceanBase, VerifyActivityDateUpgradeAsync, reserveIndexSpace: true);

    private static async Task VerifyActivityDateUpgradeAsync(MySqlConnectionStringBuilder settings,
        bool oceanBase, CancellationToken token)
    {
        settings.GuidFormat = MySqlGuidFormat.Binary16;
        await using var admin = new MySqlConnection(settings.ConnectionString);
        await admin.OpenAsync(token);
        Task<int> ExecuteAsync(string sql) => admin.ExecuteAsync(new CommandDefinition(sql, cancellationToken: token));
        if (!oceanBase) await ExecuteAsync("SET GLOBAL tidb_enable_check_constraint=ON");
        await ExecuteAsync("CREATE DATABASE fullnet_activity");
        settings.Database = "fullnet_activity";
        await admin.ChangeDatabaseAsync(settings.Database, token);
        var options = new DatabaseOptions
        {
            Provider = oceanBase ? DatabaseProvider.OceanBase : DatabaseProvider.TiDb,
            OceanBaseTenant = oceanBase ? "test" : null, ConnectionString = settings.ConnectionString,
            MySqlGuidStorageMode = MySqlGuidStorageMode.Binary16,
        };
        var root = Directory.CreateTempSubdirectory("fullnet-activity-");
        try
        {
            var manifest = new FrameworkManifestMigrationOptions { ContentRoot = root.FullName };
            var path = Path.Combine(root.FullName, manifest.RelativePath);
            var runner = new DbUpMigrationRunner(Options.Create(options), NullLoggerFactory.Instance,
                Options.Create(new UuidBinaryContractOptions()), Options.Create(new PreV1NamingContractOptions()),
                Options.Create(manifest));
            await File.WriteAllTextAsync(path, """
                {"migrationInventory":{"selectionStatus":"preset-test","scripts":[
                  {"name":"009_UuidBinaryContract.sql"},{"name":"400_PointsFoundation.sql"}]}}
                """, token);
            Assert.AreEqual(2, (await runner.MigrateAsync(token)).ExecutedScriptCount);
            // 活动日与入账日刻意错开，人工申请即使包含日期也不得参与回填。
            foreach (var kind in new[] { "Login", "Workflow", "Manual" })
            {
                await admin.ExecuteAsync(new CommandDefinition("""
                    INSERT INTO fn_points_grant_request
                      (Id,TenantId,ProductCode,ProgramId,UserId,RequestId,OperationKind,Amount,Reason,
                       CreatedById,Status,AdmissionVersion,CreatedAtUtc)
                    VALUES (@Id,@Tenant,'sample',@Program,@User,@Request,@Kind,1,@Reason,
                            @User,'Approved',1,'2026-12-30 00:00:00')
                    """, new
                {
                    Id = Guid.CreateVersion7(), Tenant = Guid.CreateVersion7(), Program = Guid.CreateVersion7(),
                    User = Guid.CreateVersion7(), Request = Guid.CreateVersion7(), Kind = kind,
                    Reason = $"{kind}:20261225:{Guid.CreateVersion7():N}",
                }, cancellationToken: token));
            }
            await File.WriteAllTextAsync(path, """
                {"migrationInventory":{"selectionStatus":"preset-test","scripts":[
                  {"name":"009_UuidBinaryContract.sql"},{"name":"400_PointsFoundation.sql"},{"name":"412_PointsDailyTasks.sql"}]}}
                """, token);
            Assert.AreEqual(1, (await runner.MigrateAsync(token)).ExecutedScriptCount);
            Assert.AreEqual(0, (await runner.MigrateAsync(token)).ExecutedScriptCount);
            Assert.AreEqual(3L, await admin.ExecuteScalarAsync<long>(new CommandDefinition("""
                SELECT COUNT(*) FROM fn_points_grant_request
                WHERE (OperationKind IN ('Login','Workflow') AND ActivityDate=20261225)
                   OR (OperationKind='Manual' AND ActivityDate IS NULL)
                """, cancellationToken: token)));

            await ExecuteAsync("DROP INDEX IX_fn_points_grant_request_TenantId_UserId_ActivityDate ON fn_points_grant_request");
            var drift = await Assert.ThrowsExactlyAsync<InvalidOperationException>(() => runner.MigrateAsync(token));
            StringAssert.Contains(drift.Message, "已记账的表定义发生变化");
        }
        finally
        {
            root.Delete(true);
        }
    }
}
