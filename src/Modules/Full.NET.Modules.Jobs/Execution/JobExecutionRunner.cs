using System.Diagnostics;
using Full.NET.Modules.Notifications.Contracts;
using System.Runtime.ExceptionServices;
using Full.NET.Abstractions.Ids;
using Full.NET.Abstractions.Messaging;
using Full.NET.Abstractions.Results;
using Full.NET.Abstractions.Tenancy;
using Full.NET.Abstractions.Time;
using Full.NET.Data.Abstractions;
using Full.NET.Data.Dapper;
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
    IJobsRetryJitterSource? retryJitterSource = null,
    IJobFailureNotificationPublisher? alertPublisher = null)
{
    private readonly JobsWorkerOptions _workerOptions = workerOptions.Value;
    private readonly IJobsRetryJitterSource _retryJitterSource =
        retryJitterSource ?? new SystemJobsRetryJitterSource();

    /// <summary>先收敛租约已过期的取消请求，再领取并处理一批可执行记录。</summary>
    /// <param name="batchSize">本批最多领取的记录数，限制在 1 到 50 之间。</param>
    /// <param name="cancellationToken">批次取消令牌，不等同于单条作业的业务取消。</param>
    /// <param name="claimScan">分布式 Worker 连续轮询时保留的续扫游标。</param>
    /// <returns>本批领取的记录数，不是成功数；未领取到记录时返回零。</returns>
    /// <remarks>续租提前停止时请求本批执行协作退出；未完成记录可由后续租约恢复。</remarks>
    public async Task<int> ProcessPendingAsync(
        int batchSize = 10,
        CancellationToken cancellationToken = default,
        JobsQueueScanState? claimScan = null)
    {
        batchSize = Math.Clamp(batchSize, 1, 50);
        await FinalizeExpiredCancellationRequestsAsync(cancellationToken)
            .ConfigureAwait(false);
        var leaseId = idGenerator.NewId();
        var (acquired, leaseWindowStarted, nextPosition) = await AcquireAsync(
                batchSize,
                leaseId,
                claimScan?.Position,
                cancellationToken)
            .ConfigureAwait(false);
        if (claimScan is not null) claimScan.Position = nextPosition;
        if (acquired.Count == 0)
        {
            return 0;
        }

        using var leaseCancellation =
            CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        ArmLeaseDeadline(leaseCancellation, leaseWindowStarted);
        leaseCancellation.Token.ThrowIfCancellationRequested();
        var processingTask = ProcessBatchAsync(
            acquired,
            leaseId,
            leaseCancellation.Token);
        var renewalTask = RenewLeaseUntilCanceledAsync(
            leaseId,
            leaseCancellation);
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
                    execution.ChainJson is null && execution.JobScheduleId is null && alertPublisher is null ? null : services.GetRequiredService<ICommandTransaction>(),
                    services.GetRequiredService<IClock>(),
                    _workerOptions,
                    logger,
                    _retryJitterSource,
                    services.GetRequiredService<IDatabaseAdmissionPriorityScope>(),
                    services.GetService<IJobFailureNotificationPublisher>())
                .ConfigureAwait(false);
        }
        finally
        {
            currentTenant.Clear();
        }
    }

    private async Task RenewLeaseUntilCanceledAsync(
        Guid leaseId,
        CancellationTokenSource leaseCancellation)
    {
        var cancellationToken = leaseCancellation.Token;
        var renewalInterval = TimeSpan.FromSeconds(
            _workerOptions.LeaseRenewalSeconds);
        var leaseDuration = TimeSpan.FromSeconds(_workerOptions.LeaseSeconds);
        while (true)
        {
            await Task.Delay(renewalInterval, cancellationToken)
                .ConfigureAwait(false);
            var leaseWindowStarted = Stopwatch.GetTimestamp();
            var renewed = await RenewLeaseAsync(leaseId, leaseDuration, cancellationToken).ConfigureAwait(false);
            if (renewed == 0)
            {
                throw new InvalidOperationException(
                    $"Job execution lease '{leaseId:D}' is no longer owned.");
            }

            ArmLeaseDeadline(leaseCancellation, leaseWindowStarted);
        }
    }

    private void ArmLeaseDeadline(CancellationTokenSource leaseCancellation, long leaseWindowStarted)
    {
        // 只有已确认的续租才能推后期限。单调时钟不受系统时间调整影响，并预留协作取消时间。
        var leaseDuration = TimeSpan.FromSeconds(_workerOptions.LeaseSeconds);
        var cancellationHeadroom = TimeSpan.FromSeconds(Math.Min(1, leaseDuration.TotalSeconds / 4));
        var remaining = leaseDuration - cancellationHeadroom - Stopwatch.GetElapsedTime(leaseWindowStarted);
        if (remaining <= TimeSpan.Zero)
            leaseCancellation.Cancel();
        else
            leaseCancellation.CancelAfter(remaining);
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
            transaction,
            clock,
            _workerOptions,
            logger,
            _retryJitterSource,
            null, alertPublisher);

    private static async Task ProcessOneCoreAsync(
        JobExecutionRecord execution,
        IReadOnlyDictionary<Guid, JobDefinitionRecord> definitionsById,
        Guid leaseId,
        CancellationToken cancellationToken,
        IQueryExecutor scopedQueryExecutor,
        JobHandlerKindRegistry scopedHandlerKindRegistry,
        ICommandExecutor scopedCommandExecutor,
        ICommandTransaction? scopedTransaction,
        IClock scopedClock,
        JobsWorkerOptions scopedWorkerOptions,
        ILogger<JobExecutionRunner> scopedLogger,
        IJobsRetryJitterSource retryJitterSource,
        IDatabaseAdmissionPriorityScope? admissionPriority,
        IJobFailureNotificationPublisher? notifications)
    {
        var started = scopedClock.UtcNow;
        var runOptions = JobRunOptions.Read(execution);

        // 计数与租约终态同事务提交。只有最后一步成功才清零，重试排期和丢失租约均不改变连续失败数。
        Task<int> CommitResultAsync(Func<CancellationToken, Task<int>> complete, bool failed)
        {
            if (execution.JobScheduleId is null && (!failed || notifications is null)) return complete(cancellationToken);
            return scopedTransaction!.ExecuteAsync(async token =>
            {
                var changed = await complete(token).ConfigureAwait(false);
                if (changed == 1 && failed && notifications is not null)
                    await notifications.EnqueueAsync(execution.Id, token).ConfigureAwait(false);
                if (changed == 1 && execution.JobScheduleId is { } id)
                {
                    await scopedCommandExecutor.ExecuteAsync(failed ? JobSql.IncrementScheduleErrorCount : JobSql.ResetFailureStreak,
                        JobsSqlParameters.Create(("Id", id)), token).ConfigureAwait(false);
                }
                return changed;
            }, cancellationToken);
        }

        Task<int> FailAsync(string reason) => CommitResultAsync(token =>
            MarkFailedAsync(execution, started, leaseId, reason, token, scopedCommandExecutor, scopedClock), true);

        if (!definitionsById.TryGetValue(
                execution.JobDefinitionId,
                out var definition)
            || !scopedHandlerKindRegistry.TryGetExecutor(
                definition.HandlerKind,
                out var executor)
            || executor is null)
        {
            var failedRows = await FailAsync("Job handler was not found.").ConfigureAwait(false);
            if (failedRows > 0)
            {
                JobsTelemetry.RecordFailed(retryExhausted: false);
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
            var chain = JobChain.Read(execution);
            // 后继入队与实际领取之间仍有时间差，重试或租约恢复时同样不能换成新版本执行。
            if (chain is not null && (!definition.IsEnabled || definition.Version != chain.Steps[chain.Index].Version))
            {
                throw new InvalidOperationException(definition.IsEnabled
                    ? JobsErrorCodes.DefinitionConcurrencyConflict : JobsErrorCodes.DefinitionDisabled);
            }
            if (!JobRunOptions.ValidArgs(definition.HandlerKind, runOptions?.Args))
            {
                throw new InvalidOperationException(JobsErrorCodes.ScheduleValidationFailed);
            }
            var context = new JobExecutionContext(
                execution.Id,
                definition.Id,
                definition.JobKey,
                definition.HandlerKind,
                runOptions?.Args ?? definition.ArgsJson,
                execution.TriggerKind)
            {
                AttemptCount = execution.AttemptCount,
            };
            await ExecuteHandlerAsync(executor, context, runOptions?.ExecutionTimeoutSeconds ?? definition.ExecutionTimeoutSeconds,
                    executionCancellation.Token)
                .ConfigureAwait(false);
            handlerCompleted = true;
            using var priority = admissionPriority?.EnterCritical();
            Task<int> CompleteAsync(CancellationToken token) =>
                MarkSucceededAsync(execution, started, leaseId, token, scopedCommandExecutor, scopedClock);
            var succeededRows = chain is not null && chain.Index + 1 < chain.Steps.Length
                ? await chain.AdvanceAsync(scopedTransaction!, scopedCommandExecutor, scopedClock,
                    execution, CompleteAsync, cancellationToken).ConfigureAwait(false)
                : await CommitResultAsync(CompleteAsync, false).ConfigureAwait(false);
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
                    execution, started,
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
            // AttemptCount 从第一次领取开始计数，表单里的重试次数不包含首次执行。
            var maxAttempts = (runOptions?.RetryCount ?? definition.RetryCount) + 1 ?? scopedWorkerOptions.MaxAttempts;
            if (execution.AttemptCount < maxAttempts)
            {
                var retryDelaySeconds =
                    JobsRetryDelayCalculator.CalculateSeconds(
                        scopedWorkerOptions,
                        execution.AttemptCount,
                        retryJitterSource.NextUnitInterval(),
                        runOptions?.RetryDelaySeconds ?? definition.RetryDelaySeconds);
                var finished = scopedClock.UtcNow;
                var nextAttempt = finished.AddSeconds(retryDelaySeconds);
                // 各库对微秒以下部分的舍入方式不同，先统一精度再写入调度列和 JSON 明细。
                nextAttempt = nextAttempt.AddTicks(-(nextAttempt.Ticks % TimeSpan.TicksPerMicrosecond));
                var rescheduledRows = await RescheduleAsync(
                        execution, started, finished,
                        leaseId,
                        exception.Message,
                        nextAttempt,
                        cancellationToken,
                        scopedCommandExecutor)
                    .ConfigureAwait(false);
                if (rescheduledRows > 0)
                {
                    JobsTelemetry.RecordRetryScheduled(retryDelaySeconds);
                }

                return;
            }

            var failedRows = await FailAsync(exception.Message).ConfigureAwait(false);
            if (failedRows > 0)
            {
                JobsTelemetry.RecordFailed(retryExhausted: true);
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
            var failedRows = await FailAsync(exception.Message).ConfigureAwait(false);
            if (failedRows > 0)
            {
                JobsTelemetry.RecordFailed(retryExhausted: false);
            }
        }
        finally
        {
            executionCancellation.Cancel();
            await cancelPollTask.ConfigureAwait(false);
        }
    }

    /// <summary>单次超时只取消处理器，不能取消续租或落账；协作式退出前不释放租约。</summary>
    private static async Task ExecuteHandlerAsync(
        IJobHandlerExecutor executor,
        JobExecutionContext context,
        int? timeoutSeconds,
        CancellationToken cancellationToken)
    {
        if (timeoutSeconds is not { } seconds)
        {
            await executor.ExecuteAsync(context, cancellationToken).ConfigureAwait(false);
            return;
        }

        using var deadline = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        deadline.CancelAfter(TimeSpan.FromSeconds(seconds));
        try
        {
            await executor.ExecuteAsync(context, deadline.Token).ConfigureAwait(false);
            deadline.Token.ThrowIfCancellationRequested();
        }
        catch (Exception exception) when (deadline.IsCancellationRequested
            && exception is OperationCanceledException or RetryableJobException)
        {
            // 处理器可能将取消包装成临时错误。优先处理宿主或人工取消，超时后也不能再重放。
            cancellationToken.ThrowIfCancellationRequested();
            throw new TimeoutException($"Job execution exceeded the {seconds} second time limit.");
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

    private Task<(IReadOnlyList<JobExecutionRecord> Executions, long LeaseWindowStarted, JobsQueuePosition? NextPosition)> AcquireAsync(
        int batchSize,
        Guid leaseId,
        JobsQueuePosition? position,
        CancellationToken cancellationToken) =>
        transaction.ExecuteAsync<(IReadOnlyList<JobExecutionRecord>, long, JobsQueuePosition?)>(async token =>
        {
            var provider = databaseOptions.Value.Provider;
            if (provider is not (DatabaseProvider.SqlServer or DatabaseProvider.MySql or DatabaseProvider.PostgreSql or DatabaseProvider.Oracle or DatabaseProvider.TiDb or DatabaseProvider.OceanBase))
                throw new InvalidOperationException($"Unsupported database provider '{provider}'.");

            // 先锁控制行，再读占用量并领取。事务只持有队列写入，处理器在提交后执行。
            var control = await queryExecutor.QuerySingleOrDefaultAsync<JobControlRow>(
                provider == DatabaseProvider.SqlServer ? JobControlSql.LockSqlServer : JobControlSql.Lock,
                cancellationToken: token).ConfigureAwait(false);
            if (control?.DispatchMode is not ("running" or "paused")) return ([], 0, null);

            // 锁等待不消耗即将领取的租约时长。
            var leaseWindowStarted = Stopwatch.GetTimestamp();
            var now = clock.UtcNow;
            var leaseExpiresAt = now.AddSeconds(_workerOptions.LeaseSeconds);
            var parameters = JobsSqlParameters.Create(
                ("BatchSize", batchSize),
                ("LeaseId", leaseId),
                ("Now", now),
                ("LeaseExpiresAtUtc", leaseExpiresAt),
                ("PendingStatus", JobExecutionStatuses.Pending),
                ("RunningStatus", JobExecutionStatuses.Running),
                ("CancellingStatus", JobExecutionStatuses.Cancelling)
            );

            if (provider == DatabaseProvider.SqlServer)
                return (await queryExecutor.QueryAsync<JobExecutionRecord>(
                    JobSql.AcquireExecutionsSqlServer, parameters, token).ConfigureAwait(false), leaseWindowStarted, null);

            var distributed = provider is DatabaseProvider.TiDb or DatabaseProvider.OceanBase;
            IReadOnlyList<Guid> ids;
            JobsQueuePosition? nextPosition = null;
            if (distributed)
                (ids, nextPosition) = await LockDistributedExecutionsAsync(provider, batchSize, position, parameters, token).ConfigureAwait(false);
            else
                ids = await queryExecutor.QueryAsync<Guid>(JobSql.SelectClaimableExecutionIdsMySql, parameters, token).ConfigureAwait(false);
            if (ids.Count == 0) return ([], 0, nextPosition);

            parameters["Ids"] = ids.ToArray();
            var updated = await commandExecutor.ExecuteAsync(
                distributed ? JobSql.ClaimExecutionsDistributed : JobSql.ClaimExecutionsByIdsMySql, parameters, token).ConfigureAwait(false);
            if (distributed && updated != ids.Count)
                throw new InvalidOperationException("The locked job executions were not all claimed.");
            var acquired = await queryExecutor.QueryAsync<JobExecutionRecord>(JobSql.SelectExecutionsByLeaseMySql,
                JobsSqlParameters.Create(("LeaseId", leaseId)), token).ConfigureAwait(false);
            if (distributed && acquired.Count != ids.Count)
                throw new InvalidOperationException("The job lease did not contain every claimed execution.");
            return (acquired, leaseWindowStarted, nextPosition);
        }, cancellationToken);

    private async Task<(IReadOnlyList<Guid> Ids, JobsQueuePosition? NextPosition)> LockDistributedExecutionsAsync(
        DatabaseProvider provider, int batchSize, JobsQueuePosition? position,
        Dictionary<string, object?> parameters, CancellationToken token)
    {
        var limit = JobsQueueScanState.CandidateLimit(batchSize);
        parameters["Limit"] = limit;
        parameters["AfterId"] = position?.Id;
        parameters["AfterTime"] = position?.Time;
        var candidates = await queryExecutor.QueryAsync<DistributedQueuePosition>(
            JobSql.SelectClaimableExecutionsDistributed, parameters, token).ConfigureAwait(false);
        var locked = new List<Guid>(batchSize);
        foreach (var candidate in candidates)
        {
            parameters["Id"] = candidate.Id;
            var id = await DistributedQueueLocks.TryLockAsync(provider, queryExecutor,
                JobSql.LockClaimableExecutionDistributed, parameters, token).ConfigureAwait(false);
            if (id == candidate.Id) locked.Add(candidate.Id);
            if (locked.Count == batchSize) return (locked, null);
        }

        // 候选页被占满但未取足时，下轮继续向后探测，尾部回到队首补领曾被锁住的行。
        var next = candidates.Count == limit
            ? new JobsQueuePosition(candidates[^1].Id, new DateTimeOffset(DateTime.SpecifyKind(candidates[^1].CreatedAtUtc, DateTimeKind.Utc)))
            : null;
        return (locked, next);
    }

    private static Task<int> MarkSucceededAsync(
        JobExecutionRecord execution, DateTimeOffset started,
        Guid leaseId,
        CancellationToken cancellationToken,
        ICommandExecutor scopedCommandExecutor,
        IClock scopedClock) =>
        scopedCommandExecutor.ExecuteAsync(
            JobSql.MarkExecutionSucceeded,
            JobsSqlParameters.Create(
                ("Id", execution.Id),
                ("AttemptLogJson", JobRunOptions.Append(execution, started, scopedClock.UtcNow, "succeeded")),
                ("LeaseId", leaseId),
                ("RunningStatus", JobExecutionStatuses.Running),
                ("SucceededStatus", JobExecutionStatuses.Succeeded),
                ("FinishedAtUtc", scopedClock.UtcNow)
            ),
            cancellationToken);

    private static Task<int> MarkFailedAsync(
        JobExecutionRecord execution, DateTimeOffset started,
        Guid leaseId,
        string errorMessage,
        CancellationToken cancellationToken,
        ICommandExecutor scopedCommandExecutor,
        IClock scopedClock) =>
        scopedCommandExecutor.ExecuteAsync(
            JobSql.MarkExecutionFailed,
            JobsSqlParameters.Create(
                ("Id", execution.Id),
                ("AttemptLogJson", JobRunOptions.Append(execution, started, scopedClock.UtcNow, "failed", errorMessage)),
                ("LeaseId", leaseId),
                ("RunningStatus", JobExecutionStatuses.Running),
                ("FailedStatus", JobExecutionStatuses.Failed),
                ("FinishedAtUtc", scopedClock.UtcNow),
                ("ErrorMessage", BoundErrorMessage(errorMessage))
            ),
            cancellationToken);

    private static Task<int> RescheduleAsync(
        JobExecutionRecord execution, DateTimeOffset started, DateTimeOffset finished,
        Guid leaseId,
        string errorMessage,
        DateTimeOffset nextAttemptAtUtc,
        CancellationToken cancellationToken,
        ICommandExecutor scopedCommandExecutor) =>
        scopedCommandExecutor.ExecuteAsync(
            JobSql.RescheduleExecution,
            JobsSqlParameters.Create(
                ("Id", execution.Id),
                ("AttemptLogJson", JobRunOptions.Append(execution, started, finished, "retry_scheduled", errorMessage, nextAttemptAtUtc)),
                ("LeaseId", leaseId),
                ("RunningStatus", JobExecutionStatuses.Running),
                ("PendingStatus", JobExecutionStatuses.Pending),
                ("NextAttemptAtUtc", nextAttemptAtUtc),
                ("ErrorMessage", BoundErrorMessage(errorMessage))
            ),
            cancellationToken);

    private static Task<int> MarkCancelledAsync(
        JobExecutionRecord execution, DateTimeOffset started,
        Guid leaseId,
        CancellationToken cancellationToken,
        ICommandExecutor scopedCommandExecutor,
        IClock scopedClock) =>
        scopedCommandExecutor.ExecuteAsync(
            JobSql.MarkExecutionCancelled,
            JobsSqlParameters.Create(
                ("Id", execution.Id),
                ("AttemptLogJson", JobRunOptions.Append(execution, started, scopedClock.UtcNow, "cancelled")),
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
