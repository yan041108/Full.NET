using System.Data.Common;
using Full.NET.Data.Abstractions;
using Full.NET.Data.Providers;
using Full.NET.Migrations.DbUp;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;

namespace Full.NET.IntegrationTests.Data;

/// <summary>验证 PostgreSQL 与 Oracle 的分享请求身份增量、断点恢复和唯一性。</summary>
[TestClass]
[DoNotParallelize]
public sealed class DocumentShareProviderMigrationTests
{
    [TestMethod]
    [DataRow(DatabaseProvider.PostgreSql)]
    [DataRow(DatabaseProvider.Oracle)]
    public async Task Migration_384_recovers_after_first_column_and_keeps_existing_shares(DatabaseProvider provider)
    {
        using var deadline = new CancellationTokenSource(TimeSpan.FromMinutes(5));
        var token = deadline.Token;
        await using var database = await AdditionalDatabaseFixture.StartAsync(provider, token);
        var options = new DatabaseOptions { Provider = provider, ConnectionString = database.ConnectionString };
        var runner = new DbUpMigrationRunner(Options.Create(options), NullLoggerFactory.Instance);
        await runner.MigrateAsync(token);

        var oracle = provider == DatabaseProvider.Oracle;
        await using var connection = RelationalProvider.Create(provider, database.ConnectionString, true);
        await connection.OpenAsync(token);
        await RunAsync("DROP INDEX UX_fn_document_share_DocumentId_ActorUserId_RequestKey");
        await RunAsync("ALTER TABLE fn_document_share DROP COLUMN RequestKey");
        if (oracle)
            await RunAsync("DELETE FROM fn_platform_migration_step");
        await RunAsync("DELETE FROM SchemaVersions WHERE ScriptName LIKE '%.384_DocumentShareCreation.sql'");

        string Key(int value) => oracle
            ? $"HEXTORAW('01954f0000017000800000000000{value:x4}')"
            : $"'01954f00-0001-7000-8000-00000000{value:x4}'::uuid";
        string Insert(int id, bool withRequest)
        {
            var columns = withRequest ? ", ActorUserId, RequestKey" : "";
            var values = withRequest ? $", {Key(21)}, {Key(22)}" : "";
            return $"INSERT INTO fn_document_share (Id, DocumentId, ShareCode, ExpireTime, CreatedAtUtc{columns}) "
                + $"VALUES ({Key(id)}, {Key(20)}, 'share-{id}', CURRENT_TIMESTAMP, CURRENT_TIMESTAMP{values})";
        }

        await RunAsync("INSERT INTO fn_document_item (Id, Title, CreatedAtUtc, CreatedByUserId) "
            + $"VALUES ({Key(20)}, 'Migration 384 document', CURRENT_TIMESTAMP, {Key(21)})");
        await RunAsync(Insert(1, false));
        await RunAsync(Insert(2, false));
        if (oracle) await RunAsync("COMMIT");

        Assert.AreEqual(1, (await runner.MigrateAsync(token)).ExecutedScriptCount);
        Assert.AreEqual(0, (await runner.MigrateAsync(token)).ExecutedScriptCount);
        await using var query = connection.CreateCommand();
        query.CommandText = "SELECT COUNT(*) FROM fn_document_share WHERE RequestKey IS NULL AND ActorUserId IS NULL";
        Assert.AreEqual(2, Convert.ToInt32(await query.ExecuteScalarAsync(token), System.Globalization.CultureInfo.InvariantCulture));

        await RunAsync(Insert(3, true));
        if (oracle) await RunAsync("COMMIT");
        try
        {
            await RunAsync(Insert(4, true));
            Assert.Fail("同一文档与操作者的重复请求必须由数据库拒绝。");
        }
        catch (Npgsql.PostgresException ex) when (!oracle)
        {
            Assert.AreEqual(Npgsql.PostgresErrorCodes.UniqueViolation, ex.SqlState);
        }
        catch (Oracle.ManagedDataAccess.Client.OracleException ex) when (oracle)
        {
            Assert.AreEqual(1, ex.Number);
        }

        async Task RunAsync(string sql)
        {
            await using DbCommand command = connection.CreateCommand();
            command.CommandText = sql;
            await command.ExecuteNonQueryAsync(token);
        }
    }
}
