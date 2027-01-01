using Full.NET.Data.Abstractions;
using MySqlConnector;

namespace Full.NET.Data.Dapper;

/// <summary>按数据库原值存放队列排序键，跨轮续扫时无需回读上一条记录。</summary>
public sealed record DistributedQueuePosition(Guid Id, DateTime? NextAttemptAtUtc, DateTime CreatedAtUtc);

/// <summary>由单个轮询循环持有，只在领取事务提交后记录续扫位置。</summary>
public sealed class DistributedQueueScanState
{
    /// <summary>未扫描到尾部且耗尽本轮预算时，下一轮从此位置之后开始。</summary>
    public DistributedQueuePosition? Position { get; set; }
}

/// <summary>在调用方的短事务内，以主键点查尝试锁定分布式队列的候选行。</summary>
public static class DistributedQueueLocks
{
    private const int MaximumPages = 4;
    private const int MaximumCandidates = 1024;

    private static int ConflictNumber(DatabaseProvider provider) => provider switch
    {
        DatabaseProvider.TiDb => 3572,
        DatabaseProvider.OceanBase => 1205,
        _ => throw new ArgumentOutOfRangeException(nameof(provider)),
    };

    /// <summary>在当前事务内执行主键 NOWAIT 查询。条件失效或该行被占用时返回空，其他异常交给调用者回滚。</summary>
    public static async Task<Guid?> TryLockAsync(DatabaseProvider provider, IQueryExecutor queries,
        SqlStatement lockCandidate, IReadOnlyDictionary<string, object?> parameters, CancellationToken token)
    {
        var conflictNumber = ConflictNumber(provider);
        try
        {
            return await queries.QuerySingleOrDefaultAsync<Guid?>(lockCandidate, parameters, token).ConfigureAwait(false);
        }
        catch (Exception error) when (!token.IsCancellationRequested &&
            (error is DataCommandException translated ? translated.InnerException : error) is MySqlException sql &&
            sql.Number == conflictNumber)
        {
            return null;
        }
    }

    /// <summary>分批读取有界候选，只跳过当前引擎明确的 NOWAIT 冲突。</summary>
    public static async Task<(IReadOnlyList<Guid> Ids, DistributedQueuePosition? NextPosition)> SelectAsync(
        DatabaseProvider provider, IQueryExecutor queries, SqlStatement candidates, SqlStatement lockCandidate,
        int batchSize, DistributedQueuePosition? position, CancellationToken token)
    {
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(batchSize);
        _ = ConflictNumber(provider);
        var pageSize = (int)Math.Clamp((long)batchSize * 2, 16, MaximumCandidates / MaximumPages);
        var locked = new List<Guid>();
        var attempted = new HashSet<Guid>();
        for (var page = 0; page < MaximumPages; page++)
        {
            var rows = await queries.QueryAsync<DistributedQueuePosition>(candidates,
                DapperSqlParameters.Create(("Limit", pageSize), ("AfterId", position?.Id),
                    ("AfterNextAttemptAtUtc", position?.NextAttemptAtUtc),
                    ("AfterCreatedAtUtc", position?.CreatedAtUtc)), token).ConfigureAwait(false);
            foreach (var candidate in rows)
            {
                position = candidate;
                var id = candidate.Id;
                // 读已提交下，其他事务改变排序范围时，本轮不重复尝试已见过的主键。
                if (!attempted.Add(id)) continue;
                var record = await TryLockAsync(provider, queries, lockCandidate,
                    DapperSqlParameters.Create(("Id", id)), token).ConfigureAwait(false);
                if (record == id) locked.Add(id);
                if (locked.Count == batchSize) return (locked, null);
            }

            // 短页已到达尾部。满页即使无可用记录，也继续到下一批候选。
            if (rows.Count < pageSize) return (locked, null);
        }

        return (locked, position);
    }
}
