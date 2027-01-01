using Full.NET.Abstractions.Messaging;
using Full.NET.Abstractions.Time;
using Full.NET.Data.Abstractions;
using Full.NET.Data.Dapper;
using Full.NET.Modules.Identity.Persistence;
using Microsoft.Extensions.Options;

namespace Full.NET.Modules.Identity.Retention;

internal sealed record AuthenticationEventRetentionResult(int Deleted, int Batches)
{
    public static AuthenticationEventRetentionResult Empty { get; } = new(0, 0);
}

/// <summary>每轮有界批量删除过期认证审计；调用者必须设置可信 Host 上下文。</summary>
internal sealed class AuthenticationEventRetentionRunner(
    IQueryExecutor queryExecutor,
    ICommandExecutor commandExecutor,
    ICommandTransaction transaction,
    IClock clock,
    IOptions<DatabaseOptions> databaseOptions,
    IOptionsMonitor<AuthenticationEventRetentionOptions> liveOptions)
{
    public async Task<AuthenticationEventRetentionResult> RunOnceAsync(
        AuthenticationEventRetentionOptions options,
        CancellationToken cancellationToken)
    {
        if (!options.Enabled)
        {
            return AuthenticationEventRetentionResult.Empty;
        }

        var cutoff = clock.UtcNow.AddDays(-options.RetentionDays);
        var deleted = 0;
        var batches = 0;
        while (batches < options.MaxBatchesPerRun && liveOptions.CurrentValue.Enabled)
        {
            var rows = await DeleteBatchAsync(cutoff, options.BatchSize, cancellationToken)
                .ConfigureAwait(false);
            if (rows < 0 || rows > options.BatchSize)
            {
                throw new InvalidOperationException("Authentication event retention exceeded its batch boundary.");
            }

            deleted += rows;
            batches++;
            if (rows < options.BatchSize)
            {
                break;
            }
        }

        return new AuthenticationEventRetentionResult(deleted, batches);
    }

    private Task<int> DeleteBatchAsync(DateTimeOffset cutoff, int batchSize,
        CancellationToken cancellationToken) => databaseOptions.Value.Provider switch
    {
        DatabaseProvider.SqlServer => commandExecutor.ExecuteAsync(
            AuthenticationEventRetentionSql.DeleteSqlServer,
            IdentitySqlParameters.Create(("CutoffUtc", cutoff), ("BatchSize", batchSize)),
            cancellationToken),
        DatabaseProvider.MySql or DatabaseProvider.PostgreSql or DatabaseProvider.Oracle => transaction.ExecuteAsync(async token =>
        {
            var ids = await queryExecutor.QueryAsync<Guid>(
                    AuthenticationEventRetentionSql.SelectIdsMySql,
                    IdentitySqlParameters.Create(("CutoffUtc", cutoff), ("BatchSize", batchSize)),
                    token)
                .ConfigureAwait(false);
            if (ids.Count == 0)
            {
                return 0;
            }

            var claimed = ids.ToArray();
            var rows = await commandExecutor.ExecuteAsync(
                    AuthenticationEventRetentionSql.DeleteIdsMySql,
                    IdentitySqlParameters.Create(("Ids", claimed)), token)
                .ConfigureAwait(false);
            if (rows != claimed.Length)
            {
                throw new InvalidOperationException(
                    "Authentication event retention did not delete every claimed row.");
            }

            return rows;
        }, cancellationToken),
        DatabaseProvider.TiDb or DatabaseProvider.OceanBase => transaction.ExecuteAsync(
            token => DeleteDistributedBatchAsync(cutoff, batchSize, token), cancellationToken),
        _ => throw new NotSupportedException("Unsupported database provider.")
    };

    private async Task<int> DeleteDistributedBatchAsync(DateTimeOffset cutoff, int batchSize, CancellationToken token)
    {
        // 两库对 SKIP LOCKED 的范围扫描行为不同。多取一批候选以绕开并发占用，单次最多探测 4,000 行。
        var candidates = await queryExecutor.QueryAsync<Guid>(AuthenticationEventRetentionSql.CandidatesDistributed,
            IdentitySqlParameters.Create(("CutoffUtc", cutoff), ("Limit", Math.Clamp((long)batchSize * 2, 16, 4000))),
            token).ConfigureAwait(false);
        var claimed = new List<Guid>();
        foreach (var id in candidates)
        {
            var locked = await DistributedQueueLocks.TryLockAsync(databaseOptions.Value.Provider, queryExecutor,
                AuthenticationEventRetentionSql.LockCandidateDistributed,
                IdentitySqlParameters.Create(("Id", id), ("CutoffUtc", cutoff)), token).ConfigureAwait(false);
            if (locked == id) claimed.Add(id);
            if (claimed.Count == batchSize) break;
        }

        if (claimed.Count == 0) return 0;
        var deleted = await commandExecutor.ExecuteAsync(AuthenticationEventRetentionSql.DeleteIdsDistributed,
            IdentitySqlParameters.Create(("Ids", claimed.ToArray()), ("CutoffUtc", cutoff)), token).ConfigureAwait(false);
        if (deleted != claimed.Count)
            throw new InvalidOperationException("Authentication event retention did not delete every claimed row.");
        return deleted;
    }
}
