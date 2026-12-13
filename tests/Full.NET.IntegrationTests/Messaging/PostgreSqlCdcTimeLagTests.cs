using Dapper;
using Full.NET.Abstractions.Tenancy;
using Full.NET.Data.Abstractions;
using Full.NET.IntegrationTests.Api;
using Full.NET.IntegrationTests.Data;
using Full.NET.Messaging.Abstractions;
using Microsoft.Extensions.DependencyInjection;
using Npgsql;

namespace Full.NET.IntegrationTests.Messaging;

/// <summary>用 pgoutput 实际返回的 COMMIT 位点验证提交时间差，以及监控角色的权限边界。</summary>
[TestClass]
[DoNotParallelize]
public sealed class PostgreSqlCdcTimeLagTests
{
    [TestMethod]
    public async Task Monitor_reads_commit_lag_with_only_wrapper_permission()
    {
        using var deadline = new CancellationTokenSource(TimeSpan.FromMinutes(2));
        var token = deadline.Token;
        await using var database = await AdditionalDatabaseFixture.StartPostgreSqlAsync(
            token, "-c", "wal_level=logical", "-c", "track_commit_timestamp=on", "-c", "autovacuum=off");
        await using var admin = new NpgsqlConnection(database.ConnectionString);
        await admin.OpenAsync(token);
        var password = Guid.NewGuid().ToString("N");
        await RunAsync($"""
            CREATE TABLE lag_probe (id integer PRIMARY KEY);
            CREATE PUBLICATION lag_probe_pub FOR TABLE lag_probe;
            CREATE ROLE lag_reader LOGIN PASSWORD '{password}';
            """);
        await RunAsync("SELECT pg_create_logical_replication_slot('lag_probe_slot', 'pgoutput')");

        var readerSettings = new NpgsqlConnectionStringBuilder(database.ConnectionString)
        {
            Username = "lag_reader", Password = password
        };
        await using var services = MessagingCdcHealthCollectionTests.Services(
            new DatabaseOptions { Provider = DatabaseProvider.PostgreSql, ConnectionString = readerSettings.ConnectionString });
        await using var scope = services.CreateAsyncScope();
        scope.ServiceProvider.GetRequiredService<ICurrentTenantContextWriter>().SetHost();
        var monitor = scope.ServiceProvider.GetRequiredService<ICdcPlatformHealthReader>();

        await RunAsync("INSERT INTO lag_probe VALUES (1)");
        await Task.Delay(TimeSpan.FromSeconds(1), token);
        await RunAsync("INSERT INTO lag_probe VALUES (2)");
        var positions = (await admin.QueryAsync<long>(new CommandDefinition("""
            SELECT CAST(pg_wal_lsn_diff(lsn, '0/0') AS bigint)
            FROM pg_logical_slot_peek_binary_changes('lag_probe_slot', NULL, NULL,
                'proto_version', '1', 'publication_names', 'lag_probe_pub')
            WHERE get_byte(data, 0) = 67
            ORDER BY lsn
            """, cancellationToken: token))).ToArray();
        Assert.HasCount(2, positions);
        Assert.IsNull(await ReadAsync(positions[0]));

        var script = await File.ReadAllTextAsync(Path.Combine(FullNetApiFactory.FindRepositoryRoot(),
            "deploy", "messaging", "postgresql-cdc-source-lag.sql"), token);
        await RunAsync(script);
        await RunAsync(script);
        Assert.IsNull(await ReadAsync(positions[0]));
        await RunAsync("""
            GRANT USAGE ON SCHEMA fullnet_cdc_monitor TO lag_reader;
            GRANT EXECUTE ON FUNCTION fullnet_cdc_monitor.source_lag_seconds(bigint) TO lag_reader;
            """);
        // 安装和授权本身也可能产生 WAL。用新的提交验证无追赶差时返回零。
        await RunAsync("INSERT INTO lag_probe VALUES (3)");
        var third = await admin.QuerySingleAsync<long>(new CommandDefinition("""
            SELECT CAST(pg_wal_lsn_diff(lsn, '0/0') AS bigint)
            FROM pg_logical_slot_peek_binary_changes('lag_probe_slot', NULL, NULL,
                'proto_version', '1', 'publication_names', 'lag_probe_pub')
            WHERE get_byte(data, 0) = 67
            ORDER BY lsn DESC LIMIT 1
            """, cancellationToken: token));
        Assert.IsTrue(await ReadAsync(positions[0]) is >= 1);
        Assert.AreEqual(0d, await ReadAsync(third));
        Assert.IsNull(await ReadAsync(positions[0] - 1));
        Assert.IsNull(await ReadAsync(long.MaxValue));
        Assert.IsNull(await monitor.ReadSourceTimeLagAsync("another_database", CdcDeliveryPosition.ForPostgreSql(null, third), token));

        await using var reader = new NpgsqlConnection(readerSettings.ConnectionString);
        await reader.OpenAsync(token);
        Assert.IsFalse(await reader.QuerySingleAsync<bool>(new CommandDefinition("""
            SELECT has_function_privilege(
                'fullnet_cdc_monitor.pg_get_wal_records_info(pg_lsn,pg_lsn)', 'EXECUTE')
            """, cancellationToken: token)));

        // 推进到下一个 WAL 段，确认超出扫描预算时不使用墙钟年龄代替。
        await RunAsync("SELECT pg_switch_wal()");
        await RunAsync("INSERT INTO lag_probe VALUES (4)");
        Assert.IsNull(await ReadAsync(third));

        Task RunAsync(string sql) => admin.ExecuteAsync(new CommandDefinition(sql, cancellationToken: token));
        Task<double?> ReadAsync(long offset) => monitor.ReadSourceTimeLagAsync(
            readerSettings.Database!, CdcDeliveryPosition.ForPostgreSql(null, offset), token);
    }
}
