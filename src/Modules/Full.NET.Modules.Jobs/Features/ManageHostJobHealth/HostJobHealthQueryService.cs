using Full.NET.Abstractions.Results;
using Full.NET.Abstractions.Time;
using Full.NET.Data.Abstractions;
using Full.NET.Modules.Jobs.Contracts;
using Full.NET.Modules.Jobs.Execution;
using Full.NET.Modules.Jobs.Persistence;
using Microsoft.Extensions.Options;

namespace Full.NET.Modules.Jobs.Features.ManageHostJobHealth;

/// <summary>聚合 Handler 注册表、积压快照与 Worker 心跳，支持管理端观测和调度控制。</summary>
internal sealed class HostJobHealthQueryService(
    IQueryExecutor queryExecutor,
    JobHandlerKindRegistry handlerKindRegistry,
    JobsBacklogReader backlogReader,
    ICommandExecutor commands,
    Full.NET.Abstractions.Messaging.ICommandTransaction transaction,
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
        var control = await queryExecutor.QuerySingleOrDefaultAsync<JobControlRow>(
            JobControlSql.Current, JobsSqlParameters.Create(), cancellationToken).ConfigureAwait(false);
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
                    .ToArray(),
                control is null ? null : new HostJobControlResponse(control.DispatchMode, control.Version)));
    }

    /// <summary>只更新全局开关，不覆盖任何任务或计划本身的启停状态。</summary>
    internal Task<Result<HostJobControlResponse>> ChangeAsync(
        Guid actorId, ChangeHostJobControlRequest request, CancellationToken token) =>
        transaction.ExecuteResultAsync<HostJobControlResponse>(async ct =>
        {
            if (request.DispatchMode is not ("running" or "paused" or "stopped") || request.Version < 1)
                return Result<HostJobControlResponse>.Failure(new Error(JobsErrorCodes.ControlInvalid,
                    "Invalid dispatch mode or version.", ErrorType.Validation));
            var changed = await commands.ExecuteAsync(JobControlSql.Change, JobsSqlParameters.Create(
                ("ActorId", actorId), ("Mode", request.DispatchMode), ("Now", clock.UtcNow), ("Version", request.Version)), ct)
                .ConfigureAwait(false);
            return changed == 1
                ? Result<HostJobControlResponse>.Success(new(request.DispatchMode, request.Version + 1))
                : Result<HostJobControlResponse>.Failure(new Error(JobsErrorCodes.ControlConflict,
                    "Dispatch mode has changed.", ErrorType.Conflict));
        }, token);
}

internal sealed class JobWorkerInstanceRecord
{
    public Guid InstanceId { get; set; }

    public string HostProfile { get; set; } = string.Empty;

    public DateTimeOffset StartedAtUtc { get; set; }

    public DateTimeOffset LastHeartbeatAtUtc { get; set; }

    public string? WorkerVersion { get; set; }
}
