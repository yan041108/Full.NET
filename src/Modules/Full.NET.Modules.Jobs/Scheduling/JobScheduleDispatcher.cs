using Full.NET.Modules.Notifications.Contracts;
using Full.NET.Abstractions.Ids;
using Full.NET.Abstractions.Messaging;
using Full.NET.Abstractions.Time;
using Full.NET.Data.Abstractions;
using Full.NET.Data.Dapper;
using Full.NET.Modules.Jobs.Contracts;
using Full.NET.Modules.Jobs.Execution;
using Full.NET.Modules.Jobs.Persistence;
using Microsoft.Extensions.Options;

namespace Full.NET.Modules.Jobs.Scheduling;

/// <summary>在一个数据库事务中把到期计划转换为执行记录并推进计划游标。</summary>
internal sealed class JobScheduleDispatcher(
    IQueryExecutor queryExecutor,
    ICommandExecutor commandExecutor,
    ICommandTransaction transaction,
    IOptions<DatabaseOptions> databaseOptions,
    IClock clock,
    IIdGenerator idGenerator,
    IJobFailureNotificationPublisher? notifications = null)
{
    public async Task<int> ProcessDueAsync(
        int batchSize,
        CancellationToken cancellationToken = default,
        int startupGeneration = 0, DateTimeOffset? started = null, JobsQueueScanState? scan = null)
    {
        var (created, failed, next) = await transaction.ExecuteAsync(
            token => ProcessDueCoreAsync(batchSize, startupGeneration, started, scan?.Position, token),
            cancellationToken).ConfigureAwait(false);
        if (scan is not null) scan.Position = next;

        // 调度失败不会进入执行器，整批提交后再补记终态，避免回滚时误报。
        for (var index = 0; index < failed; index++)
        {
            JobsTelemetry.RecordFailed(retryExhausted: false);
        }
        return created;
    }

    private async Task<(int Created, int Failed, JobsQueuePosition? Next)> ProcessDueCoreAsync(
        int batchSize, int startupGeneration, DateTimeOffset? started, JobsQueuePosition? position,
        CancellationToken cancellationToken)
    {
        if (batchSize <= 0)
        {
            throw new ArgumentOutOfRangeException(nameof(batchSize));
        }

        var provider = databaseOptions.Value.Provider;
        var distributed = provider is DatabaseProvider.TiDb or DatabaseProvider.OceanBase;
        if (distributed)
        {
            // 控制行与领取走相同顺序，确保暂停提交后不会派发新的计划。
            var control = await queryExecutor.QuerySingleOrDefaultAsync<JobControlRow>(JobControlSql.Lock,
                cancellationToken: cancellationToken).ConfigureAwait(false);
            if (control?.DispatchMode != "running") return (0, 0, null);
        }

        var now = clock.UtcNow.ToUniversalTime();
        var statement = SqlStatementSelector.SelectReference(provider,
            JobSql.SelectDueSchedulesSqlServer, JobSql.SelectDueSchedulesMySql,
            distributedReference: JobSql.SelectDueSchedulesDistributed);
        var limitForScan = JobsQueueScanState.CandidateLimit(batchSize);
        var schedules = await queryExecutor.QueryAsync<JobScheduleRecord>(
                statement,
                JobsSqlParameters.Create(
                    ("BatchSize", batchSize), ("Limit", limitForScan),
                    ("AfterId", position?.Id), ("AfterTime", position?.Time),
                    ("StartupGeneration", startupGeneration), ("Started", started ?? now),
                    ("Now", now)
                ),
                cancellationToken)
            .ConfigureAwait(false);

        var createdCount = 0;
        var failedCount = 0;
        JobsQueuePosition? next = null;
        var lockedDefinitions = new HashSet<Guid>();
        // 只在本次事务的同一判定时刻复用。派发写入待执行行，领取仍须按实时租约复核并发上限。
        Dictionary<Guid, long>? runningByDefinition = null;
        foreach (var schedule in schedules)
        {
            if (createdCount >= batchSize) break;
            if (distributed)
            {
                next = new JobsQueuePosition(schedule.Id, schedule.NextExecutionAtUtc);
                if (!await LockDistributedScheduleAsync(provider, schedule, lockedDefinitions, cancellationToken).ConfigureAwait(false))
                    continue;
            }
            var policy = JobRunOptions.Policy(schedule);
            if (!JobScheduleCalendar.TryRead(policy?.ExcludedDates, out var calendar))
                throw new InvalidDataException("The persisted schedule calendar is invalid.");
            // 只取容得下的最近几次。每轮派发首步总数仍受 Worker 批次上限约束。
            var limit = Math.Min(batchSize - createdCount, policy?.MaxCatchUpRuns ?? 1);
            if (policy?.MaxRuns is { } maximum)
                limit = (int)Math.Min(limit, Math.Max(0L, maximum - schedule.NumberOfRuns));
            // 同一批 Worker 共用部署代次，数据库锁和版本条件保证最多触发一次。已到期时合并两次触发。
            var startup = schedule.StartupGeneration < startupGeneration && schedule.NextExecutionAtUtc > now;
            var decision = limit == 0 ? new JobScheduleDueDecision([], null, now)
                : startup ? new JobScheduleDueDecision(JobScheduleCalendar.Excludes(calendar, now) ? [] : [now],
                    schedule.NextExecutionAtUtc, null)
                : JobScheduleCalculator.CalculateDue(schedule, now, limit, calendar);
            var shouldCreateExecution = decision.Occurrences.Length > 0;
            var concurrencyLimit = schedule.AllowConcurrentExecutions ? schedule.MaxConcurrentExecutions : 1;
            if (shouldCreateExecution && concurrencyLimit is { } configuredLimit)
            {
                runningByDefinition ??= new Dictionary<Guid, long>();
                if (!runningByDefinition.TryGetValue(schedule.JobDefinitionId, out var activeRunningCount))
                {
                    activeRunningCount = await queryExecutor.QuerySingleOrDefaultAsync<long>(
                        JobSql.HasActiveRunningForDefinition,
                        JobsSqlParameters.Create(
                            ("JobDefinitionId", schedule.JobDefinitionId),
                            ("Now", now),
                            ("RunningStatus", JobExecutionStatuses.Running),
                            ("CancellingStatus", JobExecutionStatuses.Cancelling)
                        ),
                        cancellationToken)
                        .ConfigureAwait(false);
                    runningByDefinition.Add(schedule.JobDefinitionId, activeRunningCount);
                }
                if (activeRunningCount >= configuredLimit)
                {
                    shouldCreateExecution = false;
                }
            }

            var createdRuns = 0;
            string? dispatchError = null;
            if (shouldCreateExecution)
            {
                // 一次触发生成一份快照。无效链不执行首步，保留失败记录并暂停该计划，其他计划照常推进。
                JobDefinitionRecord[]? definitions = null;
                if (schedule.SuccessorIdsJson is not null)
                {
                    Guid[]? successors;
                    try
                    {
                        successors = JobChain.ReadSuccessors(schedule.SuccessorIdsJson);
                    }
                    catch (Exception exception) when (exception is System.Text.Json.JsonException or InvalidDataException)
                    {
                        successors = null;
                    }
                    var members = await JobChain.LoadAsync(queryExecutor, schedule.JobDefinitionId, successors,
                        cancellationToken).ConfigureAwait(false);
                    if (members.IsSuccess)
                    {
                        definitions = members.Value!;
                    }
                    else
                    {
                        dispatchError = members.Error!.Code;
                        failedCount++;
                    }
                }
                var options = JobRunOptions.Snapshot(schedule, policy);
                // 定义校验只做一次，独立分配每轮执行 ID 和任务链。失效链只落一条失败记录并暂停。
                foreach (var scheduledFor in decision.Occurrences)
                {
                    var chain = definitions is null ? null : JobChain.Create(definitions, idGenerator);
                    var executionId = chain?.Steps[0].ExecutionId ?? idGenerator.NewId();
                    await commandExecutor.ExecuteAsync(
                            JobSql.InsertScheduledExecution,
                            JobsSqlParameters.Create(
                                ("CorrelationJson", Full.NET.Abstractions.Observability.LogCorrelationContext.Capture().ToJson()),
                                ("Id", executionId),
                                ("ChainJson", chain?.Serialize()),
                                ("RunOptionsJson", options),
                                ("JobDefinitionId", schedule.JobDefinitionId),
                                ("JobScheduleId", schedule.Id),
                                ("Status", dispatchError is null ? JobExecutionStatuses.Pending : JobExecutionStatuses.Failed),
                                ("ErrorMessage", dispatchError),
                                ("FinishedAtUtc", dispatchError is null ? (DateTimeOffset?)null : now),
                                ("TriggerKind", schedule.TriggerKind),
                                ("ScheduledForUtc", scheduledFor),
                                ("CreatedAtUtc", now)
                            ),
                            cancellationToken)
                        .ConfigureAwait(false);
                    createdRuns++;
                    if (dispatchError is null) continue;
                    if (notifications is not null)
                        await notifications.EnqueueAsync(executionId, cancellationToken).ConfigureAwait(false);
                    break;
                }
                createdCount += createdRuns;
                if (policy?.MaxRuns is { } max && schedule.NumberOfRuns + createdRuns >= max)
                {
                    decision = decision with { CompletedAtUtc = now, NextExecutionAtUtc = null };
                }
            }

            var affected = await commandExecutor.ExecuteAsync(
                    JobSql.AdvanceSchedule,
                    JobsSqlParameters.Create(
                        ("Id", schedule.Id),
                        ("IsEnabled", decision.CompletedAtUtc is null && dispatchError is null),
                        ("DispatchErrors", dispatchError is null ? 0 : 1),
                        ("NextGeneration", schedule.StartupGeneration is { } prior ? Math.Max(prior, startupGeneration) : (int?)null),
                        ("NextExecutionAtUtc", decision.NextExecutionAtUtc),
                        ("CreatedRuns", createdRuns),
                        ("LastExecutionAtUtc", createdRuns > 0
                            ? now
                            : (DateTimeOffset?)null),
                        ("CompletedAtUtc", decision.CompletedAtUtc),
                        ("UpdatedAtUtc", now),
                        ("NextVersion", schedule.Version + 1),
                        ("Version", schedule.Version)
                    ),
                    cancellationToken)
                .ConfigureAwait(false);
            if (affected != 1)
            {
                throw new InvalidOperationException(
                    "The locked job schedule was not advanced exactly once.");
            }
        }

        return (createdCount, failedCount, distributed && schedules.Count == limitForScan && createdCount < batchSize ? next : null);
    }

    private async Task<bool> LockDistributedScheduleAsync(DatabaseProvider provider, JobScheduleRecord schedule,
        HashSet<Guid> lockedDefinitions, CancellationToken token)
    {
        var scheduleId = await DistributedQueueLocks.TryLockAsync(provider, queryExecutor, JobSql.LockDueScheduleDistributed,
            JobsSqlParameters.Create(("Id", schedule.Id), ("Version", schedule.Version)), token).ConfigureAwait(false);
        if (scheduleId != schedule.Id) return false;
        if (lockedDefinitions.Contains(schedule.JobDefinitionId)) return true;

        // 在锁内复核定义仍启用且并发配置与读出的快照相同。
        var definitionId = await DistributedQueueLocks.TryLockAsync(provider, queryExecutor, JobSql.LockScheduleDefinitionDistributed,
            JobsSqlParameters.Create(("JobDefinitionId", schedule.JobDefinitionId),
                ("AllowConcurrentExecutions", schedule.AllowConcurrentExecutions),
                ("MaxConcurrentExecutions", schedule.MaxConcurrentExecutions)), token).ConfigureAwait(false);
        return definitionId == schedule.JobDefinitionId && lockedDefinitions.Add(schedule.JobDefinitionId);
    }
}
