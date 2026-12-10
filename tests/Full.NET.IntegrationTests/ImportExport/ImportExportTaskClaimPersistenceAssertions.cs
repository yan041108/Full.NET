using System.Data.Common;
using Dapper;
using Full.NET.Data.Abstractions;
using Full.NET.Data.MySql;
using Full.NET.IntegrationTests.Migrations;
using Full.NET.Migrations.DbUp;
using Full.NET.Modules.ImportExport.Persistence;
using Microsoft.Data.SqlClient;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using MySqlConnector;

namespace Full.NET.IntegrationTests.ImportExport;

/// <summary>使用生产领取 SQL 验证租户隔离、并发争抢与到期租约重领。</summary>
internal static class ImportExportTaskClaimPersistenceAssertions
{
    /// <summary>检查点和任务失败共用同库，等待锁跨过到期时保留旧进度及可恢复租约。</summary>
    private static async Task CheckpointLockWaitAsync(DatabaseProvider provider, DbConnection connection, DbConnection other,
        Guid tenantA, Guid tenantB, Guid taskA)
    {
        Assert.IsNull(await other.QuerySingleOrDefaultAsync<CompletionRow>(CheckpointLockSql(provider), new { TenantId = tenantB, Id = taskA }));
        foreach (var failed in new[] { false, true })
        {
            await connection.ExecuteAsync("UPDATE fn_import_export_task SET StatusKey='queued',LeaseId=NULL,LeaseExpiresAtUtc=NULL,NextLineNumber=0,ProcessedRowCount=0,SucceededRowCount=0,ExecutionFailedRowCount=0,ExecutionCompletedAtUtc=NULL,ErrorCode=NULL WHERE TenantId=@TenantId AND Id=@Id",
                new { TenantId = tenantA, Id = taskA });
            Assert.AreEqual(taskA, await ClaimAsync(provider, connection, tenantA, DateTime.UtcNow));
            var lease = await connection.QuerySingleAsync<Guid>("SELECT LeaseId FROM fn_import_export_task WHERE Id=@Id", new { Id = taskA });
            await using var held = await connection.BeginTransactionAsync();
            var expiry = DateTime.UtcNow.AddSeconds(1);
            await connection.ExecuteAsync("UPDATE fn_import_export_task SET LeaseExpiresAtUtc=@Expiry WHERE TenantId=@TenantId AND Id=@Id",
                new { TenantId = tenantA, Id = taskA, Expiry = expiry }, held);
            var started = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
            var completion = CompleteAfterLockAsync(provider, other, tenantA, taskA, lease, failed, started);
            await started.Task.WaitAsync(TimeSpan.FromSeconds(5)); Assert.IsFalse(completion.IsCompleted);
            var wait = expiry - DateTime.UtcNow + TimeSpan.FromMilliseconds(100);
            if (wait > TimeSpan.Zero) await Task.Delay(wait);
            await held.CommitAsync();
            Assert.AreEqual(0, await completion.WaitAsync(TimeSpan.FromSeconds(10)));
            Assert.AreEqual("executing", await StatusAsync(connection, taskA));
            Assert.AreEqual(0, await connection.QuerySingleAsync<int>("SELECT NextLineNumber FROM fn_import_export_task WHERE Id=@Id", new { Id = taskA }));
            Assert.IsNull(await connection.QuerySingleAsync<string?>("SELECT ErrorCode FROM fn_import_export_task WHERE Id=@Id", new { Id = taskA }));
            Assert.AreEqual(lease, await connection.QuerySingleAsync<Guid>("SELECT LeaseId FROM fn_import_export_task WHERE Id=@Id", new { Id = taskA }));
            Assert.AreEqual(taskA, await ClaimAsync(provider, other, tenantA, DateTime.UtcNow));
            Assert.AreNotEqual(lease, await connection.QuerySingleAsync<Guid>("SELECT LeaseId FROM fn_import_export_task WHERE Id=@Id", new { Id = taskA }));
        }
    }

    private static async Task<int> CompleteAfterLockAsync(DatabaseProvider provider, DbConnection connection, Guid tenant, Guid task,
        Guid lease, bool failed, TaskCompletionSource started)
    {
        await using var transaction = await connection.BeginTransactionAsync();
        var pending = connection.QuerySingleAsync<CompletionRow>(CheckpointLockSql(provider),
            new { TenantId = tenant, Id = task }, transaction, commandTimeout: 10);
        started.TrySetResult(); var row = await pending; var now = DateTime.UtcNow;
        var expiry = row.LeaseExpiresAtUtc switch { DateTimeOffset value => value.UtcDateTime,
            DateTime value => DateTime.SpecifyKind(value, DateTimeKind.Utc), _ => throw new InvalidDataException("导入租约时间类型不符。") };
        var affected = row.TenantId == tenant && row.StatusKey == "executing" && row.LeaseId == lease && expiry > now
            ? await connection.ExecuteAsync(CheckpointWriteSql(failed), new { TenantId = tenant, Id = task,
                LeaseId = lease, NowUtc = now, ExecutionCompletedAtUtc = now, StatusKey = "execution_succeeded", ProcessedRowCount = 1,
                SucceededRowCount = 1, ExecutionFailedRowCount = 0, NextLineNumber = 1, ExecutionRowsJson = "[]",
                ErrorReceiptFileId = (Guid?)null, ErrorCode = failed ? "probe" : null }, transaction) : 0;
        await transaction.CommitAsync(); return affected;
    }

    private static string CheckpointLockSql(DatabaseProvider provider) => provider == DatabaseProvider.SqlServer
        ? ImportExportTaskSql.LockExecutionSqlServer.Text
        : ImportExportTaskSql.LockExecutionMySql.Text;

    private static string CheckpointWriteSql(bool failed) => failed
        ? ImportExportTaskSql.MarkExecutionFailed.Text
        : ImportExportTaskSql.UpdateExecutionProgress.Text;

    private sealed class CompletionRow
    {
        public Guid TenantId { get; set; }
        public Guid? LeaseId { get; set; }
        public object? LeaseExpiresAtUtc { get; set; }
        public string StatusKey { get; set; } = "";
    }

    /// <summary>取消 CAS 保持可信归属与版本，取消终态不能重领或被旧进度覆盖。</summary>
    public static async Task Cancellation_is_fenced_and_preserves_checkpoint_async(DatabaseProvider provider)
    {
        var (first, second, tenantA, tenantB, taskA, taskB) = await SeedQueuedPairAsync(provider);
        await using var connection = first; await using var unused = second;
        var owner = await connection.QuerySingleAsync<Guid>("SELECT RequestedByUserId FROM fn_import_export_task WHERE Id=@Id", new { Id = taskA });
        var now = DateTime.UtcNow;
        Task<int> Cancel(Guid tenant, Guid actor, long version) => connection.ExecuteAsync(ImportExportTaskSql.CancelOwnedPending.Text,
            new { Id = taskA, TenantId = tenant, UserId = actor, Version = version, Now = now });
        Assert.AreEqual(0, await Cancel(tenantB, owner, 1));
        Assert.AreEqual(0, await Cancel(tenantA, Guid.CreateVersion7(), 1));
        Assert.AreEqual(0, await Cancel(tenantA, owner, 2));
        Assert.AreEqual(taskA, await ClaimAsync(provider, connection, tenantA, now));
        Assert.AreEqual(0, await Cancel(tenantA, owner, 1));
        // 模拟真实批次回到同一 queued 状态，版本和检查点已有推进；旧取消不能造成 ABA 覆盖。
        await connection.ExecuteAsync("UPDATE fn_import_export_task SET StatusKey='queued', Version=3, NextLineNumber=1, ProcessedRowCount=1, SucceededRowCount=1, LeaseId=NULL, LeaseExpiresAtUtc=NULL WHERE Id=@Id", new { Id = taskA });
        Assert.AreEqual(0, await Cancel(tenantA, owner, 1));
        Assert.AreEqual(1, await Cancel(tenantA, owner, 3));
        Assert.AreEqual(0, await Cancel(tenantA, owner, 3));
        Assert.IsNull(await ClaimAsync(provider, connection, tenantA, now.AddHours(1)));
        Assert.AreEqual("canceled", await StatusAsync(connection, taskA));
        Assert.AreEqual("queued", await StatusAsync(connection, taskB));
        Assert.AreEqual(1, await connection.QuerySingleAsync<int>("SELECT NextLineNumber FROM fn_import_export_task WHERE Id=@Id", new { Id = taskA }));
        Assert.AreEqual(4L, await connection.QuerySingleAsync<long>("SELECT Version FROM fn_import_export_task WHERE Id=@Id", new { Id = taskA }));
        Assert.AreEqual(0, await connection.ExecuteAsync(ImportExportTaskSql.MarkExecutionFailed.Text, new { Id = taskA, TenantId = tenantA,
            LeaseId = Guid.CreateVersion7(), NowUtc = now, ErrorCode = "stale", ExecutionCompletedAtUtc = now }));
    }

    /// <summary>两个连接同时取消和领取同一任务，最多一个状态转换成功。</summary>
    public static async Task Cancellation_and_claim_have_one_winner_async(DatabaseProvider provider)
    {
        var (first, second, tenantA, _, taskA, _) = await SeedQueuedPairAsync(provider);
        await using var connection = first; await using var other = second;
        var owner = await connection.QuerySingleAsync<Guid>("SELECT RequestedByUserId FROM fn_import_export_task WHERE Id=@Id", new { Id = taskA });
        var now = DateTime.UtcNow;
        var cancellation = connection.ExecuteAsync(ImportExportTaskSql.CancelOwnedPending.Text,
            new { Id = taskA, TenantId = tenantA, UserId = owner, Version = 1L, Now = now });
        var claim = ClaimAsync(provider, other, tenantA, now);
        await Task.WhenAll(cancellation, claim);
        Assert.AreEqual(1, cancellation.Result + (claim.Result == taskA ? 1 : 0));
        Assert.AreEqual(cancellation.Result == 1 ? "canceled" : "executing", await StatusAsync(connection, taskA));
    }

    /// <summary>领取必须带可信 TenantId；租户 A 不能拿走租户 B 的排队任务。</summary>
    /// <param name="provider">正式支持的数据库提供程序。</param>
    public static async Task Claim_is_isolated_to_current_tenant_async(DatabaseProvider provider)
    {
        var (first, second, tenantA, tenantB, taskA, taskB) = await SeedQueuedPairAsync(provider).ConfigureAwait(false);
        await using var connection = first;
        await using var unused = second;
        var now = DateTime.UtcNow;
        var claimed = await ClaimAsync(provider, connection, tenantA, now).ConfigureAwait(false);
        Assert.AreEqual(taskA, claimed);
        Assert.AreEqual("queued", await StatusAsync(connection, taskB).ConfigureAwait(false));
        Assert.AreEqual("executing", await StatusAsync(connection, taskA).ConfigureAwait(false));
        var stolen = await ClaimAsync(provider, connection, tenantA, now.AddSeconds(1)).ConfigureAwait(false);
        Assert.IsNull(stolen);
        _ = tenantB;
    }

    /// <summary>两个实例同时领取同一租户的一条排队任务时，只能有一个写入租约。</summary>
    /// <param name="provider">正式支持的数据库提供程序。</param>
    public static async Task Concurrent_claim_admits_only_one_owner_async(DatabaseProvider provider)
    {
        var (first, second, tenantA, _, taskA, _) = await SeedQueuedPairAsync(provider).ConfigureAwait(false);
        await using var firstConnection = first;
        await using var secondConnection = second;
        var now = DateTime.UtcNow;
        var claims = await Task.WhenAll(
            ClaimAsync(provider, firstConnection, tenantA, now),
            ClaimAsync(provider, secondConnection, tenantA, now)).ConfigureAwait(false);
        Assert.AreEqual(1, claims.Count(id => id == taskA));
        Assert.AreEqual(1, claims.Count(id => id is null));
        Assert.AreEqual("executing", await StatusAsync(firstConnection, taskA).ConfigureAwait(false));
    }

    /// <summary>执行中但租约已到期的任务必须能被另一连接重新领取。</summary>
    /// <param name="provider">正式支持的数据库提供程序。</param>
    public static async Task Expired_executing_lease_can_be_reclaimed_async(DatabaseProvider provider)
    {
        var (first, second, tenantA, tenantB, taskA, _) = await SeedQueuedPairAsync(provider).ConfigureAwait(false);
        await using var connection = first;
        await using var unused = second;
        // 使用两种提供程序都能精确表示的整秒，避免 DateTime 参数舍入使相等边界变成未来期限。
        var instant = DateTime.UtcNow;
        var now = new DateTime(instant.Ticks - instant.Ticks % TimeSpan.TicksPerSecond, DateTimeKind.Utc);
        var oldLeaseId = Guid.CreateVersion7();
        var currentLeaseId = Guid.Empty;
        await connection.ExecuteAsync(
            """
            UPDATE fn_import_export_task
            SET StatusKey = 'executing', LeaseId = @LeaseId, LeaseExpiresAtUtc = @LeaseExpiresAtUtc
            WHERE Id = @Id
            """,
            new { Id = taskA, LeaseId = oldLeaseId, LeaseExpiresAtUtc = now.AddMinutes(-2) }).ConfigureAwait(false);
        await AssertWritesAsync(oldLeaseId, tenantA, 0).ConfigureAwait(false);
        // 等于期限和缺少期限均拒绝，不允许旧版本遗留租约继续写入。
        foreach (var expiry in new DateTime?[] { now, null })
        {
            await connection.ExecuteAsync("UPDATE fn_import_export_task SET LeaseExpiresAtUtc=@Expiry WHERE Id=@Id",
                new { Id = taskA, Expiry = expiry }).ConfigureAwait(false);
            await AssertWritesAsync(oldLeaseId, tenantA, 0).ConfigureAwait(false);
        }
        var claimed = await ClaimAsync(provider, connection, tenantA, now).ConfigureAwait(false);
        Assert.AreEqual(taskA, claimed);
        Assert.AreEqual("executing", await StatusAsync(connection, taskA).ConfigureAwait(false));
        currentLeaseId = await connection.QuerySingleAsync<Guid>("SELECT LeaseId FROM fn_import_export_task WHERE Id=@Id", new { Id = taskA }).ConfigureAwait(false);
        await AssertWritesAsync(oldLeaseId, tenantA, 0).ConfigureAwait(false);
        await AssertWritesAsync(currentLeaseId, tenantB, 0).ConfigureAwait(false);
        await AssertWritesAsync(currentLeaseId, tenantA, 1).ConfigureAwait(false);
        await CheckpointLockWaitAsync(provider, connection, unused, tenantA, tenantB, taskA).ConfigureAwait(false);

        // 同一迁移环境验证两条真实生产语句，避免为每个边界重复创建数据库。
        async Task AssertWritesAsync(Guid leaseId, Guid tenantId, int expected)
        {
            foreach (var failed in new[] { false, true })
            {
                var statement = CheckpointWriteSql(failed);
                var affected = await connection.ExecuteAsync(statement, new
                {
                    Id = taskA, TenantId = tenantId, LeaseId = leaseId, NowUtc = now,
                    StatusKey = "execution_succeeded", ProcessedRowCount = 1, SucceededRowCount = 1,
                    ExecutionFailedRowCount = 0, NextLineNumber = 1, ExecutionRowsJson = "[]",
                    ErrorReceiptFileId = (Guid?)null, ExecutionCompletedAtUtc = now, ErrorCode = "probe",
                }).ConfigureAwait(false);
                Assert.AreEqual(expected, affected, $"{provider}/{(failed ? "failed" : "progress")}");
                if (expected == 0)
                {
                    Assert.AreEqual("executing", await StatusAsync(connection, taskA).ConfigureAwait(false));
                    Assert.AreEqual(0, await connection.QuerySingleAsync<int>("SELECT NextLineNumber FROM fn_import_export_task WHERE Id=@Id", new { Id = taskA }).ConfigureAwait(false));
                }
                else
                {
                    // 有效持有者确实能完成写入，终态也不能被同一租约重复覆盖。
                    Assert.AreEqual(0, await connection.ExecuteAsync(statement, new
                    {
                        Id = taskA, TenantId = tenantId, LeaseId = leaseId, NowUtc = now,
                        StatusKey = "queued", ProcessedRowCount = 0, SucceededRowCount = 0,
                        ExecutionFailedRowCount = 0, NextLineNumber = 0, ExecutionRowsJson = "[]",
                        ErrorReceiptFileId = (Guid?)null, ExecutionCompletedAtUtc = now, ErrorCode = "probe",
                    }).ConfigureAwait(false));
                    await connection.ExecuteAsync("UPDATE fn_import_export_task SET StatusKey='executing', LeaseId=@LeaseId, LeaseExpiresAtUtc=@Expiry WHERE Id=@Id",
                        new { Id = taskA, LeaseId = currentLeaseId, Expiry = now.AddMinutes(1) }).ConfigureAwait(false);
                }
            }
        }
    }

    /// <summary>写入两个租户各一条 queued 任务，返回两条连接。</summary>
    private static async Task<(DbConnection First, DbConnection Second, Guid TenantA, Guid TenantB, Guid TaskA, Guid TaskB)> SeedQueuedPairAsync(DatabaseProvider provider)
    {
        var connectionString = provider == DatabaseProvider.SqlServer
            ? await SharedDatabaseFixture.CreateSqlServerDatabaseAsync().ConfigureAwait(false)
            : await SharedDatabaseFixture.CreateMySqlDatabaseAsync().ConfigureAwait(false);
        var runner = new DbUpMigrationRunner(Options.Create(new DatabaseOptions
        {
            Provider = provider,
            ConnectionString = connectionString,
            MySqlGuidStorageMode = MySqlGuidStorageMode.Binary16,
            CommandTimeoutSeconds = 300,
        }), NullLoggerFactory.Instance, MigrationContractOptionFactory.UuidOptions(), MigrationContractOptionFactory.NamingOptions());
        await runner.MigrateAsync().ConfigureAwait(false);
        var first = Connection(provider, connectionString);
        var second = Connection(provider, connectionString);
        await first.OpenAsync().ConfigureAwait(false);
        await second.OpenAsync().ConfigureAwait(false);
        var tenantA = Guid.CreateVersion7();
        var tenantB = Guid.CreateVersion7();
        var taskA = Guid.CreateVersion7();
        var taskB = Guid.CreateVersion7();
        var now = DateTime.UtcNow;
        await InsertQueuedAsync(first, taskA, tenantA, now).ConfigureAwait(false);
        await InsertQueuedAsync(first, taskB, tenantB, now.AddMilliseconds(1)).ConfigureAwait(false);
        return (first, second, tenantA, tenantB, taskA, taskB);
    }

    /// <summary>按生产 Insert 语句写入一条可领取的导入任务。</summary>
    private static Task<int> InsertQueuedAsync(DbConnection connection, Guid id, Guid tenantId, DateTime createdAtUtc) =>
        connection.ExecuteAsync(ImportExportTaskSql.Insert.Text, new
        {
            Id = id,
            TenantId = tenantId,
            SchemaKey = "users",
            SchemaDisplayName = "users",
            WorksheetKey = "sheet1",
            SourceFileId = Guid.CreateVersion7(),
            SourceFileName = "users.xlsx",
            SourceExpiresAtUtc = createdAtUtc.AddDays(1),
            StatusKey = "queued",
            TotalRows = 1,
            ValidRowCount = 1,
            InvalidRowCount = 0,
            PreviewRowsJson = "[]",
            ErrorCode = (string?)null,
            RequestedByUserId = Guid.CreateVersion7(),
            CreatedAtUtc = createdAtUtc,
            PreviewCompletedAtUtc = createdAtUtc,
            ProcessedRowCount = 0,
            SucceededRowCount = 0,
            ExecutionFailedRowCount = 0,
            NextLineNumber = 0,
            ExecutionRowsJson = (string?)null,
            ErrorReceiptFileId = (Guid?)null,
            ExecutionStartedAtUtc = (DateTime?)null,
            ExecutionCompletedAtUtc = (DateTime?)null,
            LeaseId = (Guid?)null,
            LeaseExpiresAtUtc = (DateTime?)null,
            ColumnMappingJson = (string?)null,
            Version = 1L,
        });

    /// <summary>按提供程序执行生产领取语句，返回被占用的任务标识。</summary>
    /// <param name="provider">数据库提供程序。</param>
    /// <param name="connection">已打开的独立连接。</param>
    /// <param name="tenantId">必须由调用方注入的可信租户。</param>
    /// <param name="now">领取时钟。</param>
    private static async Task<Guid?> ClaimAsync(DatabaseProvider provider, DbConnection connection, Guid tenantId, DateTime now)
    {
        var leaseId = Guid.CreateVersion7();
        var leaseExpiresAtUtc = now.AddSeconds(60);
        if (provider == DatabaseProvider.SqlServer)
        {
            var rows = await connection.QueryAsync<ClaimedRow>(
                ImportExportTaskSql.ClaimQueuedSqlServer.Text,
                new { TenantId = tenantId, Now = now, LeaseId = leaseId, LeaseExpiresAtUtc = leaseExpiresAtUtc }).ConfigureAwait(false);
            var list = rows.AsList();
            return list.Count == 0 ? null : list[0].Id;
        }

        await using var transaction = await connection.BeginTransactionAsync().ConfigureAwait(false);
        var ids = (await connection.QueryAsync<Guid>(
            ImportExportTaskSql.SelectClaimableIdsMySql.Text,
            new { TenantId = tenantId, Now = now },
            transaction).ConfigureAwait(false)).AsList();
        if (ids.Count == 0)
        {
            await transaction.RollbackAsync().ConfigureAwait(false);
            return null;
        }

        await connection.ExecuteAsync(
            ImportExportTaskSql.ClaimByIdsMySql.Text,
            new { Ids = ids, TenantId = tenantId, Now = now, LeaseId = leaseId, LeaseExpiresAtUtc = leaseExpiresAtUtc },
            transaction).ConfigureAwait(false);
        await transaction.CommitAsync().ConfigureAwait(false);
        return ids[0];
    }

    /// <summary>读取任务当前状态，确认领取没有改写其他租户行。</summary>
    private static Task<string> StatusAsync(DbConnection connection, Guid id) =>
        connection.QuerySingleAsync<string>("SELECT StatusKey FROM fn_import_export_task WHERE Id=@Id", new { Id = id });

    /// <summary>只投影 OUTPUT 的主键，避免把领取行的全部列绑到测试模型。</summary>
    private sealed class ClaimedRow
    {
        public Guid Id { get; set; }
    }

    /// <summary>创建标准 UUID 字节序的独立测试连接。</summary>
    private static DbConnection Connection(DatabaseProvider provider, string connectionString) => provider == DatabaseProvider.SqlServer
        ? new SqlConnection(connectionString)
        : new MySqlConnection(MySqlConnectionStringPolicy.Create(connectionString, MySqlGuidStorageMode.Binary16, allowUserVariables: false));
}
