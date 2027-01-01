using Full.NET.Data.Abstractions;
using Full.NET.Data.Dapper;
using Full.NET.Modules.Auditing.Persistence;

namespace Full.NET.Modules.Auditing.Retention;

/// <summary>在短事务内按主键领取两库的过期行，复核过期条件并绕开已锁候选。</summary>
internal static class AuditingRetentionClaims
{
    internal static async Task<Guid[]> LockAsync(
        DatabaseProvider provider, IQueryExecutor query, SqlStatement candidates, SqlStatement lockCandidate,
        DateTimeOffset cutoffUtc, int batchSize, CancellationToken token)
    {
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(batchSize);
        // 多取一批候选以避开队首锁竞争，每个短事务最多探测 4,000 行。
        var ids = await query.QueryAsync<Guid>(candidates,
            AuditingSqlParameters.Create(("CutoffUtc", cutoffUtc), ("Limit", Math.Clamp((long)batchSize * 2, 16, 4000))),
            token).ConfigureAwait(false);
        var claimed = new List<Guid>();
        foreach (var id in ids)
        {
            var locked = await DistributedQueueLocks.TryLockAsync(provider, query, lockCandidate,
                AuditingSqlParameters.Create(("Id", id), ("CutoffUtc", cutoffUtc)), token).ConfigureAwait(false);
            if (locked == id) claimed.Add(id);
            if (claimed.Count == batchSize) break;
        }
        return claimed.ToArray();
    }
}
