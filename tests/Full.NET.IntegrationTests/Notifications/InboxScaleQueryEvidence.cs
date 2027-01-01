using System.Data.Common;
using System.Diagnostics;
using System.Globalization;
using System.Xml.Linq;
using Dapper;
using Full.NET.Data.Abstractions;
using Full.NET.Data.MySql;
using Full.NET.Modules.Notifications.Contracts;
using Full.NET.Modules.Notifications.Features;
using Full.NET.Modules.Notifications.Persistence;
using Microsoft.Data.SqlClient;
using MySqlConnector;

namespace Full.NET.IntegrationTests.Notifications;

/// <summary>仅对已完成正确性校验的 S 档隔离库采集实际计划。临时索引随自有测试库一起清理。</summary>
internal static class InboxScaleQueryEvidence
{
    // 只使用本轮测试创建的隔离库。计划探针不输出 SQL、参数、连接串或包含常量的原始计划。
    internal static async Task MeasureAsync(DatabaseProvider provider, string connection, string distribution,
        Guid tenant, Guid user, int pageSize, int total, InboxMessageResponse boundary, CancellationToken token)
    {
        var mysql = provider == DatabaseProvider.MySql;
        await using DbConnection db = mysql
            ? new MySqlConnection(MySqlConnectionStringPolicy.Create(connection, MySqlGuidStorageMode.Binary16, false))
            : new SqlConnection(connection);
        await db.OpenAsync(token);
        var prefix = $"INBOX {provider} {distribution}";
        var shapes = new[]
        {
            ("first", mysql ? InboxMessageSql.TenantFirstMySql : InboxMessageSql.TenantFirstSqlServer),
            ("after", mysql ? InboxMessageSql.TenantAfterMySql : InboxMessageSql.TenantAfterSqlServer),
            ("count", InboxMessageSql.CountForRecipient),
            ("offset", mysql ? InboxMessageSql.ListForRecipientMySql : InboxMessageSql.ListForRecipientSqlServer)
        };
        if (mysql)
            await db.ExecuteAsync(new CommandDefinition("SET SESSION information_schema_stats_expiry = 0", cancellationToken: token));
        var trial = mysql ? new MySqlInboxIndexTrial(MySqlConnectionStringPolicy.Create(connection,
            MySqlGuidStorageMode.Binary16, false), tenant, user, pageSize) : null;
        // 正式迁移后的完整游标遍历已完成，仅在自有测试库内重建旧索引作为对照。
        if (mysql) await InboxCursorIndexRecovery.RestoreLegacyAsync(db, token);
        var variants = mysql ? new[] { "baseline", "candidate", "replace" } : new[] { "baseline", "candidate" };
        foreach (var variant in variants)
        {
            if (variant == "candidate")
            {
                var name = mysql ? InboxCursorIndexRecovery.Seek : "IX_fixture_inbox_seek";
                var index = $"""
                    CREATE INDEX {name} ON fn_notifications_inbox_message
                        (TenantScopeKey, RecipientUserId, CreatedAtUtc DESC, Id ASC)
                    """;
                await db.ExecuteAsync(new CommandDefinition(index, cancellationToken: token));
            }
            else if (variant == "replace")
            {
                // 仅在确认候选索引已创建且采样完成后，比较替换旧索引的独立成本。
                await db.ExecuteAsync(new CommandDefinition(
                    "DROP INDEX IX_fn_notifications_inbox_message_RecipientCreatedAtUtc ON fn_notifications_inbox_message",
                    cancellationToken: token));
            }
            if (mysql)
                await db.ExecuteAsync(new CommandDefinition("ANALYZE TABLE fn_notifications_inbox_message", cancellationToken: token));
            else
                await db.ExecuteAsync(new CommandDefinition("UPDATE STATISTICS fn_notifications_inbox_message WITH FULLSCAN", cancellationToken: token));
            var size = mysql
                ? "SELECT DATA_LENGTH AS TableBytes, INDEX_LENGTH AS IndexBytes FROM information_schema.tables WHERE table_schema = DATABASE() AND table_name = 'fn_notifications_inbox_message'"
                : """
                  SELECT SUM(CASE WHEN index_id IN (0,1) THEN used_page_count ELSE 0 END) * 8192 AS TableBytes,
                         SUM(CASE WHEN index_id > 1 THEN used_page_count ELSE 0 END) * 8192 AS IndexBytes
                  FROM sys.dm_db_partition_stats WHERE object_id = OBJECT_ID('dbo.fn_notifications_inbox_message')
                  """;
            var bytes = await db.QuerySingleAsync<(long TableBytes, long IndexBytes)>(
                new CommandDefinition(size, cancellationToken: token));
            Assert.IsTrue(bytes.TableBytes > 0 && bytes.IndexBytes > 0);
            Console.WriteLine($"{prefix} {variant} tableBytes={bytes.TableBytes} indexBytes={bytes.IndexBytes}");
            foreach (var (shape, statement) in shapes)
            {
                var cursor = shape is "first" or "after";
                var parameters = new
                {
                    TenantId = tenant, RecipientUserId = user,
                    TenantScopeKey = NotificationInboxScope.FromTrustedTenantId(tenant).TenantScopeKey,
                    Title = (string?)null, TitlePattern = (string?)null, Status = (string?)null, Archived = false,
                    ProducerKey = (string?)null, SceneKey = (string?)null,
                    CreatedFromUtc = (DateTime?)null, CreatedToUtc = (DateTime?)null,
                    PageSize = cursor ? pageSize + 1 : pageSize, Offset = (long)total - pageSize,
                    BeforeUtc = boundary.CreatedAtUtc.UtcDateTime, AfterId = boundary.Id
                };
                // 先校验两种索引状态下的返回值，再记录独立重放开销，避免把 EXPLAIN 本身计入查询。
                var cmd = new CommandDefinition(statement.Text, parameters, cancellationToken: token);
                var start = Stopwatch.GetTimestamp();
                if (shape == "count")
                    Assert.AreEqual((long)total, await db.QuerySingleAsync<long>(cmd));
                else
                    Assert.AreEqual(shape == "first" ? pageSize + 1 : pageSize, (await db.QueryAsync(cmd)).AsList().Count);
                var ms = Stopwatch.GetElapsedTime(start).TotalMilliseconds;
                var stats = mysql
                    ? await MySqlStatsAsync(db, statement.Text, parameters, token)
                    : await SqlServerStatsAsync(db, cmd, token);
                Console.WriteLine($"{prefix} {variant} {shape} ms={ms:F2} {stats}");
            }
            if (trial is not null) await trial.RunAsync(db, $"{prefix} {variant}", token);
        }
    }

    // MySQL Handler 计数是当前连接的存储引擎访问次数，不能标为 SQL Server 逻辑页读。
    internal static async Task<string> MySqlStatsAsync(DbConnection db, string sql, object parameters, CancellationToken token)
    {
        async Task<long> ReadsAsync()
        {
            var values = await db.QueryAsync<(string Name, string Value)>(new CommandDefinition(
                "SHOW SESSION STATUS LIKE 'Handler_read%'", cancellationToken: token));
            return values.Sum(row => long.Parse(row.Value, CultureInfo.InvariantCulture));
        }
        var before = await ReadsAsync();
        var plan = await db.QuerySingleAsync<string>(new CommandDefinition(
            "EXPLAIN ANALYZE " + sql, parameters, cancellationToken: token));
        var reads = await ReadsAsync() - before;
        Assert.IsTrue(plan.Contains("actual time", StringComparison.OrdinalIgnoreCase));
        Assert.IsTrue(reads > 0);
        var index = new[] { InboxCursorIndexRecovery.Seek, "IX_fn_notifications_inbox_message_RecipientCreatedAtUtc",
            "IX_fn_notifications_inbox_Scope_Unread", "IX_fn_notifications_inbox_message_RecipientUnread",
            "UX_fn_notifications_inbox_Intent_Recipient" }
            .FirstOrDefault(name => plan.Contains(name, StringComparison.OrdinalIgnoreCase)) ?? "other";
        return $"handlerReads={reads} sort={plan.Contains("Sort:", StringComparison.OrdinalIgnoreCase)} index={index}";
    }

    private static async Task<string> SqlServerStatsAsync(DbConnection db, CommandDefinition cmd, CancellationToken token)
    {
        await db.ExecuteAsync(new CommandDefinition("SET STATISTICS XML ON", cancellationToken: token));
        try
        {
            await using var reader = await db.ExecuteReaderAsync(cmd);
            do
            {
                while (await reader.ReadAsync(token))
                {
                    if (reader.FieldCount != 1 || reader.GetValue(0) is not string xml ||
                        !xml.Contains("ShowPlanXML", StringComparison.Ordinal)) continue;
                    var doc = XDocument.Parse(xml);
                    XNamespace ns = "http://schemas.microsoft.com/sqlserver/2004/07/showplan";
                    var reads = doc.Descendants(ns + "RunTimeCountersPerThread")
                        .Sum(x => (long?)x.Attribute("ActualLogicalReads") ?? 0);
                    Assert.IsTrue(reads > 0);
                    var sort = doc.Descendants(ns + "RelOp").Any(x => (string?)x.Attribute("PhysicalOp") == "Sort");
                    var indexes = doc.Descendants(ns + "Object").Attributes("Index").Select(x => x.Value).Distinct();
                    return $"logicalPages={reads} sort={sort} indexes={string.Join(',', indexes)}";
                }
            } while (await reader.NextResultAsync(token));
            throw new InvalidOperationException("SQL Server 未返回实际计划。");
        }
        finally
        {
            await db.ExecuteAsync("SET STATISTICS XML OFF");
        }
    }
}
