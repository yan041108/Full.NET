using Full.NET.Abstractions.Ids;
using Full.NET.Abstractions.Messaging;
using Full.NET.Abstractions.Results;
using Full.NET.Abstractions.Time;
using Full.NET.Data.Abstractions;
using Full.NET.Modules.Jobs.Contracts;
using Full.NET.Modules.Jobs.Execution;
using Full.NET.Modules.Jobs.Features.ManageHostJobDefinitions;
using Full.NET.Abstractions.Tenancy;
using Full.NET.Modules.Jobs.Middleware;
using Full.NET.Modules.Jobs.Persistence;

namespace Full.NET.Modules.Jobs.Features.ManageHostJobExecutions;

/// <summary>为启用的 Host 作业定义持久化一条手动执行记录，并在提交后尝试调度待执行任务。</summary>
internal sealed class HostJobTriggerService(
    IQueryExecutor queryExecutor,
    Microsoft.Extensions.Options.IOptions<DatabaseOptions> databaseOptions,
    ICommandExecutor commandExecutor,
    ICommandTransaction transaction,
    HostJobExecutionQueryService queries,
    JobExecutionRunner runner,
    IClock clock,
    IIdGenerator idGenerator,
    ICurrentTenant currentTenant,
    ICurrentTenantContextWriter tenantContextWriter)
{
    /// <summary>首步和有序后继共同确定一次手动派发的内容。</summary>
    public Task<Result<HostJobExecutionResponse>> TriggerChainAsync(Guid definitionId,
        TriggerHostJobChainRequest request, Guid actorId, Guid? requestId, CancellationToken token) =>
        SubmitAsync(definitionId, request.SuccessorIds ?? [], actorId, requestId, token);

    /// <summary>同一用户重发同一个请求标识时只回查原记录，不再次启动执行器。</summary>
    public Task<Result<HostJobExecutionResponse>> TriggerAsync(
        Guid definitionId, Guid actorId, Guid? requestId, CancellationToken token) =>
        SubmitAsync(definitionId, null, actorId, requestId, token);

    private Task<Result<HostJobExecutionResponse>> SubmitAsync(
        Guid definitionId, Guid[]? successors, Guid actorId, Guid? requestId, CancellationToken token)
    {
        if (requestId == Guid.Empty || successors is { Length: 0 or >= JobChain.MaxLength })
            return Task.FromResult(Result<HostJobExecutionResponse>.Failure(new Error(JobsErrorCodes.DefinitionValidationFailed,
                "Invalid request ID or job chain.", ErrorType.Validation)));
        var sequence = string.Join(",", new[] { definitionId }.Concat(successors ?? []).Select(id => id.ToString("D")));
        return SubmitOnceAsync(actorId, requestId, sequence, successors is null, async ct =>
        {
            if (successors is null) return await CreatePendingExecutionAsync(definitionId, ct).ConfigureAwait(false);
            var members = await JobChain.LoadAsync(queryExecutor, definitionId, successors, ct).ConfigureAwait(false);
            if (!members.IsSuccess) return Result<Guid>.Failure(members.Error!);
            var chain = JobChain.Create(members.Value!, idGenerator);
            return await InsertAsync(definitionId, chain.Steps[0].ExecutionId, chain.Serialize(), ct).ConfigureAwait(false);
        }, token);
    }

    /// <summary>手动派发指定版本的计划，仅冻结执行策略和后继，不推进计划游标或计数。</summary>
    public Task<Result<HostJobExecutionResponse>> TriggerScheduleAsync(
        Guid scheduleId, int version, Guid actorId, Guid requestId, CancellationToken token)
    {
        if (scheduleId == Guid.Empty || requestId == Guid.Empty || version <= 0)
            return Task.FromResult(Result<HostJobExecutionResponse>.Failure(InvalidSchedule()));
        var sequence = FormattableString.Invariant($"schedule:{scheduleId:D}:{version}");
        return SubmitOnceAsync(actorId, requestId, sequence, false,
            ct => EnqueueScheduleAsync(scheduleId, version, ct), token);
    }

    private async Task<Result<Guid>> EnqueueScheduleAsync(Guid scheduleId, int version, CancellationToken token)
    {
        var row = await queryExecutor.QuerySingleOrDefaultAsync<JobScheduleRecord>(JobSql.FindScheduleById,
            JobsSqlParameters.Create(("Id", scheduleId)), token).ConfigureAwait(false);
        if (row is null) return Result<Guid>.Failure(new Error(JobsErrorCodes.ScheduleNotFound,
            "The job schedule was not found.", ErrorType.NotFound));
        if (row.Version != version) return Result<Guid>.Failure(new Error(JobsErrorCodes.ScheduleConcurrencyConflict,
            "The job schedule changed concurrently.", ErrorType.Conflict));
        var now = clock.UtcNow;
        if (!row.IsEnabled || row.CompletedAtUtc.HasValue || row.StartTime > now || row.EndTime <= now)
            return Result<Guid>.Failure(InvalidSchedule());

        JobChain? chain = null;
        JobDefinitionRecord? first;
        if (row.SuccessorIdsJson is null)
        {
            first = await queryExecutor.QuerySingleOrDefaultAsync<JobDefinitionRecord>(JobSql.FindDefinitionById,
                JobsSqlParameters.Create(("Id", row.JobDefinitionId)), token).ConfigureAwait(false);
            if (first is null) return HostJobDefinitionQueryService.DefinitionNotFound<Guid>();
            if (!first.IsEnabled) return Result<Guid>.Failure(new Error(JobsErrorCodes.DefinitionDisabled,
                "The job definition is disabled.", ErrorType.Validation));
        }
        else
        {
            var members = await JobChain.LoadAsync(queryExecutor, row.JobDefinitionId,
                JobChain.ReadSuccessors(row.SuccessorIdsJson), token).ConfigureAwait(false);
            if (!members.IsSuccess) return Result<Guid>.Failure(members.Error!);
            first = members.Value![0];
            chain = JobChain.Create(members.Value!, idGenerator);
        }
        var policy = JobRunOptions.Policy(row);
        if (!JobRunOptions.ValidPolicy(first, row.Args, policy)) return Result<Guid>.Failure(InvalidSchedule());

        // 手动执行不关联自动计划，避免完成、取消或失败时回写其阈值与计数。
        var id = chain?.Steps[0].ExecutionId ?? idGenerator.NewId();
        await commandExecutor.ExecuteAsync(JobSql.InsertScheduledExecution, JobsSqlParameters.Create(
            ("CorrelationJson", Full.NET.Abstractions.Observability.LogCorrelationContext.Capture().ToJson()),
            ("Id", id), ("JobDefinitionId", row.JobDefinitionId), ("JobScheduleId", (Guid?)null),
            ("TriggerKind", JobTriggerKinds.Manual), ("Status", JobExecutionStatuses.Pending),
            ("ChainJson", chain?.Serialize()), ("RunOptionsJson", JobRunOptions.Snapshot(row, policy)),
            ("ScheduledForUtc", (DateTimeOffset?)null), ("ErrorMessage", (string?)null),
            ("FinishedAtUtc", (DateTimeOffset?)null), ("CreatedAtUtc", now)), token).ConfigureAwait(false);
        return Result<Guid>.Success(id);
    }

    private static Error InvalidSchedule() => new(JobsErrorCodes.ScheduleValidationFailed,
        "A current, enabled schedule within its time window and a request ID are required.", ErrorType.Validation);

    // 所有手动入口共用控制锁和回执。回查优先于状态验证，停调或计划变更后仍可取回已提交结果。
    private Task<Result<HostJobExecutionResponse>> SubmitOnceAsync(Guid actorId, Guid? requestId, string sequence,
        bool processPending, Func<CancellationToken, Task<Result<Guid>>> enqueue, CancellationToken token) =>
        HostJobsHostContextScope.RunAsync(currentTenant, tenantContextWriter, async () =>
        {
            var replay = false;
            var created = await transaction.ExecuteResultAsync<Guid>(async ct =>
            {
                // 以控制行为短事务互斥点，先占锁再读回执，避免两个实例并发首次提交。
                var control = await LockControlAsync(ct).ConfigureAwait(false);
                if (requestId.HasValue)
                {
                    var previous = await queryExecutor.QuerySingleOrDefaultAsync<JobTriggerReceipt>(
                        JobControlSql.Receipt, JobsSqlParameters.Create(("ActorId", actorId), ("RequestId", requestId.Value)), ct)
                        .ConfigureAwait(false);
                    if (previous is not null)
                    {
                        replay = true;
                        return previous.JobSequence == sequence ? Result<Guid>.Success(previous.Id)
                            : Result<Guid>.Failure(new Error(JobsErrorCodes.TriggerConflict,
                                "Request ID already used for a different job sequence.", ErrorType.Conflict));
                    }
                }
                if (control?.DispatchMode is not ("running" or "paused")) return Stopped();
                var pending = await enqueue(ct).ConfigureAwait(false);
                if (pending.IsSuccess && requestId.HasValue)
                    await commandExecutor.ExecuteAsync(JobControlSql.InsertReceipt, JobsSqlParameters.Create(
                        ("Id", pending.Value), ("ActorId", actorId), ("RequestId", requestId.Value),
                        ("JobSequence", sequence), ("Now", clock.UtcNow)), ct).ConfigureAwait(false);
                return pending;
            }, token).ConfigureAwait(false);
            if (!created.IsSuccess) return Result<HostJobExecutionResponse>.Failure(created.Error!);
            if (!replay && processPending)
                await runner.ProcessPendingAsync(cancellationToken: token).ConfigureAwait(false);
            return await queries.GetByIdAsync(created.Value, token).ConfigureAwait(false);
        });

    private Task<JobControlRow?> LockControlAsync(CancellationToken token) =>
        queryExecutor.QuerySingleOrDefaultAsync<JobControlRow>(
            databaseOptions.Value.Provider == DatabaseProvider.SqlServer ? JobControlSql.LockSqlServer : JobControlSql.Lock,
            JobsSqlParameters.Create(), token);

    private static Result<Guid> Stopped() => Result<Guid>.Failure(new Error(
        JobsErrorCodes.DispatchStopped, "Emergency stop is active.", ErrorType.Conflict));

    /// <summary>仅允许按持久化的中止点重跑。占用回执与新执行在同一事务，重复请求读取已提交的结果。</summary>
    public Task<Result<HostJobExecutionResponse>> RestartAsync(Guid executionId, CancellationToken token) =>
        HostJobsHostContextScope.RunAsync(currentTenant, tenantContextWriter, async () =>
        {
            Task<JobExecutionRecord?> ReadAsync(CancellationToken ct) =>
                queryExecutor.QuerySingleOrDefaultAsync<JobExecutionRecord>(JobSql.FindExecutionById,
                    JobsSqlParameters.Create(("Id", executionId)), ct);
            var source = await ReadAsync(token).ConfigureAwait(false);
            if (source is null) return Result<HostJobExecutionResponse>.Failure(new Error(
                JobsErrorCodes.ExecutionNotFound, "Execution not found.", ErrorType.NotFound));
            if (source.RestartExecutionId is { } previous)
                return await queries.GetByIdAsync(previous, token).ConfigureAwait(false);

            var chain = JobChain.Read(source);
            var blocked = source.Status == JobExecutionStatuses.Succeeded && chain is { Stopped: true };
            var start = (chain?.Index ?? 0) + (blocked ? 1 : 0);
            if ((!blocked && source.Status is not (JobExecutionStatuses.Failed or JobExecutionStatuses.Cancelled))
                || (source.Status == JobExecutionStatuses.Failed && source.JobScheduleId.HasValue && source.AttemptCount == 0)
                || start >= (chain?.Steps.Length ?? 1))
                return Result<HostJobExecutionResponse>.Failure(new Error(JobsErrorCodes.ExecutionNotRestartable,
                    "The execution cannot be restarted.", ErrorType.Conflict));

            Guid[] ids = chain is null ? [source.JobDefinitionId] : chain.Steps.Skip(start).Select(step => step.DefinitionId).ToArray();
            var created = await transaction.ExecuteResultAsync<Guid>(async ct =>
            {
                var control = await LockControlAsync(ct).ConfigureAwait(false);
                if (control?.DispatchMode is not ("running" or "paused")) return Stopped();
                JobChain? next = null;
                if (ids.Length > 1)
                {
                    var members = await JobChain.LoadAsync(queryExecutor, ids[0], ids[1..], ct).ConfigureAwait(false);
                    if (!members.IsSuccess) return Result<Guid>.Failure(members.Error!);
                    next = JobChain.Create(members.Value!, idGenerator);
                }
                var id = next?.Steps[0].ExecutionId ?? idGenerator.NewId();
                var reserved = await commandExecutor.ExecuteAsync(JobSql.ReserveRestart,
                    JobsSqlParameters.Create(("Id", source.Id), ("Status", source.Status), ("RestartId", id)), ct)
                    .ConfigureAwait(false);
                if (reserved == 0) return Result<Guid>.Success(Guid.Empty);
                return next is null
                    ? await CreatePendingExecutionAsync(ids[0], ct, id).ConfigureAwait(false)
                    : await InsertAsync(ids[0], id, next.Serialize(), ct).ConfigureAwait(false);
            }, token).ConfigureAwait(false);
            if (!created.IsSuccess) return Result<HostJobExecutionResponse>.Failure(created.Error!);
            // 在竞争事务结束后重新读取，避免复用 MySQL 可重复读事务的旧快照。
            var target = created.Value == Guid.Empty
                ? (await ReadAsync(token).ConfigureAwait(false))?.RestartExecutionId : created.Value;
            if (target is null) return Result<HostJobExecutionResponse>.Failure(new Error(
                JobsErrorCodes.ExecutionNotFound, "Execution not found.", ErrorType.NotFound));
            return await queries.GetByIdAsync(target.Value, token).ConfigureAwait(false);
        });

    private async Task<Result<Guid>> CreatePendingExecutionAsync(
        Guid definitionId,
        CancellationToken cancellationToken, Guid? reservedId = null)
    {
        var definition = await queryExecutor.QuerySingleOrDefaultAsync<JobDefinitionRecord>(
                JobSql.FindDefinitionById,
                JobsSqlParameters.Create(("Id", definitionId)),
                cancellationToken)
            .ConfigureAwait(false);
        if (definition is null)
        {
            return HostJobDefinitionQueryService.DefinitionNotFound<Guid>();
        }

        if (!definition.IsEnabled)
        {
            return Result<Guid>.Failure(new Error(
                JobsErrorCodes.DefinitionDisabled,
                "The job definition is disabled.",
                ErrorType.Validation));
        }

        return await InsertAsync(definitionId, reservedId ?? idGenerator.NewId(), null, cancellationToken).ConfigureAwait(false);
    }

    private async Task<Result<Guid>> InsertAsync(
        Guid definitionId, Guid executionId, string? chainJson, CancellationToken cancellationToken)
    {
        var now = clock.UtcNow;
        await commandExecutor.ExecuteAsync(
                JobSql.InsertExecution,
                JobsSqlParameters.Create(
                    ("CorrelationJson", Full.NET.Abstractions.Observability.LogCorrelationContext.Capture().ToJson()),
                    ("Id", executionId),
                    ("JobDefinitionId", definitionId),
                    ("Status", JobExecutionStatuses.Pending),
                    ("TriggerKind", JobTriggerKinds.Manual),
                    ("ChainJson", chainJson),
                    ("CreatedAtUtc", now)
                ),
                cancellationToken)
            .ConfigureAwait(false);

        return Result<Guid>.Success(executionId);
    }
}
