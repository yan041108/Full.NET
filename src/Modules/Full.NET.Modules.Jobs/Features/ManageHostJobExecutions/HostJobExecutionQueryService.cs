using Full.NET.Abstractions.Messaging;
using Full.NET.Abstractions.Results;
using Full.NET.Data.Abstractions;
using Full.NET.Modules.Jobs.Contracts;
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
    IOptions<DatabaseOptions> databaseOptions)
{
    public async Task<Result<HostJobExecutionResponse>> GetByIdAsync(
        Guid executionId,
        CancellationToken cancellationToken = default)
    {
        var record = await queryExecutor.QuerySingleOrDefaultAsync<JobExecutionRecord>(
                JobSql.FindExecutionById,
                JobsSqlParameters.Create(("Id", executionId)),
                cancellationToken)
            .ConfigureAwait(false);
        return record is null
            ? Result<HostJobExecutionResponse>.Failure(new Error(
                JobsErrorCodes.ExecutionNotFound,
                "The job execution was not found.",
                ErrorType.NotFound))
            : Result<HostJobExecutionResponse>.Success(MapExecution(record));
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
        var offset = (page - 1) * pageSize;
        var listParameters = JobsSqlParameters.Create(
            ("JobDefinitionId", jobDefinitionId),
            ("JobScheduleId", jobScheduleId),
            ("Status", string.IsNullOrWhiteSpace(status) ? null : status.Trim()),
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
        var cutoff = DateTimeOffset.UtcNow;
        var statement = databaseOptions.Value.Provider is DatabaseProvider.MySql or DatabaseProvider.PostgreSql or DatabaseProvider.Oracle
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

    internal static HostJobExecutionResponse MapExecution(JobExecutionRecord record) =>
        new(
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
            record.CreatedAtUtc);

    private SqlStatement ResolveListStatement() =>
        databaseOptions.Value.Provider switch
        {
            DatabaseProvider.SqlServer => JobSql.ListExecutionsSqlServer,
            DatabaseProvider.MySql or DatabaseProvider.PostgreSql or DatabaseProvider.Oracle => JobSql.ListExecutionsMySql,
            _ => throw new InvalidOperationException(
                $"Unsupported database provider '{databaseOptions.Value.Provider}'.")
        };
}
