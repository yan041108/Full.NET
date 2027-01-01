using Full.NET.Data.Abstractions;
using Full.NET.Modules.Jobs.Contracts;
using Full.NET.Modules.Jobs.Persistence;
using Microsoft.Extensions.Options;

namespace Full.NET.Modules.Jobs.Execution;

/// <summary>通过单次只读聚合查询获取 Host Jobs 积压快照。</summary>
internal sealed class JobsBacklogReader(
    IQueryExecutor queryExecutor,
    IOptions<DatabaseOptions> databaseOptions)
{
    /// <summary>按同一观测时刻计算 Host 待处理记录与到期重试。</summary>
    /// <param name="observedAtUtc">判断任务重试是否到期的 UTC 时刻。</param>
    /// <param name="cancellationToken">查询取消令牌。</param>
    /// <returns>积压快照；没有待处理记录时计数为零，相应的最早时间为空。</returns>
    public async Task<JobsBacklogSnapshot> ReadAsync(
        DateTimeOffset observedAtUtc,
        CancellationToken cancellationToken)
    {
        var parameters = JobsSqlParameters.Create(
            ("ObservedAtUtc", observedAtUtc),
            ("PendingStatus", JobExecutionStatuses.Pending)
        );
        if (databaseOptions.Value.Provider == DatabaseProvider.SqlServer)
        {
            var row = await queryExecutor
                .QuerySingleOrDefaultAsync<JobsBacklogSqlServerRow>(
                    JobSql.ReadBacklogSqlServer,
                    parameters,
                    cancellationToken)
                .ConfigureAwait(false);
            return new JobsBacklogSnapshot(
                row?.PendingCount ?? 0,
                row?.OldestClaimableCreatedAtUtc,
                row?.DueRetryCount ?? 0,
                row?.OldestDueRetryAtUtc);
        }

        if (databaseOptions.Value.Provider is DatabaseProvider.MySql or DatabaseProvider.PostgreSql or DatabaseProvider.Oracle or DatabaseProvider.TiDb or DatabaseProvider.OceanBase)
        {
            var row = await queryExecutor
                .QuerySingleOrDefaultAsync<JobsBacklogMySqlRow>(
                    JobSql.ReadBacklogMySql,
                    parameters,
                    cancellationToken)
                .ConfigureAwait(false);
            return new JobsBacklogSnapshot(
                row?.PendingCount ?? 0,
                AsUtc(row?.OldestClaimableCreatedAtUtc),
                row?.DueRetryCount ?? 0,
                AsUtc(row?.OldestDueRetryAtUtc));
        }

        throw new InvalidOperationException(
            $"Unsupported database provider '{databaseOptions.Value.Provider}'.");
    }

    private static DateTimeOffset? AsUtc(DateTime? value) =>
        value is { } dateTime
            ? new DateTimeOffset(
                DateTime.SpecifyKind(dateTime, DateTimeKind.Utc))
            : null;
}

internal sealed class JobsBacklogSqlServerRow
{
    public long PendingCount { get; init; }

    public DateTimeOffset? OldestClaimableCreatedAtUtc { get; init; }

    public long DueRetryCount { get; init; }

    public DateTimeOffset? OldestDueRetryAtUtc { get; init; }
}

internal sealed class JobsBacklogMySqlRow
{
    public long PendingCount { get; init; }

    public DateTime? OldestClaimableCreatedAtUtc { get; init; }

    public long DueRetryCount { get; init; }

    public DateTime? OldestDueRetryAtUtc { get; init; }
}
