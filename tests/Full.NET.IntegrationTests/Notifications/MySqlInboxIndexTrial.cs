using System.Data.Common;
using System.Diagnostics;
using Dapper;
using Full.NET.Modules.Notifications.Features;
using Full.NET.Modules.Notifications.Persistence;
using MySqlConnector;

namespace Full.NET.IntegrationTests.Notifications;

/// <summary>仅对隔离的 MySQL 站内信库比较索引写入代价、混合读与筛选。写入和查询使用不同会话。</summary>
internal sealed class MySqlInboxIndexTrial(string connection, Guid tenant, Guid user, int pageSize)
{
    private const int Rounds = 12;
    private const int BatchSize = 24;
    private readonly string tenantKey = NotificationInboxScope.FromTrustedTenantId(tenant).TenantScopeKey;
    private readonly Dictionary<string, Guid[]> reference = new(StringComparer.Ordinal);

    internal async Task RunAsync(DbConnection db, string prefix, CancellationToken token)
    {
        await using var writer = new MySqlConnection(connection);
        await writer.OpenAsync(token);
        await MeasureReadAsync(db, prefix, "first", false, null, token);
        await MeasureReadAsync(db, prefix, "unread", false, "unread", token);

        var inserted = new List<Guid>();
        var writes = new List<double>();
        var pairs = new List<double>();
        var overlapping = 0;
        for (var i = 0; i < Rounds; i++)
        {
            // 固定每批时间并避开原数据时间范围。读者只能看到已提交批次。
            var timestamp = new DateTimeOffset(2026, 2, 1, 0, 0, 0, TimeSpan.Zero).AddSeconds(i);
            var batch = Enumerable.Range(0, BatchSize).Select(_ => Guid.CreateVersion7(timestamp)).ToArray();
            var watch = Stopwatch.GetTimestamp();
            var write = WriteAsync(writer, batch, timestamp.UtcDateTime, token);
            var read = db.QueryAsync<Guid>(new CommandDefinition(InboxMessageSql.TenantFirstMySql.Text,
                Parameters(false, null), cancellationToken: token));
            if (!write.IsCompleted && !read.IsCompleted) overlapping++;
            await Task.WhenAll(write, read);
            writes.Add(await write);
            var ids = (await read).AsList();
            Assert.AreEqual(pageSize + 1, ids.Count);
            Assert.AreEqual(ids.Count, ids.Distinct().Count());
            inserted.AddRange(batch);
            // 并发窗口以较晚返回的一方为准，不把它误报为单次读延迟。
            pairs.Add(Stopwatch.GetElapsedTime(watch).TotalMilliseconds);
        }
        Assert.IsTrue(overlapping > 0);
        var all = inserted.ToArray();
        const string receipt = """
            SELECT COUNT(*) AS Total, SUM(ArchivedAtUtc IS NOT NULL) AS Archived,
                   SUM(Status = 'read') AS Seen FROM fn_notifications_inbox_message
            WHERE TenantId = @Tenant AND TenantScopeKey = @Scope AND RecipientUserId = @User AND Id IN @Ids
            """;
        var scope = new { Tenant = tenant, Scope = tenantKey, User = user, Ids = all };
        var counts = await db.QuerySingleAsync<(int Total, int Archived, int Seen)>(
            new CommandDefinition(receipt, scope, cancellationToken: token));
        Assert.AreEqual((Rounds * BatchSize, Rounds * BatchSize / 2, Rounds), counts);
        var archived = await MeasureReadAsync(db, prefix, "archived", true, null, token);
        var ordered = inserted.Chunk(BatchSize).Reverse().SelectMany(batch => batch.Take(BatchSize / 2).Order()).Take(pageSize + 1);
        CollectionAssert.AreEqual(ordered.ToArray(), archived);
        const string cleanup = """
            DELETE FROM fn_notifications_inbox_message
            WHERE TenantId = @Tenant AND TenantScopeKey = @Scope AND RecipientUserId = @User AND Id IN @Ids
            """;
        Assert.AreEqual(all.Length, await db.ExecuteAsync(new CommandDefinition(cleanup, scope, cancellationToken: token)));
        Assert.AreEqual(0, await db.ExecuteScalarAsync<int>(new CommandDefinition(receipt, scope, cancellationToken: token)));
        Console.WriteLine($"{prefix} mixed commits={Rounds} overlapping={overlapping} inserted={counts.Total} " +
            $"archived={counts.Archived} seen={counts.Seen} writeP50Ms={Median(writes):F2} " +
            $"writeMaxMs={writes.Max():F2} pairP50Ms={Median(pairs):F2}");
    }

    private object Parameters(bool archived, string? status) => new
    {
        TenantId = tenant, RecipientUserId = user, TenantScopeKey = tenantKey,
        Title = (string?)null, TitlePattern = (string?)null, Status = status, Archived = archived,
        ProducerKey = (string?)null, SceneKey = (string?)null,
        CreatedFromUtc = (DateTime?)null, CreatedToUtc = (DateTime?)null, PageSize = pageSize + 1
    };

    private async Task<Guid[]> MeasureReadAsync(DbConnection db, string prefix, string shape, bool archived,
        string? status, CancellationToken token)
    {
        var parameters = Parameters(archived, status);
        var sql = InboxMessageSql.TenantFirstMySql.Text;
        var samples = new List<double>();
        Guid[]? expected = null;
        for (var i = 0; i < 9; i++)
        {
            var start = Stopwatch.GetTimestamp();
            var result = (await db.QueryAsync<Guid>(new CommandDefinition(sql, parameters, cancellationToken: token))).ToArray();
            if (i >= 2) samples.Add(Stopwatch.GetElapsedTime(start).TotalMilliseconds);
            Assert.AreEqual(pageSize + 1, result.Length);
            expected ??= result;
            CollectionAssert.AreEqual(expected, result);
        }
        Assert.IsNotNull(expected);
        if (!archived && !reference.TryAdd(shape, expected))
            CollectionAssert.AreEqual(reference[shape], expected);
        var stats = await InboxScaleQueryEvidence.MySqlStatsAsync(db, sql, parameters, token);
        Console.WriteLine($"{prefix} repeat-{shape} samples={samples.Count} medianMs={Median(samples):F2} " +
            $"maxMs={samples.Max():F2} {stats}");
        return expected;
    }

    private async Task<double> WriteAsync(MySqlConnection writer, Guid[] batch, DateTime now, CancellationToken token)
    {
        var start = Stopwatch.GetTimestamp();
        await using var tx = await writer.BeginTransactionAsync(token);
        foreach (var id in batch)
        {
            var args = new
            {
                Id = id, TenantId = tenant, RecipientUserId = user, Title = "索引对照", Content = "合成数据",
                Status = "unread", CreatedAtUtc = now, CreatedByUserId = user, TenantScopeKey = tenantKey
            };
            Assert.AreEqual(1, await writer.ExecuteAsync(new CommandDefinition(
                InboxMessageSql.InsertTenant.Text, args, tx, cancellationToken: token)));
        }
        Assert.AreEqual(1, await writer.ExecuteAsync(new CommandDefinition(InboxMessageSql.MarkRead.Text,
            new { Id = batch[0], RecipientUserId = user, TenantScopeKey = tenantKey,
                ReadStatus = "read", UnreadStatus = "unread", ReadAtUtc = now }, tx, cancellationToken: token)));
        Assert.AreEqual(batch.Length / 2, await writer.ExecuteAsync(new CommandDefinition(
            NotificationLifecycleSql.Archive.Text, new { TenantScopeKey = tenantKey, UserId = user,
                Ids = batch[..(batch.Length / 2)], Now = now }, tx, cancellationToken: token)));
        await tx.CommitAsync(token);
        return Stopwatch.GetElapsedTime(start).TotalMilliseconds;
    }

    private static double Median(List<double> values)
    {
        var sorted = values.Order().ToArray();
        return (sorted[(sorted.Length - 1) / 2] + sorted[sorted.Length / 2]) / 2;
    }
}
