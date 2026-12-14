using Full.NET.Abstractions.Results;
using Full.NET.Abstractions.Time;
using Full.NET.Data.Abstractions;
using Full.NET.Modules.Jobs.Contracts;
using Full.NET.Modules.Jobs.Execution;
using Full.NET.Modules.Jobs.Persistence;
using Microsoft.Extensions.Options;

namespace Full.NET.Modules.Jobs.Features.ManageHostJobHealth;

/// <summary>聚合 Handler 注册表、积压快照与 Worker 心跳，供管理端只读观测。</summary>
internal sealed class HostJobHealthQueryService(
    IQueryExecutor queryExecutor,
    JobHandlerKindRegistry handlerKindRegistry,
    JobsBacklogReader backlogReader,
    IClock clock,
    IOptions<JobsWorkerOptions> workerOptions)
{
    /// <summary>读取本地执行器目录、Host 积压和最近 24 小时内有心跳的 Worker。</summary>
    /// <param name="cancellationToken">查询取消令牌。</param>
    /// <returns>管理端观测快照；无近期心跳时 Worker 列表为空。</returns>
    /// <remarks>积压与心跳分别读取，不保证来自同一事务快照；心跳超过本进程配置轮询间隔的两倍即标记为过期。</remarks>
    public async Task<Result<HostJobHealthResponse>> GetAsync(
        CancellationToken cancellationToken = default)
    {
        var now = clock.UtcNow.ToUniversalTime();
        var backlog = await backlogReader.ReadAsync(now, cancellationToken)
            .ConfigureAwait(false);
        var workers = await queryExecutor
            .QueryAsync<JobWorkerInstanceRecord>(
                JobSql.ListWorkerInstances,
                JobsSqlParameters.Create(("RecentSinceUtc", now.AddHours(-24))),
                cancellationToken: cancellationToken)
            .ConfigureAwait(false);
        var staleThreshold = TimeSpan.FromMilliseconds(
            workerOptions.Value.PollMilliseconds * 2);
        return Result<HostJobHealthResponse>.Success(
            new HostJobHealthResponse(
                handlerKindRegistry.RegisteredHandlerKinds,
                new HostJobHealthBacklogSnapshot(
                    backlog.PendingCount,
                    backlog.OldestClaimableCreatedAtUtc,
                    backlog.DueRetryCount,
                    backlog.OldestDueRetryAtUtc),
                workers
                    .Select(worker => new HostJobWorkerInstanceResponse(
                        worker.InstanceId,
                        worker.HostProfile,
                        worker.StartedAtUtc,
                        worker.LastHeartbeatAtUtc,
                        worker.WorkerVersion,
                        now - worker.LastHeartbeatAtUtc > staleThreshold))
                    .ToArray()));
    }
}

internal sealed class JobWorkerInstanceRecord
{
    public Guid InstanceId { get; set; }

    public string HostProfile { get; set; } = string.Empty;

    public DateTimeOffset StartedAtUtc { get; set; }

    public DateTimeOffset LastHeartbeatAtUtc { get; set; }

    public string? WorkerVersion { get; set; }
}
