using Full.NET.Abstractions.Messaging;
using Full.NET.Abstractions.Time;
using Full.NET.Data.Abstractions;
using Full.NET.Modules.Jobs.Persistence;
using Microsoft.Extensions.Options;

namespace Full.NET.Modules.Jobs.Execution;

/// <summary>每轮只取一批主键，删除时再次核对终态与截止时间，允许多个 Worker 重复选中同一批。</summary>
internal sealed class JobHistoryCleaner(
    IQueryExecutor query, ICommandExecutor commands, ICommandTransaction transaction,
    IOptions<DatabaseOptions> database, IClock clock)
{
    private const string Terminal = " FROM fn_jobs_execution WHERE TenantId IS NULL AND FinishedAtUtc < @CutoffUtc"
        + " AND Status IN ('succeeded', 'failed', 'cancelled')";
    private const string Receipts = " FROM fn_jobs_trigger_receipt WHERE CreatedAtUtc < @CutoffUtc";
    private static readonly SqlStatement HistorySqlServer = new("jobs.expired_history.sql_server",
        "SELECT TOP (@BatchSize) Id" + Terminal + " ORDER BY FinishedAtUtc, Id", SqlDataScope.HostOnly);
    private static readonly SqlStatement History = new("jobs.expired_history",
        "SELECT Id" + Terminal + " ORDER BY FinishedAtUtc, Id LIMIT @BatchSize", SqlDataScope.HostOnly);
    private static readonly SqlStatement RemoveHistory = new("jobs.remove_expired_history",
        "DELETE" + Terminal + " AND Id IN @Ids", SqlDataScope.HostOnly);
    private static readonly SqlStatement ReceiptSqlServer = new("jobs.expired_receipts.sql_server",
        "SELECT TOP (@BatchSize) Id" + Receipts + " ORDER BY CreatedAtUtc, Id", SqlDataScope.HostOnly);
    private static readonly SqlStatement Receipt = new("jobs.expired_receipts",
        "SELECT Id" + Receipts + " ORDER BY CreatedAtUtc, Id LIMIT @BatchSize", SqlDataScope.HostOnly);
    private static readonly SqlStatement RemoveReceipt = new("jobs.remove_expired_receipts",
        "DELETE" + Receipts + " AND Id IN @Ids", SqlDataScope.HostOnly);

    /// <summary>回执独立保留至少一天，手动清空执行历史不会立即解除防重。</summary>
    internal async Task<int> CleanAsync(int days, CancellationToken token)
    {
        var now = clock.UtcNow;
        var sqlServer = database.Value.Provider == DatabaseProvider.SqlServer;
        await RemoveAsync(sqlServer ? ReceiptSqlServer : Receipt, RemoveReceipt, now.AddDays(-1), token)
            .ConfigureAwait(false);
        if (days is < 1 or > 3650) return 0;
        return await RemoveAsync(sqlServer ? HistorySqlServer : History, RemoveHistory, now.AddDays(-days), token)
            .ConfigureAwait(false);
    }

    private async Task<int> RemoveAsync(SqlStatement find, SqlStatement remove, DateTimeOffset cutoff, CancellationToken token)
    {
        var ids = await query.QueryAsync<Guid>(find,
            JobsSqlParameters.Create(("BatchSize", 500), ("CutoffUtc", cutoff)), token).ConfigureAwait(false);
        if (ids.Count == 0) return 0;
        return await transaction.ExecuteAsync(ct => commands.ExecuteAsync(remove,
            JobsSqlParameters.Create(("Ids", ids.ToArray()), ("CutoffUtc", cutoff)), ct), token).ConfigureAwait(false);
    }
}
