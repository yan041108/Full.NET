using Full.NET.Abstractions.Messaging;
using Full.NET.Abstractions.Results;
using Full.NET.Abstractions.Time;
using Full.NET.Data.Abstractions;
using Full.NET.Modules.Jobs.Contracts;
using Full.NET.Modules.Jobs.Execution;
using Full.NET.Modules.Jobs.Persistence;
using Microsoft.Extensions.Options;

namespace Full.NET.Modules.Jobs.Features.ManageHostJobExecutions;

/// <summary>
/// Host 任务执行记录分页查询、按 Id 查找与终态记录清空服务。
/// 列表响应聚合执行耗时（FinishedAtUtc - StartedAtUtc）、状态（Pending/Running/Succeeded/Failed）、
/// 错误消息（ErrorMessage 截断避免前端溢出，ErrorMessage > 2000 字符时由映射层省略尾部）；
/// 清空操作仅删除指定定义下的 succeeded/failed/cancelled 终态记录，保留 pending/running/cancelling 以避免丢失运行证据。
/// </summary>
internal sealed class HostJobExecutionQueryService(
    IQueryExecutor queryExecutor,
    ICommandExecutor commandExecutor,
    ICommandTransaction transaction,
    IClock clock,
    IOptions<DatabaseOptions> databaseOptions)
{
    public Task<Result<HostJobExecutionResponse>> GetByIdAsync(
        Guid executionId,
        CancellationToken cancellationToken = default) =>
        GetByIdAsync(executionId, includeChain: false, cancellationToken);

    public async Task<Result<HostJobExecutionResponse>> GetByIdAsync(
        Guid executionId,
        bool includeChain,
        CancellationToken cancellationToken = default)
    {
        var record = await queryExecutor.QuerySingleOrDefaultAsync<JobExecutionRecord>(
                JobSql.FindExecutionById,
                JobsSqlParameters.Create(("Id", executionId)),
                cancellationToken)
            .ConfigureAwait(false);
        if (record is null) return NotFound();
        if (!includeChain || JobChain.Read(record) is not { } chain)
        {
            return Result<HostJobExecutionResponse>.Success(includeChain
                ? MapExecution(record) with { Attempts = JobRunOptions.Attempts(record) } : MapExecution(record));
        }

        // 只使用服务端快照中的标识，最多批量读取十条。两次读取之间可能发生推进或清理，
        // 当前步也采用第二次查询的结果，避免同时显示“运行中”和已开始的后继。
        var rows = await queryExecutor.QueryAsync<JobExecutionRecord>(
            JobSql.FindChainExecutions,
            JobsSqlParameters.Create(("Ids", chain.Steps.Select(step => step.ExecutionId).ToArray())),
            cancellationToken).ConfigureAwait(false);
        var byId = rows.ToDictionary(row => row.Id);
        if (!byId.TryGetValue(executionId, out var current)) return NotFound();

        var progress = new HostJobChainStepResponse[chain.Steps.Length];
        var missingStatus = "unavailable";
        for (var index = 0; index < chain.Steps.Length; index++)
        {
            var step = chain.Steps[index];
            if (!byId.TryGetValue(step.ExecutionId, out var row))
            {
                progress[index] = new(step.DefinitionId, null, missingStatus, null);
                continue;
            }
            var member = JobChain.Read(row);
            if (member is null || member.Index != index || !chain.Steps.SequenceEqual(member.Steps)
                || row.JobScheduleId != record.JobScheduleId || row.ScheduledForUtc != record.ScheduledForUtc)
            {
                throw new InvalidDataException("Inconsistent job chain snapshot.");
            }
            progress[index] = new(step.DefinitionId, row.Id, row.Status, row.AttemptCount);
            // 仅在前序仍在运行或明确中止时推断后续。已派发但查不到的记录可能已清理。
            missingStatus = row.Status switch
            {
                JobExecutionStatuses.Pending or JobExecutionStatuses.Running or JobExecutionStatuses.Cancelling => "waiting",
                JobExecutionStatuses.Failed or JobExecutionStatuses.Cancelled => "skipped",
                JobExecutionStatuses.Succeeded when member.Stopped => "skipped",
                _ => "unavailable",
            };
        }
        return Result<HostJobExecutionResponse>.Success(MapExecution(current) with
        {
            ChainSteps = progress,
            Attempts = JobRunOptions.Attempts(current),
            RestartExecutionId = byId.Values.Select(row => row.RestartExecutionId).FirstOrDefault(id => id.HasValue),
        });

        static Result<HostJobExecutionResponse> NotFound() =>
            Result<HostJobExecutionResponse>.Failure(new Error(
                JobsErrorCodes.ExecutionNotFound, "The job execution was not found.", ErrorType.NotFound));
    }

    public async Task<Result<PagedResult<HostJobExecutionResponse>>> ListAsync(
        int page,
        int pageSize,
        Guid? jobDefinitionId,
        Guid? jobScheduleId,
        string? status,
        DateTimeOffset? fromUtc,
        DateTimeOffset? toUtc,
        CancellationToken cancellationToken = default)
    {
        page = Math.Max(page, 1);
        pageSize = Math.Clamp(pageSize, 1, 100);
        var offset = ((long)page - 1) * pageSize;
        // 队列细分仅用于查询，不增加执行状态。列表和总数必须用同一时刻判断重试是否到期。
        var filter = status?.Trim();
        var queue = filter switch
        {
            "queued" => 1,
            "retry_waiting" => 2,
            "retry_due" => 3,
            _ => 0,
        };
        var listParameters = JobsSqlParameters.Create(
            ("JobDefinitionId", jobDefinitionId),
            ("JobScheduleId", jobScheduleId),
            ("Status", queue != 0 ? JobExecutionStatuses.Pending : string.IsNullOrEmpty(filter) ? null : filter),
            ("QueueState", queue),
            ("ObservedAtUtc", clock.UtcNow.ToUniversalTime()),
            ("FromUtc", fromUtc),
            ("ToUtc", toUtc),
            ("Offset", offset),
            ("PageSize", pageSize));
        var total = await queryExecutor.QuerySingleOrDefaultAsync<long>(
                JobSql.CountExecutions,
                listParameters,
                cancellationToken)
            .ConfigureAwait(false);
        var rows = await queryExecutor.QueryAsync<JobExecutionRecord>(
                ResolveListStatement(),
                listParameters,
                cancellationToken)
            .ConfigureAwait(false);
        return Result<PagedResult<HostJobExecutionResponse>>.Success(
            new PagedResult<HostJobExecutionResponse>(
                rows.Select(MapExecution).ToArray(),
                page,
                pageSize,
                total));
    }

    /// <summary>
    /// 清空指定作业定义下的终态执行记录（succeeded/failed/cancelled），对应 Admin.NET ClearJobTriggerRecord。
    /// 保留 pending/running/cancelling 记录以避免丢失正在运行的任务证据。
    /// </summary>
    public async Task<Result<bool>> ClearAsync(
        Guid jobDefinitionId, CancellationToken cancellationToken = default)
    {
        var cutoff = clock.UtcNow.ToUniversalTime();
        var statement = databaseOptions.Value.Provider is DatabaseProvider.MySql or DatabaseProvider.PostgreSql or DatabaseProvider.Oracle or DatabaseProvider.TiDb or DatabaseProvider.OceanBase
            ? JobSql.ClearExecutionsByDefinitionMySql : JobSql.ClearExecutionsByDefinition;
        var parameters = JobsSqlParameters.Create(("JobDefinitionId", jobDefinitionId), ("CutoffUtc", cutoff));
        // 每批独立提交，清理故障可重试；清理开始后的新执行不进入本次历史集合。
        while (true)
        {
            cancellationToken.ThrowIfCancellationRequested();
            var deleted = await transaction.ExecuteAsync(
                token => commandExecutor.ExecuteAsync(statement, parameters, token), cancellationToken).ConfigureAwait(false);
            if (deleted < 500) return Result<bool>.Success(true);
        }
    }

    internal static HostJobExecutionResponse MapExecution(JobExecutionRecord record)
    {
        var chain = JobChain.Read(record);
        return new(
            record.Id,
            record.JobDefinitionId,
            record.JobScheduleId,
            record.Status,
            record.TriggerKind,
            record.ScheduledForUtc,
            record.ErrorMessage,
            record.StartedAtUtc,
            record.FinishedAtUtc,
            record.NextAttemptAtUtc,
            record.AttemptCount,
            record.CreatedAtUtc,
            chain?.Steps[0].ExecutionId,
            chain?.Index + 1,
            chain?.Steps.Length,
            chain is { Index: > 0 } ? chain.Steps[chain.Index - 1].ExecutionId : null,
            chain is { Stopped: false } && chain.Index + 1 < chain.Steps.Length
                && record.Status == JobExecutionStatuses.Succeeded ? chain.Steps[chain.Index + 1].ExecutionId : null,
            RestartExecutionId: record.RestartExecutionId);
    }

    private SqlStatement ResolveListStatement() =>
        databaseOptions.Value.Provider switch
        {
            DatabaseProvider.SqlServer => JobSql.ListExecutionsSqlServer,
            DatabaseProvider.MySql or DatabaseProvider.PostgreSql or DatabaseProvider.Oracle or DatabaseProvider.TiDb or DatabaseProvider.OceanBase => JobSql.ListExecutionsMySql,
            _ => throw new InvalidOperationException(
                $"Unsupported database provider '{databaseOptions.Value.Provider}'.")
        };
}
