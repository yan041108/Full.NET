using System.Text.Json;
using Full.NET.Abstractions.Ids;
using Full.NET.Abstractions.Results;
using Full.NET.Abstractions.Observability;
using Full.NET.Abstractions.Messaging;
using Full.NET.Abstractions.Time;
using Full.NET.Data.Abstractions;
using Full.NET.Modules.Jobs.Contracts;
using Full.NET.Modules.Jobs.Persistence;
using Full.NET.Modules.Jobs.Serialization;

namespace Full.NET.Modules.Jobs.Execution;

/// <summary>提交时锁定定义版本并预分配执行标识。即使历史记录被清理，也无需回溯前驱来推算顺序。</summary>
internal sealed record JobChainStep(Guid DefinitionId, Guid ExecutionId, int Version);

/// <summary>不可扩展的单次串行计划。每步只允许排入紧邻的下一步，不递归调用处理器。</summary>
internal sealed record JobChain(JobChainStep[] Steps, int Index, bool Stopped = false)
{
    internal const int MaxLength = 10;

    /// <summary>计划只保存选中的定义 ID，不提前固定未来某次执行的版本或执行标识。</summary>
    internal static string? StoreSuccessors(Guid[]? ids) => ids is { Length: > 0 }
        ? JsonSerializer.Serialize(ids, JobsJsonSerializerContext.Default.GuidArray) : null;

    internal static Guid[]? ReadSuccessors(string? json) => json is null ? null :
        JsonSerializer.Deserialize(json, JobsJsonSerializerContext.Default.GuidArray)
            ?? throw new InvalidDataException("Missing job successors.");

    /// <summary>只读取当前 Host 的定义。按提交顺序重排批量查询结果，避免依赖数据库返回顺序。</summary>
    internal static async Task<Result<JobDefinitionRecord[]>> LoadAsync(
        IQueryExecutor query, Guid first, Guid[]? successors, CancellationToken token)
    {
        if (successors is not { Length: > 0 and < MaxLength } || first == Guid.Empty
            || successors.Contains(Guid.Empty) || successors.Contains(first)
            || successors.Distinct().Count() != successors.Length)
        {
            return Result<JobDefinitionRecord[]>.Failure(new Error(JobsErrorCodes.DefinitionValidationFailed,
                "A job chain requires 2 to 10 distinct jobs.", ErrorType.Validation));
        }

        Guid[] ids = [first, .. successors];
        var rows = await query.QueryAsync<JobDefinitionRecord>(
            JobSql.FindDefinitionsByIds, JobsSqlParameters.Create(("Ids", ids)), token).ConfigureAwait(false);
        var definitions = rows.ToDictionary(row => row.Id);
        if (ids.Any(id => !definitions.ContainsKey(id)))
            return Result<JobDefinitionRecord[]>.Failure(new Error(JobsErrorCodes.DefinitionNotFound,
                "A job in the chain was not found.", ErrorType.NotFound));
        if (definitions.Values.Any(row => !row.IsEnabled))
            return Result<JobDefinitionRecord[]>.Failure(new Error(JobsErrorCodes.DefinitionDisabled,
                "A job in the chain is disabled.", ErrorType.Validation));
        return Result<JobDefinitionRecord[]>.Success(ids.Select(id => definitions[id]).ToArray());
    }

    internal static JobChain Create(JobDefinitionRecord[] definitions, IIdGenerator ids) =>
        new(definitions.Select(row => new JobChainStep(row.Id, ids.NewId(), row.Version)).ToArray(), 0);

    internal string Serialize() => JsonSerializer.Serialize(this, JobsJsonSerializerContext.Default.JobChain);

    /// <summary>租约条件更新是唯一推进门。成功落账与后继入队必须同一作用域、同一事务提交。</summary>
    internal Task<int> AdvanceAsync(
        ICommandTransaction transaction, ICommandExecutor commands, IClock clock,
        JobExecutionRecord current, Func<CancellationToken, Task<int>> complete, CancellationToken cancellationToken) =>
        transaction.ExecuteAsync(async token =>
        {
            var completed = await complete(token).ConfigureAwait(false);
            if (completed == 0) return 0;
            var next = Steps[Index + 1];
            var inserted = await commands.ExecuteAsync(JobSql.InsertSuccessor, JobsSqlParameters.Create(
                ("Id", next.ExecutionId), ("JobDefinitionId", next.DefinitionId), ("Version", next.Version),
                ("JobScheduleId", current.JobScheduleId), ("ScheduledForUtc", current.ScheduledForUtc),
                ("Status", JobExecutionStatuses.Pending), ("TriggerKind", JobTriggerKinds.Dependency),
                ("CreatedAtUtc", clock.UtcNow), ("CorrelationJson", LogCorrelationContext.Capture().ToJson()),
                ("ChainJson", (this with { Index = Index + 1 }).Serialize())), token).ConfigureAwait(false);
            if (inserted == 0)
            {
                var stopped = await commands.ExecuteAsync(JobSql.StopChain, JobsSqlParameters.Create(
                    ("Id", Steps[Index].ExecutionId), ("SucceededStatus", JobExecutionStatuses.Succeeded),
                    ("ChainJson", (this with { Stopped = true }).Serialize())), token).ConfigureAwait(false);
                if (stopped != 1) throw new InvalidOperationException("Could not record the stopped job chain.");
                if (current.JobScheduleId is { } scheduleId)
                {
                    await commands.ExecuteAsync(JobSql.IncrementScheduleErrorCount,
                        JobsSqlParameters.Create(("Id", scheduleId)), token).ConfigureAwait(false);
                }
            }
            return completed;
        }, cancellationToken);

    internal static JobChain? Read(JobExecutionRecord row)
    {
        if (row.ChainJson is null) return null;
        var plan = JsonSerializer.Deserialize(row.ChainJson, JobsJsonSerializerContext.Default.JobChain);
        if (plan?.Steps is not { Length: >= 2 and <= MaxLength } steps
            || (uint)plan.Index >= steps.Length
            || steps.Any(step => step is null || step.DefinitionId == Guid.Empty || step.ExecutionId == Guid.Empty)
            || steps[plan.Index].ExecutionId != row.Id || steps[plan.Index].DefinitionId != row.JobDefinitionId
            || steps.Select(step => step.ExecutionId).Distinct().Count() != steps.Length
            || steps.Select(step => step.DefinitionId).Distinct().Count() != steps.Length)
        {
            throw new InvalidDataException("Invalid job chain snapshot.");
        }
        return plan;
    }
}
