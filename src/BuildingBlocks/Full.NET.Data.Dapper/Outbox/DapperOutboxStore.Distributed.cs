using Full.NET.Data.Abstractions;
using MySqlConnector;

namespace Full.NET.Data.Dapper.Outbox;

internal sealed partial class DapperOutboxStore
{
    private bool Distributed => _databaseOptions.Provider is DatabaseProvider.TiDb or DatabaseProvider.OceanBase;

    // 两库的跳锁行为不同。候选快照仅用于排序，持有主键锁后必须再次检查可领取条件。
    private Task<IReadOnlyList<OutboxEnvelope>> AcquireDistributedAsync(int batchSize, TimeSpan lease, CancellationToken token) =>
        transaction.ExecuteAsync<IReadOnlyList<OutboxEnvelope>>(async ct =>
        {
            var candidates = await queryExecutor.QueryAsync<Guid>(DistributedOutboxSql.Candidates,
                DapperSqlParameters.Create(("Limit", Math.Clamp((long)batchSize * 2, 16, 1024))), ct);
            var ids = new List<Guid>();
            foreach (var id in candidates)
            {
                try
                {
                    var locked = await queryExecutor.QuerySingleOrDefaultAsync<Guid?>(DistributedOutboxSql.LockCandidate,
                        DapperSqlParameters.Create(("Id", id)), ct);
                    if (locked == id) ids.Add(id);
                    if (ids.Count == batchSize) break;
                }
                catch (Exception error) when (!ct.IsCancellationRequested && IsPointLockConflict(error))
                {
                    // 仅跳过该条 NOWAIT 的已知冲突。死锁、取消及写入异常必须回滚整个批次。
                }
            }

            if (ids.Count == 0) return [];
            var lockId = idGenerator.NewId();
            var args = DapperSqlParameters.Create(("Ids", ids.ToArray()), ("LockId", lockId),
                ("LeaseMicros", LeaseMicroseconds(lease)));
            var affected = await commandExecutor.ExecuteAsync(DistributedOutboxSql.Claim, args, ct);
            var rows = await queryExecutor.QueryAsync<MySqlOutboxRow>(DistributedOutboxSql.ReadClaim, args, ct);
            if (affected != ids.Count || rows.Count != affected || !ids.ToHashSet().SetEquals(rows.Select(row => row.Id)))
                throw new OutboxLeaseLostException(lockId);
            return rows.Select(Map).ToArray();
        }, token);

    private bool IsPointLockConflict(Exception error)
    {
        var cause = error is DataCommandException ? error.InnerException : error;
        return cause is MySqlException sql && sql.Number == (_databaseOptions.Provider == DatabaseProvider.TiDb ? 3572 : 1205);
    }

    private static long LeaseMicroseconds(TimeSpan lease) =>
        lease.Ticks >= TimeSpan.TicksPerMicrosecond
            ? lease.Ticks / TimeSpan.TicksPerMicrosecond
            : throw new ArgumentOutOfRangeException(nameof(lease));

    private Task<int> CompleteDistributedAsync(Guid id, Guid lockId, CancellationToken token) =>
        transaction.ExecuteAsync(async ct =>
        {
            var result = await multiResultQueryExecutor.QueryMultipleAsync(
                DistributedOutboxSql.Complete,
                DapperSqlParameters.Create(("Ids", new[] { id }), ("LockId", lockId)),
                async (reader, _) =>
                {
                    var locked = await reader.ReadSingleOrDefaultAsync<Guid?>().ConfigureAwait(false);
                    var affected = await reader.ReadSingleOrDefaultAsync<int>().ConfigureAwait(false);
                    return (Locked: locked, Affected: affected);
                }, ct).ConfigureAwait(false);
            // 写入必须对应此次锁定的唯一消息。结果不一致时在提交前回滚。
            if (result.Affected != 0)
                EnsureSingleRow(result.Locked == id ? result.Affected : 0, id, lockId);
            return result.Affected;
        }, token);

    // 先取得行锁，再在下一条语句读取数据库时间，避免锁等待前的时间戳复活已过期租约。
    private Task<int> UpdateDistributedAsync(SqlStatement statement, Guid[] ids, Guid lockId,
        Dictionary<string, object?> parameters, CancellationToken token) =>
        transaction.ExecuteAsync<int>(async ct =>
        {
            parameters["Ids"] = ids;
            parameters["LockId"] = lockId;
            var held = await queryExecutor.QueryAsync<Guid>(DistributedOutboxSql.LockHeld, parameters, ct);
            if (held.Count == 0) return 0;
            parameters["Ids"] = held.ToArray();
            return await commandExecutor.ExecuteAsync(statement, parameters, ct);
        }, token);
}

/// <summary>分布式库传统 Outbox 的 Host 专用语句。每次重领都更换令牌并递增 Attempts。</summary>
internal static class DistributedOutboxSql
{
    private const string Due = """
        ProcessedAtUtc IS NULL AND DeadLetteredAtUtc IS NULL
        AND (NextAttemptAtUtc IS NULL OR NextAttemptAtUtc <= UTC_TIMESTAMP(6))
        AND (LockedUntilUtc IS NULL OR LockedUntilUtc <= UTC_TIMESTAMP(6))
        """;

    private const string Held = """
        Id IN @Ids AND LockId = @LockId
        AND ProcessedAtUtc IS NULL AND DeadLetteredAtUtc IS NULL
        AND LockedUntilUtc > UTC_TIMESTAMP(6)
        """;

    internal static readonly SqlStatement Candidates = new("outbox.distributed.candidates",
        $"""
        SELECT Id FROM fn_outbox_message WHERE {Due}
        ORDER BY OccurredAtUtc, Id LIMIT @Limit
        """, SqlDataScope.HostOnly);

    internal static readonly SqlStatement LockCandidate = new("outbox.distributed.lock_candidate",
        $"SELECT Id FROM fn_outbox_message WHERE Id = @Id AND {Due} FOR UPDATE NOWAIT", SqlDataScope.HostOnly);

    internal static readonly SqlStatement Claim = new("outbox.distributed.claim",
        $"""
        UPDATE fn_outbox_message SET LockId = @LockId, Attempts = Attempts + 1,
            LockedUntilUtc = TIMESTAMPADD(MICROSECOND, @LeaseMicros, UTC_TIMESTAMP(6))
        WHERE Id IN @Ids AND {Due}
        """, SqlDataScope.HostOnly);

    internal static readonly SqlStatement ReadClaim = new("outbox.distributed.read_claim",
        $"""
        SELECT Id, LockId, MessageType, SchemaVersion, ContentType, TenantId, TraceId, Payload, Attempts, OccurredAtUtc
        FROM fn_outbox_message WHERE {Held} ORDER BY OccurredAtUtc, Id
        """, SqlDataScope.HostOnly);

    internal static readonly SqlStatement LockHeld = new("outbox.distributed.lock_held",
        $"SELECT Id FROM fn_outbox_message WHERE {Held} ORDER BY Id FOR UPDATE", SqlDataScope.HostOnly);

    internal static readonly SqlStatement Renew = new("outbox.distributed.renew",
        $"""
        UPDATE fn_outbox_message SET LockedUntilUtc = GREATEST(LockedUntilUtc,
            TIMESTAMPADD(MICROSECOND, @LeaseMicros, UTC_TIMESTAMP(6))) WHERE {Held}
        """, SqlDataScope.HostOnly);

    // 加锁、更新和行数读取同批发出，UPDATE 在取得行锁后使用自己的数据库时间。
    internal static readonly SqlStatement Complete = new("outbox.distributed.complete",
        $"""
        SELECT Id FROM fn_outbox_message WHERE {Held} FOR UPDATE;
        UPDATE fn_outbox_message SET ProcessedAtUtc = UTC_TIMESTAMP(6), NextAttemptAtUtc = NULL,
            LockId = NULL, LockedUntilUtc = NULL, Error = NULL, DeadLetterReasonCode = NULL WHERE {Held};
        SELECT ROW_COUNT();
        """, SqlDataScope.HostOnly);

    internal static readonly SqlStatement Fail = new("outbox.distributed.fail",
        $"""
        UPDATE fn_outbox_message SET NextAttemptAtUtc = @NextAttemptAt, Error = @Error,
            LockId = NULL, LockedUntilUtc = NULL WHERE {Held}
        """, SqlDataScope.HostOnly);

    internal static readonly SqlStatement DeadLetter = new("outbox.distributed.dead_letter",
        $"""
        UPDATE fn_outbox_message SET DeadLetteredAtUtc = UTC_TIMESTAMP(6), DeadLetterReasonCode = @DeadLetterReasonCode,
            Error = @Error, NextAttemptAtUtc = NULL, LockId = NULL, LockedUntilUtc = NULL WHERE {Held}
        """, SqlDataScope.HostOnly);
}
