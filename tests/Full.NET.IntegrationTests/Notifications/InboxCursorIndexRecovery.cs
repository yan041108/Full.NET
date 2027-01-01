using System.Data.Common;
using Dapper;
using Full.NET.Data.Abstractions;
using Full.NET.Data.MySql;
using Full.NET.Data.Providers;
using Full.NET.Migrations.DbUp;
using Microsoft.Data.SqlClient;
using MySqlConnector;

namespace Full.NET.IntegrationTests.Notifications;

/// <summary>仅在本次用例已登记的隔离数据库中重放 441，避免 DbUp 已记账后的空跑掩盖中断。</summary>
internal static class InboxCursorIndexRecovery
{
    internal const string Seek = "IX_fn_notifications_inbox_message_TenantScopeKey_Recipi_00cc8738";
    private const string Old = "IX_fn_notifications_inbox_message_RecipientCreatedAtUtc";
    private const string Table = "fn_notifications_inbox_message";

    internal static async Task VerifyAsync(DatabaseProvider provider, string connection, CancellationToken token)
    {
        var mysql = provider == DatabaseProvider.MySql;
        await using DbConnection db = mysql
            ? new MySqlConnection(MySqlConnectionStringPolicy.Create(connection, MySqlGuidStorageMode.Binary16, true))
            : new SqlConnection(connection);
        await db.OpenAsync(token);
        await AssertReadyAsync(db, mysql, token);
        if (mysql)
        {
            // 还原只有旧索引的状态，先验证同名错误结构不能导致删除旧索引。
            await RestoreLegacyAsync(db, token);
            await db.ExecuteAsync(new CommandDefinition(
                $"CREATE INDEX {Seek} ON {Table} (Status)", cancellationToken: token));
            var error = await Assert.ThrowsExactlyAsync<MySqlException>(() => ReplayAsync(db, true, token));
            Assert.AreEqual(1644, error.Number);
            Assert.AreEqual(3, await OldColumnCountAsync(db, token));
            await db.ExecuteAsync(new CommandDefinition($"DROP INDEX {Seek} ON {Table}", cancellationToken: token));
            await ReplayAsync(db, true, token);
            await AssertReadyAsync(db, true, token);
            // 建新已提交、删旧前中断。两棵树并存时应独立收敛。
            await CreateLegacyAsync(db, token);
        }
        else
        {
            await db.ExecuteAsync(new CommandDefinition($"DROP INDEX {Old} ON dbo.{Table}", cancellationToken: token));
        }

        await ReplayAsync(db, mysql, token);
        await ReplayAsync(db, mysql, token);
        await AssertReadyAsync(db, mysql, token);
    }

    // PostgreSQL 与 Oracle 只恢复冻结基线的既有索引，不复用 MySQL 的键方向或恢复语法。
    internal static async Task VerifyBaselineRepairAsync(DatabaseProvider provider, string connection, CancellationToken token)
    {
        await using var db = RelationalProvider.Create(provider, connection, nativeSql: true);
        await db.OpenAsync(token);
        await using var command = db.CreateCommand();
        var name = $"Full.NET.Migrations.DbUp.Migrations.{provider}.441_NotificationsInboxCursor.sql";
        using var reader = new StreamReader(typeof(DbUpMigrationRunner).Assembly.GetManifestResourceStream(name)
            ?? throw new InvalidOperationException("缺少 441 增量。"));
        var sql = (await reader.ReadToEndAsync(token)).Split('\n').Single(line =>
            line.StartsWith("CREATE INDEX ", StringComparison.Ordinal)).TrimEnd().TrimEnd(';');
        var verify = provider == DatabaseProvider.Oracle
            ? $"SELECT LISTAGG(LOWER(column_name), ',') WITHIN GROUP (ORDER BY column_position) FROM user_ind_columns WHERE table_name=UPPER('{Table}') AND index_name=UPPER('{Old}') AND descend='ASC'"
            : $"SELECT lower(replace(split_part(split_part(indexdef, '(', 2), ')', 1), ' ', '')) FROM pg_indexes WHERE schemaname=current_schema() AND tablename='{Table}' AND indexname=lower('{Old}')";
        command.CommandText = verify;
        Assert.AreEqual("recipientuserid,createdatutc,id", await command.ExecuteScalarAsync(token));
        command.CommandText = $"DROP INDEX {Old}";
        await command.ExecuteNonQueryAsync(token);
        command.CommandText = sql;
        await command.ExecuteNonQueryAsync(token);
        await command.ExecuteNonQueryAsync(token);
        command.CommandText = verify;
        Assert.AreEqual("recipientuserid,createdatutc,id", await command.ExecuteScalarAsync(token));
    }

    internal static async Task RestoreLegacyAsync(DbConnection db, CancellationToken token)
    {
        await CreateLegacyAsync(db, token);
        await db.ExecuteAsync(new CommandDefinition($"DROP INDEX {Seek} ON {Table}", cancellationToken: token));
    }

    private static Task CreateLegacyAsync(DbConnection db, CancellationToken token) =>
        db.ExecuteAsync(new CommandDefinition(
            $"CREATE INDEX {Old} ON {Table} (RecipientUserId, CreatedAtUtc, Id)", cancellationToken: token));

    private static Task<int> OldColumnCountAsync(DbConnection db, CancellationToken token) =>
        db.ExecuteScalarAsync<int>(new CommandDefinition("""
            SELECT COUNT(*) FROM information_schema.statistics
            WHERE TABLE_SCHEMA = DATABASE() AND TABLE_NAME = @Table AND INDEX_NAME = @Old
            """, new { Table, Old }, cancellationToken: token));

    private static async Task AssertReadyAsync(DbConnection db, bool mysql, CancellationToken token)
    {
        var keys = mysql
            ? """
              SELECT CONCAT(COLUMN_NAME, ':', COLLATION) FROM information_schema.statistics
              WHERE TABLE_SCHEMA = DATABASE() AND TABLE_NAME = @Table AND INDEX_NAME = @Seek AND IS_VISIBLE = 'YES'
              ORDER BY SEQ_IN_INDEX
              """
            : """
              SELECT CONCAT(c.name, ':', CASE WHEN ic.is_descending_key = 1 THEN 'D' ELSE 'A' END)
              FROM sys.indexes AS i JOIN sys.index_columns AS ic ON i.object_id=ic.object_id AND i.index_id=ic.index_id
              JOIN sys.columns AS c ON c.object_id=ic.object_id AND c.column_id=ic.column_id
              WHERE i.object_id=OBJECT_ID(@Table) AND i.name=@Old AND i.is_disabled=0 AND ic.key_ordinal>0
              ORDER BY ic.key_ordinal
              """;
        var actual = await db.QueryAsync<string>(new CommandDefinition(keys, new { Table, Seek, Old }, cancellationToken: token));
        CollectionAssert.AreEqual(mysql
            ? new[] { "TenantScopeKey:A", "RecipientUserId:A", "CreatedAtUtc:D", "Id:A" }
            : new[] { "RecipientUserId:A", "CreatedAtUtc:D", "Id:A" }, actual.ToArray());
        if (mysql) Assert.AreEqual(0, await OldColumnCountAsync(db, token));
    }

    private static async Task ReplayAsync(DbConnection db, bool mysql, CancellationToken token)
    {
        var name = "Full.NET.Migrations.DbUp.Migrations." + (mysql ? "MySql" : "SqlServer") +
            ".441_NotificationsInboxCursor.sql";
        using var reader = new StreamReader(typeof(DbUpMigrationRunner).Assembly.GetManifestResourceStream(name)
            ?? throw new InvalidOperationException("缺少 441 迁移资源。"));
        var script = await reader.ReadToEndAsync(token);
        // DELIMITER 属于脚本客户端，直接在驱动上重放时保留完整的存储过程定义。
        if (mysql)
            script = script.Replace("DELIMITER $$", "", StringComparison.Ordinal)
                .Replace("END$$", "END;", StringComparison.Ordinal)
                .Replace("DELIMITER ;", "", StringComparison.Ordinal);
        await db.ExecuteAsync(new CommandDefinition(script, cancellationToken: token));
    }
}
