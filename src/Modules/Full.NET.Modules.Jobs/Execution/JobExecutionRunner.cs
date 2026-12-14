using System.Runtime.ExceptionServices;
using Full.NET.Abstractions.Ids;
using Full.NET.Abstractions.Messaging;
using Full.NET.Abstractions.Results;
using Full.NET.Abstractions.Tenancy;
using Full.NET.Abstractions.Time;
using Full.NET.Data.Abstractions;
using Full.NET.Modules.Jobs.Contracts;
using Full.NET.Modules.Jobs.Execution;
using Full.NET.Modules.Jobs.Persistence;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace Full.NET.Modules.Jobs.Execution;

/// <summary>为 Worker 和手动触发入口处理 Host 作业，执行期间维护批次租约。</summary>
internal sealed class JobExecutionRunner(
    IQueryExecutor queryExecutor,
    ICommandExecutor commandExecutor,
    ICommandTransaction transaction,
    JobHandlerKindRegistry handlerKindRegistry,
    IClock clock,
    IIdGenerator idGenerator,
    IOptions<DatabaseOptions> databaseOptions,
    IOptions<JobsWorkerOptions> workerOptions,
    ILogger<JobExecutionRunner> logger,
    IServiceScopeFactory? executionScopeFactory = null,
    IJobsRetryJitterSource? retryJitterSource = null)
{
    private readonly JobsWorkerOptions _workerOptions = workerOptions.Value;
    private readonly IJobsRetryJitterSource _retryJitterSource =
        retryJitterSource ?? new SystemJobsRetryJitterSource();

    /// <summary>先收敛租约已过期的取消请求，再领取并处理一批可执行记录。</summary>
    /// <param name="batchSize">本批最多领取的记录数，限制在 1 到 50 之间。</param>
    /// <param name="cancellationToken">批次取消令牌，不等同于单条作业的业务取消。</param>
    /// <returns>本批领取的记录数，不是成功数；未领取到记录时返回零。</returns>
    /// <remarks>续租提前停止时请求本批执行协作退出；未完成记录可由后续租约恢复。</remarks>
    public async Task<int> ProcessPendingAsync(
        int batchSize = 10,
        CancellationToken cancellationToken = default)
    {
        batchSize = Math.Clamp(batchSize, 1, 50);
        await FinalizeExpiredCancellationRequestsAsync(cancellationToken)
            .ConfigureAwait(false);
        var leaseId = idGenerator.NewId();
        var now = clock.UtcNow;
        var leaseExpiresAt = now.AddSeconds(_workerOptions.LeaseSeconds);
        var acquired = await AcquireAsync(
                batchSize,
                leaseId,
                now,
                leaseExpiresAt,
                cancellationToken)
            .ConfigureAwait(false);
        if (acquired.Count == 0)
        {
            return 0;
        }

        using var leaseCancellation =
            CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        var processingTask = ProcessBatchAsync(
            acquired,
            leaseId,
            leaseCancellation.Token);
        var renewalTask = RenewLeaseUntilCanceledAsync(
            leaseId,
            leaseCancellation.Token);
        var completedTask = await Task.WhenAny(processingTask, renewalTask)
            .ConfigureAwait(false);
        if (completedTask == renewalTask)
        {
            Exception? renewalFailure = null;
            try
            {
                await renewalTask.ConfigureAwait(false);
            }
            catch (Exception exception)
            {
                renewalFailure = exception;
            }

            if (processingTask.IsCompletedSuccessfully)
            {
                return await processingTask.ConfigureAwait(false);
            }

            leaseCancellation.Cancel();
            try
            {
                return await processingTask.ConfigureAwait(false);
            }
            catch (OperationCanceledException)
                when (leaseCancellation.IsCancellationRequested)
            {
                // 续租失败后先等待协作式 Handler 退出，再传播原始租约故障。
            }

            if (renewalFailure is not null)
            {
                ExceptionDispatchInfo.Capture(renewalFailure).Throw();
            }

            throw new InvalidOperationException(
                $"Job execution lease '{leaseId:D}' renewal stopped unexpectedly.");
        }

        try
        {
            return await processingTask.ConfigureAwait(false);
        }
        finally
        {
            leaseCancellation.Cancel();
            try
            {
                await renewalTask.ConfigureAwait(false);
            }
            catch (OperationCanceledException)
                when (leaseCancellation.IsCancellationRequested)
            {
                // 批次已经结束或宿主正在退出，续租循环应随 linked token 有界停止。
            }
            catch (Exception)
                when (processingTask.IsCompletedSuccessfully)
            {
                // 最后一个执行已写入终态时，零行续租只表示该批次不再需要持有租约。
            }
        }
    }

    private async Task<int> ProcessBatchAsync(
        IReadOnlyList<JobExecutionRecord> acquired,
        Guid leaseId,
        CancellationToken cancellationToken)
    {
        var definitions = await queryExecutor.QueryAsync<JobDefinitionRecord>(
                JobSql.FindDefinitionsByIds,
                JobsSqlParameters.Create(("Ids", acquired
                        .Select(execution => execution.JobDefinitionId)
                        .Distinct()
                        .ToArray())),
                cancellationToken)
            .ConfigureAwait(false);
        var definitionsById = definitions.ToDictionary(
            definition => definition.Id);
        if (_workerOptions.MaxConcurrency == 1)
        {
            foreach (var execution in acquired)
            {
                await ProcessOneInScopeAsync(
                        execution,
                        definitionsById,
                        leaseId,
                        cancellationToken)
                    .ConfigureAwait(false);
            }

            return acquired.Count;
        }

        if (executionScopeFactory is null)
        {
            throw new InvalidOperationException(
                "Jobs parallel execution requires an execution scope factory.");
        }

        var executionGroups = acquired.GroupBy(
            execution => definitionsById.TryGetValue(
                execution.JobDefinitionId,
                out var definition)
                ? definition.JobKey
                : $"missing:{execution.JobDefinitionId:D}",
            StringComparer.Ordinal);
        await Parallel.ForEachAsync(
                executionGroups,
                new ParallelOptions
                {
                    CancellationToken = cancellationToken,
                    MaxDegreeOfParallelism = _workerOptions.MaxConcurrency,
                },
                async (group, groupCancellationToken) =>
                {
                    foreach (var execution in group)
                    {
                        await ProcessOneInScopeAsync(
                                execution,
                                definitionsById,
                                leaseId,
                                groupCancellationToken)
                            .ConfigureAwait(false);
                    }
                })
                .ConfigureAwait(false);

        return acquired.Count;
    }

    private async ValueTask ProcessOneInScopeAsync(
        JobExecutionRecord execution,
        IReadOnlyDictionary<Guid, JobDefinitionRecord> definitionsById,
        Guid leaseId,
        CancellationToken cancellationToken)
    {
        if (executionScopeFactory is null)
        {
            await ProcessOneAsync(execution, definitionsById, leaseId, cancellationToken)
                .ConfigureAwait(false);
            return;
        }

        // 结果关键许可必须和批次续租、取消轮询的作用域分开。
        await using var scope = executionScopeFactory.CreateAsyncScope();
        var services = scope.ServiceProvider;
        var currentTenant = services.GetRequiredService<ICurrentTenantContextWriter>();
        currentTenant.SetHost();
        try
        {
            await ProcessOneCoreAsync(
                    execution,
                    definitionsById,
                    leaseId,
                    cancellationToken,
                    queryExecutor,
                    _workerOptions.MaxConcurrency == 1
                        ? handlerKindRegistry
                        : services.GetRequiredService<JobHandlerKindRegistry>(),
                    services.GetRequiredService<ICommandExecutor>(),
                    services.GetRequiredService<IClock>(),
                    _workerOptions,
                    logger,
                    _retryJitterSource,
                    services.GetRequiredService<IDatabaseAdmissionPriorityScope>())
                .ConfigureAwait(false);
        }
        finally
        {
            currentTenant.Clear();
        }
    }

    private async Task RenewLeaseUntilCanceledAsync(
        Guid leaseId,
        CancellationToken cancellationToken)
    {
        var renewalInterval = TimeSpan.FromSeconds(
            _workerOptions.LeaseRenewalSeconds);
        var leaseDuration = TimeSpan.FromSeconds(_workerOptions.LeaseSeconds);
        while (true)
        {
            await Task.Delay(renewalInterval, cancellationToken)
                .ConfigureAwait(false);
            var renewed = await RenewLeaseAsync(leaseId, leaseDuration, cancellationToken).ConfigureAwait(false);
            if (renewed == 0)
            {
                throw new InvalidOperationException(
                    $"Job execution lease '{leaseId:D}' is no longer owned.");
            }
        }
    }

    private async Task<int> RenewLeaseAsync(Guid leaseId, TimeSpan leaseDuration, CancellationToken cancellationToken)
    {
        // 续租使用独立作用域和短时关键许可，普通扫描或取消轮询不会抢占已执行任务的租约推进。
        await using var scope = executionScopeFactory?.CreateAsyncScope();
        var services = scope?.ServiceProvider;
        var tenant = services?.GetRequiredService<ICurrentTenantContextWriter>();
        tenant?.SetHost();
        try
        {
            var renewalCommand = services?.GetRequiredService<ICommandExecutor>() ?? commandExecutor;
            using var priority = services?.GetRequiredService<IDatabaseAdmissionPriorityScope>().EnterCritical();
            return await renewalCommand.ExecuteAsync(
                    JobSql.RenewExecutionLease,
                    JobsSqlParameters.Create(
                        ("LeaseId", leaseId),
                        ("LeaseExpiresAtUtc", clock.UtcNow.Add(leaseDuration)),
                        ("RunningStatus", JobExecutionStatuses.Running),
                        ("CancellingStatus", JobExecutionStatuses.Cancelling)),
                    cancellationToken)
                .ConfigureAwait(false);
        }
        finally
        {
            tenant?.Clear();
        }
    }

    private Task ProcessOneAsync(
        JobExecutionRecord execution,
        IReadOnlyDictionary<Guid, JobDefinitionRecord> definitionsById,
        Guid leaseId,
        CancellationToken cancellationToken) =>
        ProcessOneCoreAsync(
            execution,
            definitionsById,
            leaseId,
            cancellationToken,
            queryExecutor,
            handlerKindRegistry,
            commandExecutor,
            clock,
            _workerOptions,
            logger,
            _retryJitterSource,
            null);

    private static async Task ProcessOneCoreAsync(
        JobExecutionRecord execution,
        IReadOnlyDictionary<Guid, JobDefinitionRecord> definitionsById,
        Guid leaseId,
        CancellationToken cancellationToken,
        IQueryExecutor scopedQueryExecutor,
        JobHandlerKindRegistry scopedHandlerKindRegistry,
        ICommandExecutor scopedCommandExecutor,
        IClock scopedClock,
        JobsWorkerOptions scopedWorkerOptions,
        ILogger<JobExecutionRunner> scopedLogger,
        IJobsRetryJitterSource retryJitterSource,
        IDatabaseAdmissionPriorityScope? admissionPriority)
    {
        if (!definitionsById.TryGetValue(
                execution.JobDefinitionId,
                out var definition)
            || !scopedHandlerKindRegistry.TryGetExecutor(
                definition.HandlerKind,
                out var executor)
            || executor is null)
        {
            var failedRows = await MarkFailedAsync(
                    execution.Id,
                    leaseId,
                    "Job handler was not found.",
                    cancellationToken,
                    scopedCommandExecutor,
                    scopedClock)
                .ConfigureAwait(false);
            if (failedRows > 0)
            {
                JobsTelemetry.RecordFailed(retryExhausted: false);
                await IncrementScheduleErrorCountAsync(
                        execution.JobScheduleId,
                        cancellationToken,
                        scopedCommandExecutor)
                    .ConfigureAwait(false);
            }

            return;
        }

        using var executionCancellation =
            CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        var cancelPollTask = PollCancellationRequestedAsync(
            execution.Id,
            executionCancellation,
            scopedQueryExecutor);
        // Handler 已成功后，落账异常应交给 Worker 恢复处理，不能再改写成 Handler 失败。
        var handlerCompleted = false;
        try
        {
            var context = new JobExecutionContext(
                execution.Id,
                definition.Id,
                definition.JobKey,
                definition.HandlerKind,
                definition.ArgsJson,
                execution.TriggerKind);
            await executor.ExecuteAsync(context, executionCancellation.Token)
                .ConfigureAwait(false);
            handlerCompleted = true;
            using var priority = admissionPriority?.EnterCritical();
            var succeededRows = await MarkSucceededAsync(
                    execution.Id,
                    leaseId,
                    cancellationToken,
                    scopedCommandExecutor,
                    scopedClock)
                .ConfigureAwait(false);
            if (succeededRows > 0)
            {
                JobsTelemetry.RecordSucceeded();
            }
        }
        catch (OperationCanceledException)
            when (!handlerCompleted
                  && executionCancellation.IsCancellationRequested
                  && !cancellationToken.IsCancellationRequested)
        {
            using var priority = admissionPriority?.EnterCritical();
            var cancelledRows = await MarkCancelledAsync(
                    execution.Id,
                    leaseId,
                    cancellationToken,
                    scopedCommandExecutor,
                    scopedClock)
                .ConfigureAwait(false);
            if (cancelledRows > 0)
            {
                JobsTelemetry.RecordCancelled();
            }
        }
        catch (OperationCanceledException)
            when (cancellationToken.IsCancellationRequested)
        {
            // 宿主取消不属于业务失败；保留当前租约，由过期恢复路径重新领取未完成任务。
            throw;
        }
        catch (RetryableJobException exception) when (!handlerCompleted)
        {
            using var priority = admissionPriority?.EnterCritical();
            JobExecutionRunnerLog.ExecutionFailed(
                scopedLogger,
                exception,
                execution.Id,
                definition.JobKey);
            if (execution.AttemptCount < scopedWorkerOptions.MaxAttempts)
            {
                var retryDelaySeconds =
                    JobsRetryDelayCalculator.CalculateSeconds(
                        scopedWorkerOptions,
                        execution.AttemptCount,
                        retryJitterSource.NextUnitInterval());
                var rescheduledRows = await RescheduleAsync(
                        execution.Id,
                        leaseId,
                        exception.Message,
                        scopedClock.UtcNow.AddSeconds(retryDelaySeconds),
                        cancellationToken,
                        scopedCommandExecutor)
                    .ConfigureAwait(false);
                if (rescheduledRows > 0)
                {
                    JobsTelemetry.RecordRetryScheduled(retryDelaySeconds);
                }

                return;
            }

            var failedRows = await MarkFailedAsync(
                    execution.Id,
                    leaseId,
                    exception.Message,
                    cancellationToken,
                    scopedCommandExecutor,
                    scopedClock)
                .ConfigureAwait(false);
            if (failedRows > 0)
            {
                JobsTelemetry.RecordFailed(retryExhausted: true);
                await IncrementScheduleErrorCountAsync(
                        execution.JobScheduleId,
                        cancellationToken,
                        scopedCommandExecutor)
                    .ConfigureAwait(false);
            }
        }
        catch (Exception exception) when (!handlerCompleted)
        {
            using var priority = admissionPriority?.EnterCritical();
            JobExecutionRunnerLog.ExecutionFailed(
                scopedLogger,
                exception,
                execution.Id,
                definition.JobKey);
            var failedRows = await MarkFailedAsync(
                    execution.Id,
                    leaseId,
                    exception.Message,
                    cancellationToken,
                    scopedCommandExecutor,
                    scopedClock)
                .ConfigureAwait(false);
            if (failedRows > 0)
            {
                JobsTelemetry.RecordFailed(retryExhausted: false);
                await IncrementScheduleErrorCountAsync(
                        execution.JobScheduleId,
                        cancellationToken,
                        scopedCommandExecutor)
                    .ConfigureAwait(false);
            }
        }
        finally
        {
            executionCancellation.Cancel();
            await cancelPollTask.ConfigureAwait(false);
        }
    }

    private async Task FinalizeExpiredCancellationRequestsAsync(
        CancellationToken cancellationToken) =>
        await commandExecutor.ExecuteAsync(
                JobSql.FinalizeExpiredCancellationRequests,
                JobsSqlParameters.Create(
                    ("Now", clock.UtcNow),
                    ("CancellingStatus", JobExecutionStatuses.Cancelling),
                    ("CancelledStatus", JobExecutionStatuses.Cancelled),
                    ("FinishedAtUtc", clock.UtcNow)),
                cancellationToken)
            .ConfigureAwait(false);

    private static async Task PollCancellationRequestedAsync(
        Guid executionId,
        CancellationTokenSource executionCancellation,
        IQueryExecutor scopedQueryExecutor)
    {
        var token = executionCancellation.Token;
        var interval = TimeSpan.FromMilliseconds(250);
        var delay = interval;
        try
        {
            while (!token.IsCancellationRequested)
            {
                await Task.Delay(delay, token).ConfigureAwait(false);
                long requested;
                try
                {
                    requested = await scopedQueryExecutor.QuerySingleOrDefaultAsync<long>(
                            JobSql.IsExecutionCancellationRequested,
                            JobsSqlParameters.Create(
                                ("Id", executionId),
                                ("CancellingStatus", JobExecutionStatuses.Cancelling)),
                            token)
                        .ConfigureAwait(false);
                }
                catch (ServiceCapacityExceededException exception)
                {
                    // 准入繁忙只推迟下一次取消检查，持续采样由现有 Dapper 指标记录。
                    delay = exception.RetryAfter > interval ? exception.RetryAfter : interval;
                    continue;
                }
                delay = interval;
                if (requested > 0)
                {
                    executionCancellation.Cancel();
                    return;
                }
            }
        }
        catch (Exception) when (token.IsCancellationRequested)
        {
            // Handler 完成和宿主停止都会结束取消轮询。
        }
    }

    private async Task<IReadOnlyList<JobExecutionRecord>> AcquireAsync(
        int batchSize,
        Guid leaseId,
        DateTimeOffset now,
        DateTimeOffset leaseExpiresAt,
        CancellationToken cancellationToken)
    {
        var parameters = JobsSqlParameters.Create(
            ("BatchSize", batchSize),
            ("LeaseId", leaseId),
            ("Now", now),
            ("LeaseExpiresAtUtc", leaseExpiresAt),
            ("PendingStatus", JobExecutionStatuses.Pending),
            ("RunningStatus", JobExecutionStatuses.Running),
            ("CancellingStatus", JobExecutionStatuses.Cancelling)
        );

        if (databaseOptions.Value.Provider == DatabaseProvider.SqlServer)
        {
            var rows = await queryExecutor.QueryAsync<JobExecutionRecord>(
                    JobSql.AcquireExecutionsSqlServer,
                    parameters,
                    cancellationToken)
                .ConfigureAwait(false);
            return rows.ToArray();
        }

        if (databaseOptions.Value.Provider is DatabaseProvider.MySql or DatabaseProvider.PostgreSql or DatabaseProvider.Oracle)
        {
            return await transaction.ExecuteAsync(
                    async transactionCancellationToken =>
                    {
                        // 先锁定候选行并跳过其他 Worker 持有的锁，再按主键更新，避免领取与终态更新发生反向等待。
                        var ids = await queryExecutor.QueryAsync<Guid>(
                                JobSql.SelectClaimableExecutionIdsMySql,
                                parameters,
                                transactionCancellationToken)
                            .ConfigureAwait(false);
                        if (ids.Count == 0)
                        {
                            return Array.Empty<JobExecutionRecord>();
                        }

                        await commandExecutor.ExecuteAsync(
                                JobSql.ClaimExecutionsByIdsMySql,
                                JobsSqlParameters.Create(
                                    ("Ids", ids.ToArray()),
                                    ("LeaseId", leaseId),
                                    ("Now", now),
                                    ("LeaseExpiresAtUtc", leaseExpiresAt),
                                    ("RunningStatus", JobExecutionStatuses.Running)
                                ),
                                transactionCancellationToken)
                            .ConfigureAwait(false);
                        var rows = await queryExecutor.QueryAsync<JobExecutionRecord>(
                                JobSql.SelectExecutionsByLeaseMySql,
                                JobsSqlParameters.Create(("LeaseId", leaseId)),
                                transactionCancellationToken)
                            .ConfigureAwait(false);
                        return rows.ToArray();
                    },
                    cancellationToken)
                .ConfigureAwait(false);
        }

        throw new InvalidOperationException(
            $"Unsupported database provider '{databaseOptions.Value.Provider}'.");
    }

    private static Task<int> MarkSucceededAsync(
        Guid executionId,
        Guid leaseId,
        CancellationToken cancellationToken,
        ICommandExecutor scopedCommandExecutor,
        IClock scopedClock) =>
        scopedCommandExecutor.ExecuteAsync(
            JobSql.MarkExecutionSucceeded,
            JobsSqlParameters.Create(
                ("Id", executionId),
                ("LeaseId", leaseId),
                ("RunningStatus", JobExecutionStatuses.Running),
                ("SucceededStatus", JobExecutionStatuses.Succeeded),
                ("FinishedAtUtc", scopedClock.UtcNow)
            ),
            cancellationToken);

    private static Task<int> MarkFailedAsync(
        Guid executionId,
        Guid leaseId,
        string errorMessage,
        CancellationToken cancellationToken,
        ICommandExecutor scopedCommandExecutor,
        IClock scopedClock) =>
        scopedCommandExecutor.ExecuteAsync(
            JobSql.MarkExecutionFailed,
            JobsSqlParameters.Create(
                ("Id", executionId),
                ("LeaseId", leaseId),
                ("RunningStatus", JobExecutionStatuses.Running),
                ("FailedStatus", JobExecutionStatuses.Failed),
                ("FinishedAtUtc", scopedClock.UtcNow),
                ("ErrorMessage", BoundErrorMessage(errorMessage))
            ),
            cancellationToken);

    /// <summary>
    /// 递增任务计划出错次数，对应 Admin.NET SysJobTrigger.NumberOfErrors。
    /// 仅当执行记录关联了计划（JobScheduleId 非空）时调用，手动触发的执行不统计。
    /// </summary>
    private static Task IncrementScheduleErrorCountAsync(
        Guid? jobScheduleId,
        CancellationToken cancellationToken,
        ICommandExecutor scopedCommandExecutor) =>
        jobScheduleId is null
            ? Task.CompletedTask
            : scopedCommandExecutor.ExecuteAsync(
                JobSql.IncrementScheduleErrorCount,
                JobsSqlParameters.Create(("Id", jobScheduleId.Value)),
                cancellationToken);

    private static Task<int> RescheduleAsync(
        Guid executionId,
        Guid leaseId,
        string errorMessage,
        DateTimeOffset nextAttemptAtUtc,
        CancellationToken cancellationToken,
        ICommandExecutor scopedCommandExecutor) =>
        scopedCommandExecutor.ExecuteAsync(
            JobSql.RescheduleExecution,
            JobsSqlParameters.Create(
                ("Id", executionId),
                ("LeaseId", leaseId),
                ("RunningStatus", JobExecutionStatuses.Running),
                ("PendingStatus", JobExecutionStatuses.Pending),
                ("NextAttemptAtUtc", nextAttemptAtUtc),
                ("ErrorMessage", BoundErrorMessage(errorMessage))
            ),
            cancellationToken);

    private static Task<int> MarkCancelledAsync(
        Guid executionId,
        Guid leaseId,
        CancellationToken cancellationToken,
        ICommandExecutor scopedCommandExecutor,
        IClock scopedClock) =>
        scopedCommandExecutor.ExecuteAsync(
            JobSql.MarkExecutionCancelled,
            JobsSqlParameters.Create(
                ("Id", executionId),
                ("LeaseId", leaseId),
                ("RunningStatus", JobExecutionStatuses.Running),
                ("CancellingStatus", JobExecutionStatuses.Cancelling),
                ("CancelledStatus", JobExecutionStatuses.Cancelled),
                ("FinishedAtUtc", scopedClock.UtcNow)
            ),
            cancellationToken);

    private static string BoundErrorMessage(string errorMessage) =>
        errorMessage.Length > 2000
            ? errorMessage[..2000]
            : errorMessage;
}

internal static partial class JobExecutionRunnerLog
{
    [LoggerMessage(
        EventId = 4000,
        Level = LogLevel.Warning,
        Message = "Job execution {ExecutionId} ({JobKey}) failed")]
    public static partial void ExecutionFailed(
        ILogger logger,
        Exception exception,
        Guid executionId,
        string jobKey);
}
