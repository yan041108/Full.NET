using System.Data.Common;
using Dapper;
using Full.NET.Data.Abstractions;
using Full.NET.Migrations.DbUp;
using Microsoft.Data.SqlClient;
using Microsoft.Extensions.Options;

namespace Full.NET.IntegrationTests.Migrations;

/// <summary>模拟数据库仅完成首列及完整脚本未记账两种恢复入口。</summary>
[TestClass]
public sealed class Migration384DocumentShareCreationTests
{
    [TestMethod]
    [DataRow(DatabaseProvider.SqlServer)]
    [DataRow(DatabaseProvider.MySql)]
    public async Task Partial_columns_and_unjournaled_replay_restore_request_identity(DatabaseProvider provider)
    {
        var sqlServer = provider == DatabaseProvider.SqlServer;
        var cs = sqlServer ? await SharedDatabaseFixture.CreateSqlServerDatabaseAsync() : await SharedDatabaseFixture.CreateMySqlDatabaseAsync();
        using (var before = new ThroughScope(provider, cs, 383)) await before.Runner.MigrateAsync();
        await using DbConnection db = sqlServer ? new SqlConnection(cs) : ReviewFixMigrationRecoverySupport.MySqlConnection(cs);
        await db.OpenAsync();
        await db.ExecuteAsync(sqlServer
            ? "ALTER TABLE fn_document_share ADD ActorUserId uniqueidentifier NULL"
            : "ALTER TABLE fn_document_share ADD COLUMN ActorUserId BINARY(16) NULL");
        using var migration = new ThroughScope(provider, cs, 384);
        Assert.AreEqual(1, (await migration.Runner.MigrateAsync()).ExecutedScriptCount);
        await ReviewFixMigrationRecoverySupport.DeleteScriptAsync(db, "384_DocumentShareCreation.sql", sqlServer);
        Assert.AreEqual(1, (await migration.Runner.MigrateAsync()).ExecutedScriptCount);
        Assert.AreEqual(0, (await migration.Runner.MigrateAsync()).ExecutedScriptCount);
        var unique = sqlServer
            ? "SELECT COUNT(*) FROM sys.indexes WHERE object_id=OBJECT_ID(N'dbo.fn_document_share') AND name='UX_fn_document_share_DocumentId_ActorUserId_RequestKey' AND is_unique=1"
            : "SELECT COUNT(DISTINCT INDEX_NAME) FROM information_schema.STATISTICS WHERE TABLE_SCHEMA=DATABASE() AND TABLE_NAME='fn_document_share' AND INDEX_NAME='UX_fn_document_share_DocumentId_ActorUserId_RequestKey' AND NON_UNIQUE=0";
        Assert.AreEqual(1L, await db.ExecuteScalarAsync<long>(unique));
        var comments = sqlServer
            ? "SELECT COUNT(*) FROM sys.extended_properties WHERE major_id=OBJECT_ID(N'dbo.fn_document_share') AND COL_NAME(major_id,minor_id) IN ('ActorUserId','RequestKey') AND name=N'MS_Description'"
            : "SELECT COUNT(*) FROM information_schema.COLUMNS WHERE TABLE_SCHEMA=DATABASE() AND TABLE_NAME='fn_document_share' AND COLUMN_NAME IN ('ActorUserId','RequestKey') AND COLUMN_COMMENT<>''";
        Assert.AreEqual(2L, await db.ExecuteScalarAsync<long>(comments));
    }

    private sealed class ThroughScope : IDisposable
    {
        private readonly string directory = Directory.CreateTempSubdirectory("fullnet-document384-").FullName;
        internal DbUpMigrationRunner Runner { get; }

        internal ThroughScope(DatabaseProvider provider, string cs, int maximum)
        {
            var segment = provider == DatabaseProvider.SqlServer ? ".Migrations.SqlServer." : ".Migrations.MySql.";
            var names = typeof(DbUpMigrationRunner).Assembly.GetManifestResourceNames()
                .Where(name => name.Contains(segment, StringComparison.Ordinal) && NamingExpandTestMigrationRunner.IsThroughMigration(name, maximum))
                .Select(name => new { name = name[(name.IndexOf(segment, StringComparison.Ordinal) + segment.Length)..] }).ToArray();
            File.WriteAllText(Path.Combine(directory, "framework-manifest.json"), System.Text.Json.JsonSerializer.Serialize(new
            {
                migrationInventory = new { selectionStatus = "preset-document-through" + maximum, scripts = names }
            }));
            Runner = new(Options.Create(new DatabaseOptions { Provider = provider, ConnectionString = cs,
                MySqlGuidStorageMode = MySqlGuidStorageMode.Binary16, CommandTimeoutSeconds = 300 }),
                Microsoft.Extensions.Logging.Abstractions.NullLoggerFactory.Instance, MigrationContractOptionFactory.UuidOptions(),
                MigrationContractOptionFactory.NamingOptions(), Options.Create(new FrameworkManifestMigrationOptions { ContentRoot = directory }));
        }

        public void Dispose() => Directory.Delete(directory, recursive: true);
    }
}
