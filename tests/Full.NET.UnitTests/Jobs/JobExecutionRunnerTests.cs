using System.Diagnostics.Metrics;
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
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using NSubstitute;

namespace Full.NET.UnitTests.Jobs;

/// <summary>单元测试（后台作业）：Job Execution Runner。</summary>
[TestClass]
[DoNotParallelize]
public sealed class JobExecutionRunnerTests
{
    [TestMethod]
    public async Task ProcessPendingAsync_StartsLeaseAfterClaimLock()
    {
        var now = new DateTimeOffset(2026, 7, 29, 0, 0, 0, TimeSpan.Zero);
        var afterLock = now.AddMinutes(10);
        var clock = Substitute.For<IClock>();
        clock.UtcNow.Returns(_ => now);
        var attempts = 0;
        var query = new MultipleJobsQueryExecutor([], [],
            onClaimLock: () => now = afterLock,
            onClaim: parameters =>
            {
                attempts++;
                Assert.AreEqual(afterLock, ReadSqlParameter<DateTimeOffset>(parameters, "Now"));
                Assert.AreEqual(afterLock.AddSeconds(30), ReadSqlParameter<DateTimeOffset>(parameters, "LeaseExpiresAtUtc"));
            });
        var transaction = new RecordingTransaction();
        var runner = new JobExecutionRunner(query, new RecordingCommandExecutor(), transaction,
            new JobHandlerKindRegistry([]), clock, new FixedIdGenerator(Guid.CreateVersion7()),
            Options.Create(new DatabaseOptions { Provider = DatabaseProvider.SqlServer }),
            Options.Create(new JobsWorkerOptions { LeaseSeconds = 30 }), NullLogger<JobExecutionRunner>.Instance);
        Assert.AreEqual(0, await runner.ProcessPendingAsync(1));
        Assert.AreEqual(1, attempts);
        Assert.AreEqual(1, transaction.ExecutionCount);
    }

    [TestMethod]
    public async Task ProcessPendingAsync_WithBoundedConcurrency_IsolatesScopesAndSerializesSameJobKey()
    {
        var firstDefinitionId = Guid.CreateVersion7();
        var secondDefinitionId = Guid.CreateVersion7();
        var executions = new[]
        {
            CreateExecution(firstDefinitionId),
            CreateExecution(firstDefinitionId),
            CreateExecution(secondDefinitionId),
        };
        var definitions = new[]
        {
            new JobDefinitionRecord
            {
                Id = firstDefinitionId,
                JobKey = "jobs.test-parallel-a",
                HandlerKind = "jobs.test-parallel-a",
                IsEnabled = true,
            },
            new JobDefinitionRecord
            {
                Id = secondDefinitionId,
                JobKey = "jobs.test-parallel-b",
                HandlerKind = "jobs.test-parallel-b",
                IsEnabled = true,
            },
        };
        var coordinator = new ParallelExecutionCoordinator(2);
        var services = new ServiceCollection();
        services.AddSingleton(coordinator);
        services.AddSingleton<IClock>(
            new FixedClock(
                new DateTimeOffset(2026, 7, 29, 0, 0, 0, TimeSpan.Zero)));
        services.AddScoped<CurrentTenantAccessor>();
        services.AddScoped<ICurrentTenantContextWriter>(provider =>
            provider.GetRequiredService<CurrentTenantAccessor>());
        services.AddScoped<ExecutionScopeIdentity>();
        services.AddScoped<ICommandExecutor, ScopedRecordingCommandExecutor>();
        services.AddScoped(_ => Substitute.For<IDatabaseAdmissionPriorityScope>());
        services.AddScoped<IJobHandlerExecutor>(
            provider => new CoordinatedJobHandler(
                definitions[0].JobKey,
                provider.GetRequiredService<ExecutionScopeIdentity>(),
                coordinator));
        services.AddScoped<IJobHandlerExecutor>(
            provider => new CoordinatedJobHandler(
                definitions[1].JobKey,
                provider.GetRequiredService<ExecutionScopeIdentity>(),
                coordinator));
        services.AddScoped<JobHandlerKindRegistry>();
        await using var provider = services.BuildServiceProvider();
        var runner = new JobExecutionRunner(
            new MultipleJobsQueryExecutor(executions, definitions),
            new RecordingCommandExecutor(),
            new RecordingTransaction(),
            new JobHandlerKindRegistry([]),
            new FixedClock(
                new DateTimeOffset(2026, 7, 29, 0, 0, 0, TimeSpan.Zero)),
            new FixedIdGenerator(Guid.CreateVersion7()),
            Options.Create(
                new DatabaseOptions
                {
                    Provider = DatabaseProvider.SqlServer,
                }),
            Options.Create(
                new JobsWorkerOptions
                {
                    BatchSize = 3,
                    MaxConcurrency = 2,
                }),
            NullLogger<JobExecutionRunner>.Instance,
            provider.GetRequiredService<IServiceScopeFactory>());

        var processed = await runner
            .ProcessPendingAsync(3, CancellationToken.None)
            .WaitAsync(TimeSpan.FromSeconds(5));

        Assert.AreEqual(3, processed);
        Assert.AreEqual(2, coordinator.PeakConcurrency);
        Assert.AreEqual(1, coordinator.GetPeakFor(definitions[0].JobKey));
        Assert.AreEqual(1, coordinator.GetPeakFor(definitions[1].JobKey));
        Assert.HasCount(3, coordinator.HandlerScopeIds.Distinct().ToArray());
        CollectionAssert.AreEquivalent(
            coordinator.HandlerScopeIds.ToArray(),
            coordinator.CommandScopeIds.ToArray());
    }

    [TestMethod]
    public async Task ProcessPendingAsync_MultipleExecutionsLoadDefinitionsOncePerBatch()
    {
        var definitionId = Guid.CreateVersion7();
        var executions = new[]
        {
            new JobExecutionRecord
            {
                Id = Guid.CreateVersion7(),
                JobDefinitionId = definitionId,
                Status = JobExecutionStatuses.Running,
            },
            new JobExecutionRecord
            {
                Id = Guid.CreateVersion7(),
                JobDefinitionId = definitionId,
                Status = JobExecutionStatuses.Running,
            },
        };
        var definition = new JobDefinitionRecord
        {
            Id = definitionId,
            JobKey = ImmediateJobHandler.Key,
            HandlerKind = ImmediateJobHandler.Key,
            IsEnabled = true,
        };
        var queryExecutor = new BatchDefinitionRecordingQueryExecutor(
            executions,
            definition);
        var transaction = new RecordingTransaction();
        var runner = new JobExecutionRunner(
            queryExecutor,
            new RecordingCommandExecutor(),
            transaction,
            new JobHandlerKindRegistry([new ImmediateJobHandler()]),
            new FixedClock(
                new DateTimeOffset(2026, 7, 27, 0, 0, 0, TimeSpan.Zero)),
            new FixedIdGenerator(Guid.CreateVersion7()),
            Options.Create(
                new DatabaseOptions
                {
                    Provider = DatabaseProvider.MySql,
                }),
            Options.Create(new JobsWorkerOptions()),
            NullLogger<JobExecutionRunner>.Instance);
        using var metrics = new JobsMetricCapture();

        var processed = await runner.ProcessPendingAsync(
            executions.Length,
            CancellationToken.None);

        Assert.AreEqual(executions.Length, processed);
        Assert.AreEqual(1, queryExecutor.DefinitionQueryCount);
        Assert.AreEqual(1, transaction.ExecutionCount);
        AssertOutcomeMeasurements(
            metrics,
            expectedCount: executions.Length,
            expectedOutcome: "succeeded");

        using var throwingListener = new MeterListener
        {
            InstrumentPublished = (instrument, listener) =>
            {
                if (instrument.Meter.Name == "Full.NET.Jobs")
                {
                    listener.EnableMeasurementEvents(instrument);
                }
            },
        };
        throwingListener.SetMeasurementEventCallback<long>(
            (_, _, _, _) =>
                throw new InvalidOperationException(
                    "模拟任务指标监听器故障。"));
        throwingListener.Start();
        try
        {
            JobsTelemetry.RecordSucceeded();
        }
        catch (InvalidOperationException exception)
        {
            Assert.Fail(
                $"任务指标监听器故障不得改变执行结果：{exception.Message}");
        }
    }

    [TestMethod]
    public async Task ProcessPendingAsync_WhenHandlerOutlivesRenewalInterval_RenewsOwnedLease()
    {
        var definitionId = Guid.CreateVersion7();
        var executionId = Guid.CreateVersion7();
        var leaseId = Guid.CreateVersion7();
        var initialNow = new DateTimeOffset(
            2026,
            7,
            27,
            0,
            0,
            0,
            TimeSpan.Zero);
        var queryExecutor = new StubQueryExecutor(
            new JobExecutionRecord
            {
                Id = executionId,
                JobDefinitionId = definitionId,
                Status = JobExecutionStatuses.Running,
            },
            new JobDefinitionRecord
            {
                Id = definitionId,
                JobKey = RenewalAwaitingJobHandler.Key,
                HandlerKind = RenewalAwaitingJobHandler.Key,
                IsEnabled = true,
            });
        var commandExecutor = new RenewalRecordingCommandExecutor();
        var runner = new JobExecutionRunner(
            queryExecutor,
            commandExecutor,
            new RecordingTransaction(),
            new JobHandlerKindRegistry(
                [new RenewalAwaitingJobHandler(commandExecutor.RenewalObserved)]),
            new SteppingClock(initialNow),
            new FixedIdGenerator(leaseId),
            Options.Create(
                new DatabaseOptions
                {
                    Provider = DatabaseProvider.SqlServer,
                }),
            Options.Create(
                new JobsWorkerOptions
                {
                    LeaseSeconds = 2,
                    LeaseRenewalSeconds = 1,
                }),
            NullLogger<JobExecutionRunner>.Instance);

        var processed = await runner
            .ProcessPendingAsync(1, CancellationToken.None)
            .WaitAsync(TimeSpan.FromSeconds(5));

        Assert.AreEqual(1, processed);
        Assert.AreEqual(leaseId, commandExecutor.RenewedLeaseId);
        Assert.IsTrue(
            commandExecutor.RenewedUntilUtc
                > initialNow.AddSeconds(2));
        CollectionAssert.Contains(
            commandExecutor.Statements,
            JobSql.MarkExecutionSucceeded);
    }

    [TestMethod]
    public async Task ProcessPendingAsync_WhenLeaseOwnershipIsLost_CancelsHandlerAndFails()
    {
        var definitionId = Guid.CreateVersion7();
        var executionId = Guid.CreateVersion7();
        var leaseId = Guid.CreateVersion7();
        var queryExecutor = new StubQueryExecutor(
            new JobExecutionRecord
            {
                Id = executionId,
                JobDefinitionId = definitionId,
                Status = JobExecutionStatuses.Running,
            },
            new JobDefinitionRecord
            {
                Id = definitionId,
                JobKey = CancellationAwaitingJobHandler.Key,
                HandlerKind = CancellationAwaitingJobHandler.Key,
                IsEnabled = true,
            });
        var commandExecutor = new LostLeaseCommandExecutor();
        var handler = new CancellationAwaitingJobHandler();
        var runner = new JobExecutionRunner(
            queryExecutor,
            commandExecutor,
            new RecordingTransaction(),
            new JobHandlerKindRegistry([handler]),
            new FixedClock(
                new DateTimeOffset(2026, 7, 27, 0, 0, 0, TimeSpan.Zero)),
            new FixedIdGenerator(leaseId),
            Options.Create(
                new DatabaseOptions
                {
                    Provider = DatabaseProvider.SqlServer,
                }),
            Options.Create(
                new JobsWorkerOptions
                {
                    LeaseSeconds = 2,
                    LeaseRenewalSeconds = 1,
                }),
            NullLogger<JobExecutionRunner>.Instance);

        var exception = await Assert.ThrowsAsync<InvalidOperationException>(
            () => runner
                .ProcessPendingAsync(1, CancellationToken.None)
                .WaitAsync(TimeSpan.FromSeconds(3)));

        StringAssert.Contains(exception.Message, "is no longer owned");
        await handler.CancellationObserved.WaitAsync(TimeSpan.FromSeconds(1));
        CollectionAssert.DoesNotContain(
            commandExecutor.Statements,
            JobSql.MarkExecutionSucceeded);
        CollectionAssert.DoesNotContain(
            commandExecutor.Statements,
            JobSql.MarkExecutionFailed);
    }

    [TestMethod]
    public async Task ProcessPendingAsync_WhenFinalCompletionRacesWithZeroRowRenewal_ReturnsSuccess()
    {
        var definitionId = Guid.CreateVersion7();
        var executionId = Guid.CreateVersion7();
        var queryExecutor = new StubQueryExecutor(
            new JobExecutionRecord
            {
                Id = executionId,
                JobDefinitionId = definitionId,
                Status = JobExecutionStatuses.Running,
            },
            new JobDefinitionRecord
            {
                Id = definitionId,
                JobKey = RenewalAwaitingJobHandler.Key,
                HandlerKind = RenewalAwaitingJobHandler.Key,
                IsEnabled = true,
            });
        var commandExecutor = new LostLeaseCommandExecutor();
        var runner = new JobExecutionRunner(
            queryExecutor,
            commandExecutor,
            new RecordingTransaction(),
            new JobHandlerKindRegistry(
                [new CompletionAfterCancellationJobHandler()]),
            new FixedClock(
                new DateTimeOffset(2026, 7, 27, 0, 0, 0, TimeSpan.Zero)),
            new FixedIdGenerator(Guid.CreateVersion7()),
            Options.Create(
                new DatabaseOptions
                {
                    Provider = DatabaseProvider.SqlServer,
                }),
            Options.Create(
                new JobsWorkerOptions
                {
                    LeaseSeconds = 2,
                    LeaseRenewalSeconds = 1,
                }),
            NullLogger<JobExecutionRunner>.Instance);

        var processed = await runner
            .ProcessPendingAsync(1, CancellationToken.None)
            .WaitAsync(TimeSpan.FromSeconds(5));

        Assert.AreEqual(1, processed);
        CollectionAssert.Contains(
            commandExecutor.Statements,
            JobSql.MarkExecutionSucceeded);
        CollectionAssert.DoesNotContain(
            commandExecutor.Statements,
            JobSql.MarkExecutionFailed);
    }

    [TestMethod]
    public async Task ProcessPendingAsync_WhenHostCancels_PropagatesWithoutMarkingFailure()
    {
        var definitionId = Guid.CreateVersion7();
        var executionId = Guid.CreateVersion7();
        var queryExecutor = new StubQueryExecutor(
            new JobExecutionRecord
            {
                Id = executionId,
                JobDefinitionId = definitionId,
                Status = JobExecutionStatuses.Running,
            },
            new JobDefinitionRecord
            {
                Id = definitionId,
                JobKey = CancellingJobHandler.Key,
                HandlerKind = CancellingJobHandler.Key,
                IsEnabled = true,
            });
        var commandExecutor = new RecordingCommandExecutor();
        using var cancellationTokenSource = new CancellationTokenSource();
        var runner = new JobExecutionRunner(
            queryExecutor,
            commandExecutor,
            new RecordingTransaction(),
            new JobHandlerKindRegistry(
                [new CancellingJobHandler(cancellationTokenSource)]),
            new FixedClock(
                new DateTimeOffset(2026, 7, 27, 0, 0, 0, TimeSpan.Zero)),
            new FixedIdGenerator(Guid.CreateVersion7()),
            Options.Create(
                new DatabaseOptions
                {
                    Provider = DatabaseProvider.SqlServer,
                }),
            Options.Create(new JobsWorkerOptions()),
            NullLogger<JobExecutionRunner>.Instance);

        await Assert.ThrowsAsync<OperationCanceledException>(
            () => runner.ProcessPendingAsync(
                1,
                cancellationTokenSource.Token));

        CollectionAssert.DoesNotContain(
            commandExecutor.Statements,
            JobSql.MarkExecutionFailed);
    }

    [TestMethod]
    public async Task ProcessPendingAsync_WhenRetryableFailureHasAttemptsRemaining_ReschedulesWithDueTime()
    {
        var now = new DateTimeOffset(
            2026,
            7,
            30,
            1,
            0,
            0,
            TimeSpan.Zero);
        var commandExecutor = new FailureRecordingCommandExecutor();
        using var metrics = new JobsMetricCapture();
        var runner = CreateFailureRunner(
            new RetryableFailureJobHandler(),
            attemptCount: 1,
            maxAttempts: 3,
            retryDelaySeconds: 45,
            now,
            commandExecutor);

        var processed = await runner.ProcessPendingAsync(
            1,
            CancellationToken.None);

        Assert.AreEqual(1, processed);
        CollectionAssert.Contains(
            commandExecutor.Statements,
            JobSql.RescheduleExecution);
        CollectionAssert.DoesNotContain(
            commandExecutor.Statements,
            JobSql.MarkExecutionFailed);
        Assert.AreEqual(
            now.AddSeconds(45),
            commandExecutor.ReadParameter<DateTimeOffset>(
                JobSql.RescheduleExecution,
                "NextAttemptAtUtc"));
        Assert.AreEqual(
            RetryableFailureJobHandler.ErrorMessage,
            commandExecutor.ReadParameter<string>(
                JobSql.RescheduleExecution,
                "ErrorMessage"));
        AssertOutcomeMeasurements(
            metrics,
            expectedCount: 1,
            expectedOutcome: "retry_scheduled");
        AssertCounterMeasurements(
            metrics,
            "fullnet.jobs.retry.scheduled",
            expectedCount: 1);
        AssertCounterMeasurements(
            metrics,
            "fullnet.jobs.retry.exhausted",
            expectedCount: 0);

    }

    [TestMethod]
    public async Task ProcessPendingAsync_WhenSuccessWriteTimesOut_DoesNotMarkHandlerFailed()
    {
        var capacityFailure = new ServiceCapacityExceededException(
            ServiceCapacityFailureKind.Timeout, TimeSpan.FromSeconds(1));
        var commandExecutor = new FailureRecordingCommandExecutor(successWriteFailure: capacityFailure);
        var runner = CreateFailureRunner(new ImmediateJobHandler(), attemptCount: 1,
            maxAttempts: 3, retryDelaySeconds: 30, DateTimeOffset.UtcNow, commandExecutor);

        ServiceCapacityExceededException? failure = null;
        try
        {
            await runner.ProcessPendingAsync(1, CancellationToken.None);
        }
        catch (ServiceCapacityExceededException exception)
        {
            failure = exception;
        }

        CollectionAssert.Contains(commandExecutor.Statements, JobSql.MarkExecutionSucceeded);
        CollectionAssert.DoesNotContain(commandExecutor.Statements, JobSql.MarkExecutionFailed);
        Assert.AreSame(capacityFailure, failure);
    }

    [TestMethod]
    public async Task ProcessPendingAsync_WhenCancellationPollingIsBusy_ResumesAndObservesCancellation()
    {
        using var budget = new CancellationTokenSource(TimeSpan.FromSeconds(5));
        var handler = new CancellationAwaitingJobHandler();
        var commands = new FailureRecordingCommandExecutor();
        var polls = 0;
        var runner = CreateFailureRunner(handler, attemptCount: 1, maxAttempts: 3, retryDelaySeconds: 30,
            DateTimeOffset.UtcNow, commands, cancellationCheck: () => ++polls == 1
                ? throw new ServiceCapacityExceededException(ServiceCapacityFailureKind.Rejected, TimeSpan.FromMilliseconds(50))
                : 1L);

        Assert.AreEqual(1, await runner.ProcessPendingAsync(1, budget.Token));
        Assert.AreEqual(2, polls);
        CollectionAssert.Contains(commands.Statements, JobSql.MarkExecutionCancelled);
        CollectionAssert.DoesNotContain(commands.Statements, JobSql.MarkExecutionFailed);
    }

    [TestMethod]
    public async Task ProcessPendingAsync_WhenExponentialRetryIsConfigured_UsesAttemptBasedDelay()
    {
        var now = new DateTimeOffset(
            2026,
            7,
            30,
            1,
            0,
            0,
            TimeSpan.Zero);
        var commandExecutor = new FailureRecordingCommandExecutor();
        using var metrics = new JobsMetricCapture();
        var runner = CreateFailureRunner(
            new RetryableFailureJobHandler(),
            attemptCount: 3,
            maxAttempts: 4,
            retryDelaySeconds: 30,
            now,
            commandExecutor,
            workerOptions: new JobsWorkerOptions
            {
                MaxAttempts = 4,
                RetryDelaySeconds = 30,
                RetryBackoffMode = "exponential",
                RetryMaxDelaySeconds = 1000,
                RetryJitterPercent = 20,
            },
            retryJitterSource: new FixedJobsRetryJitterSource(1.0));

        await runner.ProcessPendingAsync(1, CancellationToken.None);

        Assert.AreEqual(
            now.AddSeconds(144),
            commandExecutor.ReadParameter<DateTimeOffset>(
                JobSql.RescheduleExecution,
                "NextAttemptAtUtc"));
        var retryDelays = metrics.DoubleMeasurements
            .Where(item => item.Name == "fullnet.jobs.retry.delay")
            .ToArray();
        Assert.HasCount(1, retryDelays);
        Assert.AreEqual("s", retryDelays[0].Unit);
        Assert.AreEqual(144d, retryDelays[0].Value);
        Assert.HasCount(0, retryDelays[0].Tags);
    }

    [TestMethod]
    public async Task ProcessPendingAsync_WhenRetryableFailureExhaustsAttempts_MarksFailure()
    {
        var commandExecutor = new FailureRecordingCommandExecutor();
        using var metrics = new JobsMetricCapture();
        var runner = CreateFailureRunner(
            new RetryableFailureJobHandler(),
            attemptCount: 3,
            maxAttempts: 3,
            retryDelaySeconds: 30,
            new DateTimeOffset(2026, 7, 30, 1, 0, 0, TimeSpan.Zero),
            commandExecutor);

        await runner.ProcessPendingAsync(1, CancellationToken.None);

        CollectionAssert.Contains(
            commandExecutor.Statements,
            JobSql.MarkExecutionFailed);
        CollectionAssert.DoesNotContain(
            commandExecutor.Statements,
            JobSql.RescheduleExecution);
        AssertOutcomeMeasurements(
            metrics,
            expectedCount: 1,
            expectedOutcome: "failed");
        AssertCounterMeasurements(
            metrics,
            "fullnet.jobs.retry.exhausted",
            expectedCount: 1);
    }

    [TestMethod]
    public async Task ProcessPendingAsync_WhenOrdinaryFailureHasAttemptsRemaining_MarksFailure()
    {
        var commandExecutor = new FailureRecordingCommandExecutor();
        using var metrics = new JobsMetricCapture();
        var runner = CreateFailureRunner(
            new TerminalFailureJobHandler(),
            attemptCount: 1,
            maxAttempts: 3,
            retryDelaySeconds: 30,
            new DateTimeOffset(2026, 7, 30, 1, 0, 0, TimeSpan.Zero),
            commandExecutor);

        await runner.ProcessPendingAsync(1, CancellationToken.None);

        CollectionAssert.Contains(
            commandExecutor.Statements,
            JobSql.MarkExecutionFailed);
        CollectionAssert.DoesNotContain(
            commandExecutor.Statements,
            JobSql.RescheduleExecution);
        AssertOutcomeMeasurements(
            metrics,
            expectedCount: 1,
            expectedOutcome: "failed");
        AssertCounterMeasurements(
            metrics,
            "fullnet.jobs.retry.exhausted",
            expectedCount: 0);

        using var lostOwnershipMetrics = new JobsMetricCapture();
        var lostOwnershipCommandExecutor =
            new FailureRecordingCommandExecutor(affectedRows: 0);
        var lostOwnershipRunner = CreateFailureRunner(
            new TerminalFailureJobHandler(),
            attemptCount: 1,
            maxAttempts: 3,
            retryDelaySeconds: 30,
            new DateTimeOffset(2026, 7, 30, 1, 0, 0, TimeSpan.Zero),
            lostOwnershipCommandExecutor);

        await lostOwnershipRunner.ProcessPendingAsync(
            1,
            CancellationToken.None);

        AssertOutcomeMeasurements(
            lostOwnershipMetrics,
            expectedCount: 0,
            expectedOutcome: "failed");
    }

    private static void AssertOutcomeMeasurements(
        JobsMetricCapture metrics,
        int expectedCount,
        string expectedOutcome)
    {
        var outcomes = metrics.Measurements
            .Where(item =>
                item.Name == "fullnet.jobs.execution.transitions")
            .ToArray();
        Assert.HasCount(expectedCount, outcomes);
        Assert.IsTrue(outcomes.All(item => item.Value == 1L));
        Assert.IsTrue(outcomes.All(item => item.Tags.Length == 1));
        Assert.IsTrue(outcomes.All(item => item.Tags[0].Key == "outcome"));
        Assert.IsTrue(outcomes.All(
            item => Equals(item.Tags[0].Value, expectedOutcome)));
    }

    private static void AssertCounterMeasurements(
        JobsMetricCapture metrics,
        string name,
        int expectedCount)
    {
        var measurements = metrics.Measurements
            .Where(item => item.Name == name)
            .ToArray();
        Assert.HasCount(expectedCount, measurements);
        Assert.IsTrue(measurements.All(item => item.Value == 1L));
        Assert.IsTrue(measurements.All(item => item.Tags.Length == 0));
    }

    [TestMethod]
    [DataRow(0, 1, 8, false)]
    [DataRow(1, 1, 1, true)]
    [DataRow(1, 2, 8, false)]
    [DataRow(2, 2, 1, true)]
    public async Task Definition_retries_exclude_the_first_attempt_and_keep_worker_backoff(
        int retries, int attempt, int workerAttempts, bool retry)
    {
        var commands = new FailureRecordingCommandExecutor();
        // 固定非整微秒的起点，重试时间须与四库持久化精度一致。
        var epoch = new DateTimeOffset(2026, 12, 29, 8, 0, 0, TimeSpan.Zero);
        var now = epoch.AddTicks(7);
        var runner = CreateFailureRunner(new RetryableFailureJobHandler(), attempt, workerAttempts, 30, now, commands,
            workerOptions: new JobsWorkerOptions
            {
                MaxAttempts = workerAttempts, RetryDelaySeconds = 30, RetryBackoffMode = "exponential",
                RetryMaxDelaySeconds = 45
            }, retries: retries, delay: retries == 0 ? null : 25);

        await runner.ProcessPendingAsync(1, CancellationToken.None);
        CollectionAssert.Contains(commands.Statements, retry ? JobSql.RescheduleExecution : JobSql.MarkExecutionFailed);
        CollectionAssert.DoesNotContain(commands.Statements, retry ? JobSql.MarkExecutionFailed : JobSql.RescheduleExecution);
        if (retry)
        {
            Assert.AreEqual(epoch.AddSeconds(attempt == 1 ? 25 : 45),
                commands.ReadParameter<DateTimeOffset>(JobSql.RescheduleExecution, "NextAttemptAtUtc"));
        }
    }

    [TestMethod]
    [DataRow(false)]
    [DataRow(true)]
    public async Task Definition_timeout_fails_once_without_reporting_user_cancellation(bool wrapCancellation)
    {
        using var budget = new CancellationTokenSource(TimeSpan.FromSeconds(8));
        var commands = new FailureRecordingCommandExecutor();
        var runner = CreateFailureRunner(new CancellationAwaitingJobHandler(wrapCancellation), 1, 3, 30,
            DateTimeOffset.UtcNow, commands, retries: 2, timeout: 1);

        Assert.AreEqual(1, await runner.ProcessPendingAsync(1, budget.Token));
        CollectionAssert.Contains(commands.Statements, JobSql.MarkExecutionFailed);
        CollectionAssert.DoesNotContain(commands.Statements, JobSql.MarkExecutionCancelled);
        CollectionAssert.DoesNotContain(commands.Statements, JobSql.RescheduleExecution);
        StringAssert.Contains(commands.ReadParameter<string>(JobSql.MarkExecutionFailed, "ErrorMessage"), "time limit");
    }

    [TestMethod]
    public async Task Schedule_timeout_alone_overrides_definition_from_the_dispatch_snapshot()
    {
        using var budget = new CancellationTokenSource(TimeSpan.FromSeconds(8));
        var commands = new FailureRecordingCommandExecutor();
        var schedule = new JobScheduleRecord();
        var snapshot = JobRunOptions.Snapshot(schedule, new JobSchedulePolicy(ExecutionTimeoutSeconds: 1));
        Assert.IsNotNull(snapshot);
        var runner = CreateFailureRunner(new CancellationAwaitingJobHandler(false), 1, 3, 30,
            DateTimeOffset.UtcNow, commands, timeout: 60, runOptionsJson: snapshot);

        Assert.AreEqual(1, await runner.ProcessPendingAsync(1, budget.Token));
        CollectionAssert.Contains(commands.Statements, JobSql.MarkExecutionFailed);
        StringAssert.Contains(commands.ReadParameter<string>(JobSql.MarkExecutionFailed, "ErrorMessage"), "time limit");
    }

    [TestMethod]
    [DataRow("lost-lease")]
    [DataRow("changed")]
    [DataRow("failed")]
    [DataRow("retrying")]
    public async Task Chain_does_not_advance_without_committed_success(string outcome)
    {
        var commands = new FailureRecordingCommandExecutor(affectedRows: outcome == "lost-lease" ? 0 : 1);
        IJobHandlerExecutor handler = outcome switch
        {
            "failed" => new TerminalFailureJobHandler(),
            "retrying" => new RetryableFailureJobHandler(),
            _ => new ImmediateJobHandler()
        };
        var runner = CreateFailureRunner(handler, 1, 3, 30, DateTimeOffset.UtcNow, commands,
            chainVersion: outcome == "changed" ? 2 : 1);

        await runner.ProcessPendingAsync(1);
        CollectionAssert.DoesNotContain(commands.Statements, JobSql.InsertSuccessor);
        CollectionAssert.Contains(commands.Statements, outcome switch
        {
            "lost-lease" => JobSql.MarkExecutionSucceeded,
            "retrying" => JobSql.RescheduleExecution,
            _ => JobSql.MarkExecutionFailed
        });
        if (outcome == "changed")
        {
            Assert.AreEqual(JobsErrorCodes.DefinitionConcurrencyConflict,
                commands.ReadParameter<string>(JobSql.MarkExecutionFailed, "ErrorMessage"));
        }
    }

    private static JobExecutionRunner CreateFailureRunner(
        IJobHandlerExecutor handler,
        int attemptCount,
        int maxAttempts,
        int retryDelaySeconds,
        DateTimeOffset now,
        FailureRecordingCommandExecutor commandExecutor,
        JobsWorkerOptions? workerOptions = null,
        IJobsRetryJitterSource? retryJitterSource = null,
        Func<long>? cancellationCheck = null,
        int? retries = null,
        int? delay = null,
        int? timeout = null,
        int? chainVersion = null,
        string? runOptionsJson = null)
    {
        var definitionId = Guid.CreateVersion7();
        var executionId = Guid.CreateVersion7();
        return new JobExecutionRunner(
            new StubQueryExecutor(
                new JobExecutionRecord
                {
                    Id = executionId,
                    JobDefinitionId = definitionId,
                    RunOptionsJson = runOptionsJson,
                    ChainJson = chainVersion is int version ? new JobChain([
                        new(definitionId, executionId, version), new(Guid.CreateVersion7(), Guid.CreateVersion7(), 1)
                    ], 0).Serialize() : null,
                    Status = JobExecutionStatuses.Running,
                    AttemptCount = attemptCount,
                },
                new JobDefinitionRecord
                {
                    Id = definitionId,
                    JobKey = handler.HandlerKind,
                    HandlerKind = handler.HandlerKind,
                    Version = 1,
                    IsEnabled = true,
                    RetryCount = retries,
                    RetryDelaySeconds = delay,
                    ExecutionTimeoutSeconds = timeout,
                }, cancellationCheck),
            commandExecutor,
            new RecordingTransaction(),
            new JobHandlerKindRegistry([handler]),
            new FixedClock(now),
            new FixedIdGenerator(Guid.CreateVersion7()),
            Options.Create(
                new DatabaseOptions
                {
                    Provider = DatabaseProvider.SqlServer,
                }),
            Options.Create(
                workerOptions
                ?? new JobsWorkerOptions
                {
                    MaxAttempts = maxAttempts,
                    RetryDelaySeconds = retryDelaySeconds,
                }),
            NullLogger<JobExecutionRunner>.Instance,
            retryJitterSource: retryJitterSource);
    }

    private sealed class FixedJobsRetryJitterSource(double value)
        : IJobsRetryJitterSource
    {
        public double NextUnitInterval()
        {
            return value;
        }
    }

    private sealed class CancellingJobHandler(
        CancellationTokenSource cancellationTokenSource) : IJobHandlerExecutor
    {
        public const string Key = "jobs.test-cancellation";

        public string HandlerKind => Key;

        public Task ExecuteAsync(
            JobExecutionContext context,
            CancellationToken cancellationToken)
        {
            cancellationTokenSource.Cancel();
            return Task.FromCanceled(cancellationToken);
        }
    }

    private sealed class ImmediateJobHandler : IJobHandlerExecutor
    {
        public const string Key = "jobs.test-immediate";

        public string HandlerKind => Key;

        public Task ExecuteAsync(
            JobExecutionContext context,
            CancellationToken cancellationToken) =>
            Task.CompletedTask;
    }

    private sealed class RetryableFailureJobHandler : IJobHandlerExecutor
    {
        public const string Key = "jobs.test-retryable-failure";

        public const string ErrorMessage = "retryable test failure";

        public string HandlerKind => Key;

        public Task ExecuteAsync(
            JobExecutionContext context,
            CancellationToken cancellationToken) =>
            throw new RetryableJobException(ErrorMessage);
    }

    private sealed class TerminalFailureJobHandler : IJobHandlerExecutor
    {
        public const string Key = "jobs.test-terminal-failure";

        public string HandlerKind => Key;

        public Task ExecuteAsync(
            JobExecutionContext context,
            CancellationToken cancellationToken) =>
            throw new InvalidOperationException("terminal test failure");
    }

    private static JobExecutionRecord CreateExecution(Guid definitionId) =>
        new()
        {
            Id = Guid.CreateVersion7(),
            JobDefinitionId = definitionId,
            Status = JobExecutionStatuses.Running,
        };

    private sealed class CoordinatedJobHandler(
        string jobKey,
        ExecutionScopeIdentity scopeIdentity,
        ParallelExecutionCoordinator coordinator) : IJobHandlerExecutor
    {
        public string HandlerKind => jobKey;

        public Task ExecuteAsync(
            JobExecutionContext context,
            CancellationToken cancellationToken) =>
            coordinator.ExecuteAsync(
                context.JobKey,
                scopeIdentity.Id,
                cancellationToken);
    }

    private sealed class ExecutionScopeIdentity
    {
        public Guid Id { get; } = Guid.CreateVersion7();
    }

    private sealed class ParallelExecutionCoordinator(int expectedConcurrency)
    {
        private readonly TaskCompletionSource _allStarted =
            new(TaskCreationOptions.RunContinuationsAsynchronously);
        private readonly object _gate = new();
        private readonly Dictionary<string, int> _activeByKey =
            new(StringComparer.Ordinal);
        private readonly Dictionary<string, int> _peakByKey =
            new(StringComparer.Ordinal);
        private int _active;

        public int PeakConcurrency { get; private set; }

        public List<Guid> HandlerScopeIds { get; } = [];

        public List<Guid> CommandScopeIds { get; } = [];

        public int GetPeakFor(string jobKey)
        {
            lock (_gate)
            {
                return _peakByKey.GetValueOrDefault(jobKey);
            }
        }

        public async Task ExecuteAsync(
            string jobKey,
            Guid scopeId,
            CancellationToken cancellationToken)
        {
            lock (_gate)
            {
                HandlerScopeIds.Add(scopeId);
                _active++;
                PeakConcurrency = Math.Max(PeakConcurrency, _active);
                var activeForKey = _activeByKey.GetValueOrDefault(jobKey) + 1;
                _activeByKey[jobKey] = activeForKey;
                _peakByKey[jobKey] = Math.Max(
                    _peakByKey.GetValueOrDefault(jobKey),
                    activeForKey);
                if (_active >= expectedConcurrency)
                {
                    _allStarted.TrySetResult();
                }
            }

            try
            {
                await _allStarted.Task
                    .WaitAsync(TimeSpan.FromSeconds(2), cancellationToken)
                    .ConfigureAwait(false);
            }
            finally
            {
                lock (_gate)
                {
                    _active--;
                    _activeByKey[jobKey]--;
                }
            }
        }

        public void RecordCommandScope(Guid scopeId)
        {
            lock (_gate)
            {
                CommandScopeIds.Add(scopeId);
            }
        }
    }

    private sealed class RenewalAwaitingJobHandler(Task renewalObserved) : IJobHandlerExecutor
    {
        public const string Key = "jobs.test-active-renewal";

        public string HandlerKind => Key;

        public async Task ExecuteAsync(
            JobExecutionContext context,
            CancellationToken cancellationToken)
        {
            await renewalObserved
                .WaitAsync(cancellationToken)
                .ConfigureAwait(false);
        }
    }

    private sealed class CancellationAwaitingJobHandler(bool wrapCancellation = false) : IJobHandlerExecutor
    {
        private readonly TaskCompletionSource _cancellationObserved =
            new(TaskCreationOptions.RunContinuationsAsynchronously);

        public const string Key = "jobs.test-lost-lease";

        public string HandlerKind => Key;

        public Task CancellationObserved => _cancellationObserved.Task;

        public async Task ExecuteAsync(
            JobExecutionContext context,
            CancellationToken cancellationToken)
        {
            try
            {
                await Task.Delay(Timeout.InfiniteTimeSpan, cancellationToken)
                    .ConfigureAwait(false);
            }
            catch (OperationCanceledException)
                when (cancellationToken.IsCancellationRequested)
            {
                _cancellationObserved.TrySetResult();
                if (wrapCancellation)
                {
                    throw new RetryableJobException("Handler reported cancellation as a temporary error.");
                }
                throw;
            }
        }
    }

    private sealed class CompletionAfterCancellationJobHandler : IJobHandlerExecutor
    {
        public string HandlerKind => RenewalAwaitingJobHandler.Key;

        public async Task ExecuteAsync(
            JobExecutionContext context,
            CancellationToken cancellationToken)
        {
            try
            {
                await Task.Delay(Timeout.InfiniteTimeSpan, cancellationToken)
                    .ConfigureAwait(false);
            }
            catch (OperationCanceledException)
                when (cancellationToken.IsCancellationRequested)
            {
                // 模拟续租失败触发取消后，Handler 正常完成最终业务收尾。
            }
        }
    }

    private sealed class FixedClock(DateTimeOffset utcNow) : IClock
    {
        public DateTimeOffset UtcNow => utcNow;
    }

    private sealed class SteppingClock(DateTimeOffset initialUtcNow) : IClock
    {
        private long _readCount;

        public DateTimeOffset UtcNow =>
            initialUtcNow.AddSeconds(Interlocked.Increment(ref _readCount) - 1);
    }

    private sealed class FixedIdGenerator(Guid id) : IIdGenerator
    {
        public Guid NewId() => id;
    }

    private sealed class StubQueryExecutor(
        JobExecutionRecord execution,
        JobDefinitionRecord definition,
        Func<long>? cancellationCheck = null) : IQueryExecutor
    {
        public Task<T?> QuerySingleOrDefaultAsync<T>(
            SqlStatement statement,
            object? parameters = null,
            CancellationToken cancellationToken = default)
        {
            if (statement == JobControlSql.LockSqlServer || statement == JobControlSql.Lock)
                return Task.FromResult<T?>((T)(object)new JobControlRow { DispatchMode = "running" });

            if (typeof(T) == typeof(long)
                && statement == JobSql.IsExecutionCancellationRequested)
            {
                return Task.FromResult<T?>((T)(object)(cancellationCheck?.Invoke() ?? 0L));
            }

            throw new InvalidOperationException(
                $"Unexpected single-row statement '{statement.Name}'.");
        }

        public Task<IReadOnlyList<T>> QueryAsync<T>(
            SqlStatement statement,
            object? parameters = null,
            CancellationToken cancellationToken = default)
        {
            if (typeof(T) == typeof(JobExecutionRecord)
                && statement == JobSql.AcquireExecutionsSqlServer)
            {
                return Task.FromResult(
                    (IReadOnlyList<T>)(object)new[] { execution });
            }

            if (typeof(T) == typeof(JobDefinitionRecord)
                && statement == JobSql.FindDefinitionsByIds)
            {
                return Task.FromResult(
                    (IReadOnlyList<T>)(object)new[] { definition });
            }

            throw new InvalidOperationException(
                $"Unexpected list statement '{statement.Name}'.");
        }
    }

    private sealed class BatchDefinitionRecordingQueryExecutor(
        IReadOnlyList<JobExecutionRecord> executions,
        JobDefinitionRecord definition) : IQueryExecutor
    {
        public int DefinitionQueryCount { get; private set; }

        public Task<T?> QuerySingleOrDefaultAsync<T>(
            SqlStatement statement,
            object? parameters = null,
            CancellationToken cancellationToken = default)
        {
            if (statement == JobControlSql.LockSqlServer || statement == JobControlSql.Lock)
                return Task.FromResult<T?>((T)(object)new JobControlRow { DispatchMode = "running" });

            if (typeof(T) == typeof(long)
                && statement == JobSql.IsExecutionCancellationRequested)
            {
                return Task.FromResult<T?>((T)(object)0L);
            }

            throw new InvalidOperationException(
                $"Unexpected single-row statement '{statement.Name}'.");
        }

        public Task<IReadOnlyList<T>> QueryAsync<T>(
            SqlStatement statement,
            object? parameters = null,
            CancellationToken cancellationToken = default)
        {
            if (typeof(T) == typeof(Guid)
                && statement == JobSql.SelectClaimableExecutionIdsMySql)
            {
                return Task.FromResult(
                    (IReadOnlyList<T>)(object)executions
                        .Select(execution => execution.Id)
                        .ToArray());
            }

            if (typeof(T) == typeof(JobExecutionRecord)
                && statement == JobSql.SelectExecutionsByLeaseMySql)
            {
                return Task.FromResult(
                    (IReadOnlyList<T>)(object)executions);
            }

            if (typeof(T) == typeof(JobExecutionRecord)
                && statement == JobSql.AcquireExecutionsSqlServer)
            {
                return Task.FromResult(
                    (IReadOnlyList<T>)(object)executions);
            }

            if (typeof(T) == typeof(JobDefinitionRecord)
                && statement == JobSql.FindDefinitionsByIds)
            {
                DefinitionQueryCount++;
                return Task.FromResult(
                    (IReadOnlyList<T>)(object)new[] { definition });
            }

            throw new InvalidOperationException(
                $"Unexpected list statement '{statement.Name}'.");
        }
    }

    private sealed class MultipleJobsQueryExecutor(
        IReadOnlyList<JobExecutionRecord> executions,
        IReadOnlyList<JobDefinitionRecord> definitions,
        Action? onClaimLock = null,
        Action<object?>? onClaim = null) : IQueryExecutor
    {
        public Task<T?> QuerySingleOrDefaultAsync<T>(
            SqlStatement statement,
            object? parameters = null,
            CancellationToken cancellationToken = default)
        {
            if (statement == JobControlSql.LockSqlServer || statement == JobControlSql.Lock)
            {
                onClaimLock?.Invoke();
                return Task.FromResult<T?>((T)(object)new JobControlRow { DispatchMode = "running" });
            }

            if (typeof(T) == typeof(long)
                && statement == JobSql.IsExecutionCancellationRequested)
            {
                return Task.FromResult<T?>((T)(object)0L);
            }

            throw new InvalidOperationException(
                $"Unexpected single-row statement '{statement.Name}'.");
        }

        public Task<IReadOnlyList<T>> QueryAsync<T>(
            SqlStatement statement,
            object? parameters = null,
            CancellationToken cancellationToken = default)
        {
            if (typeof(T) == typeof(JobExecutionRecord)
                && statement == JobSql.AcquireExecutionsSqlServer)
            {
                onClaim?.Invoke(parameters);
                return Task.FromResult(
                    (IReadOnlyList<T>)(object)executions);
            }

            if (typeof(T) == typeof(JobDefinitionRecord)
                && statement == JobSql.FindDefinitionsByIds)
            {
                return Task.FromResult(
                    (IReadOnlyList<T>)(object)definitions);
            }

            throw new InvalidOperationException(
                $"Unexpected list statement '{statement.Name}'.");
        }
    }

    private sealed class RecordingCommandExecutor : ICommandExecutor
    {
        public List<SqlStatement> Statements { get; } = [];

        public Task<int> ExecuteAsync(
            SqlStatement statement,
            object? parameters = null,
            CancellationToken cancellationToken = default)
        {
            Statements.Add(statement);
            return Task.FromResult(1);
        }
    }

    private sealed class FailureRecordingCommandExecutor(
        int affectedRows = 1,
        Exception? successWriteFailure = null) : ICommandExecutor
    {
        private readonly Dictionary<SqlStatement, object?> _parameters = [];

        public List<SqlStatement> Statements { get; } = [];

        public Task<int> ExecuteAsync(
            SqlStatement statement,
            object? parameters = null,
            CancellationToken cancellationToken = default)
        {
            Statements.Add(statement);
            _parameters[statement] = parameters;
            if (statement == JobSql.MarkExecutionSucceeded && successWriteFailure is not null)
            {
                return Task.FromException<int>(successWriteFailure);
            }
            return Task.FromResult(affectedRows);
        }

        public T ReadParameter<T>(SqlStatement statement, string name)
        {
            var parameters = _parameters[statement];
            if (parameters is IReadOnlyDictionary<string, object?> dictionary
                && dictionary.TryGetValue(name, out var dictionaryValue)
                && dictionaryValue is T typedValue)
            {
                return typedValue;
            }

            return (T?)parameters?
                    .GetType()
                    .GetProperty(name)?
                    .GetValue(parameters)
                ?? throw new InvalidOperationException(
                    $"Command parameter '{name}' was not provided.");
        }
    }

    private sealed class ScopedRecordingCommandExecutor(
        ExecutionScopeIdentity scopeIdentity,
        ParallelExecutionCoordinator coordinator) : ICommandExecutor
    {
        public Task<int> ExecuteAsync(
            SqlStatement statement,
            object? parameters = null,
            CancellationToken cancellationToken = default)
        {
            coordinator.RecordCommandScope(scopeIdentity.Id);
            return Task.FromResult(1);
        }
    }

    private sealed class RecordingTransaction : ICommandTransaction
    {
        public int ExecutionCount { get; private set; }

        public async Task<T> ExecuteAsync<T>(
            Func<CancellationToken, Task<T>> action,
            CancellationToken cancellationToken)
        {
            ExecutionCount++;
            return await action(cancellationToken).ConfigureAwait(false);
        }
    }

    private sealed class RenewalRecordingCommandExecutor : ICommandExecutor
    {
        private readonly TaskCompletionSource _renewalObserved =
            new(TaskCreationOptions.RunContinuationsAsynchronously);

        public List<SqlStatement> Statements { get; } = [];

        public Task RenewalObserved => _renewalObserved.Task;

        public Guid? RenewedLeaseId { get; private set; }

        public DateTimeOffset? RenewedUntilUtc { get; private set; }

        public Task<int> ExecuteAsync(
            SqlStatement statement,
            object? parameters = null,
            CancellationToken cancellationToken = default)
        {
            Statements.Add(statement);
            if (statement == JobSql.RenewExecutionLease)
            {
                RenewedLeaseId = ReadParameter<Guid>(parameters, "LeaseId");
                RenewedUntilUtc = ReadParameter<DateTimeOffset>(
                    parameters,
                    "LeaseExpiresAtUtc");
                _renewalObserved.TrySetResult();
            }

            return Task.FromResult(1);
        }

        private static T ReadParameter<T>(object? parameters, string name)
        {
            if (parameters is IReadOnlyDictionary<string, object?> dictionary
                && dictionary.TryGetValue(name, out var dictionaryValue)
                && dictionaryValue is T typedValue)
            {
                return typedValue;
            }

            return (T?)parameters?
                    .GetType()
                    .GetProperty(name)?
                    .GetValue(parameters)
                ?? throw new InvalidOperationException(
                    $"Command parameter '{name}' was not provided.");
        }
    }

    private sealed class LostLeaseCommandExecutor : ICommandExecutor
    {
        public List<SqlStatement> Statements { get; } = [];

        public Task<int> ExecuteAsync(
            SqlStatement statement,
            object? parameters = null,
            CancellationToken cancellationToken = default)
        {
            Statements.Add(statement);
            return Task.FromResult(
                statement == JobSql.RenewExecutionLease ? 0 : 1);
        }
    }

    private sealed class JobsMetricCapture : IDisposable
    {
        private readonly MeterListener _listener = new();

        public JobsMetricCapture()
        {
            _listener.InstrumentPublished = (instrument, listener) =>
            {
                if (instrument.Meter.Name == "Full.NET.Jobs")
                {
                    listener.EnableMeasurementEvents(instrument);
                }
            };
            _listener.SetMeasurementEventCallback<long>(
                (instrument, value, tags, _) =>
                    Measurements.Add(
                        new JobsMeasurement(
                            instrument.Name,
                            value,
                            tags.ToArray())));
            _listener.SetMeasurementEventCallback<double>(
                (instrument, value, tags, _) =>
                    DoubleMeasurements.Add(
                        new JobsDoubleMeasurement(
                            instrument.Name,
                            instrument.Unit,
                            value,
                            tags.ToArray())));
            _listener.Start();
        }

        public List<JobsMeasurement> Measurements { get; } = [];

        public List<JobsDoubleMeasurement> DoubleMeasurements { get; } = [];

        public void Dispose() => _listener.Dispose();
    }

    private sealed record JobsMeasurement(
        string Name,
        long Value,
        KeyValuePair<string, object?>[] Tags);

    private sealed record JobsDoubleMeasurement(
        string Name,
        string? Unit,
        double Value,
        KeyValuePair<string, object?>[] Tags);

}
