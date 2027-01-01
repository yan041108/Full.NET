using System.Diagnostics.Metrics;
using Full.NET.Abstractions.Ids;
using Full.NET.Abstractions.Messaging;
using Full.NET.Abstractions.Time;
using Full.NET.Data.Abstractions;
using Full.NET.Modules.Jobs.Contracts;
using Full.NET.Modules.Jobs.Execution;
using Full.NET.Modules.Jobs.Persistence;
using Full.NET.Modules.Jobs.Scheduling;
using Microsoft.Extensions.Options;

namespace Full.NET.UnitTests.Jobs;

/// <summary>单元测试（后台作业）：Job Schedule Dispatcher。</summary>
[TestClass]
public sealed class JobScheduleDispatcherTests
{
    private static readonly DateTimeOffset Now =
        new(2026, 7, 31, 0, 5, 20, TimeSpan.Zero);
    private static readonly Guid ScheduleId = Guid.CreateVersion7();
    private static readonly Guid DefinitionId = Guid.CreateVersion7();
    private static readonly Guid ExecutionId = Guid.CreateVersion7();

    [TestMethod]
    public async Task ProcessDueAsync_AtomicallyCreatesExecutionAndAdvancesSqlServerSchedule()
    {
        var store = new DispatchStore(
            DueSchedule(JobMisfirePolicies.FireOnce));
        var dispatcher = CreateDispatcher(
            store,
            DatabaseProvider.SqlServer);

        var created = await dispatcher.ProcessDueAsync(
            7,
            CancellationToken.None);

        Assert.AreEqual(1, created);
        Assert.AreSame(JobSql.SelectDueSchedulesSqlServer, store.QueryStatement);
        Assert.AreEqual(7, store.ObservedBatchSize);
        Assert.AreEqual(1, store.TransactionCount);
        CollectionAssert.AreEqual(
            new[]
            {
                JobSql.InsertScheduledExecution.Name,
                JobSql.AdvanceSchedule.Name,
            },
            store.CommandNames.ToArray());
        Assert.AreEqual(ExecutionId, store.ExecutionId);
        Assert.AreEqual(ScheduleId, store.ExecutionScheduleId);
        Assert.AreEqual(
            new DateTimeOffset(2026, 7, 31, 0, 5, 0, TimeSpan.Zero),
            store.ExecutionScheduledForUtc);
        Assert.AreEqual(
            new DateTimeOffset(2026, 7, 31, 0, 6, 0, TimeSpan.Zero),
            store.AdvancedNextExecutionAtUtc);
    }

    [TestMethod]
    public async Task ProcessDueAsync_SkipMisfireAdvancesWithoutExecution()
    {
        var schedule = DueSchedule(JobMisfirePolicies.Skip);
        schedule.NextExecutionAtUtc =
            new DateTimeOffset(2026, 7, 31, 0, 1, 0, TimeSpan.Zero);
        var store = new DispatchStore(schedule);
        var dispatcher = CreateDispatcher(
            store,
            DatabaseProvider.SqlServer);

        var created = await dispatcher.ProcessDueAsync(
            7,
            CancellationToken.None);

        Assert.AreEqual(0, created);
        CollectionAssert.AreEqual(
            new[] { JobSql.AdvanceSchedule.Name },
            store.CommandNames.ToArray());
        Assert.AreEqual(
            new DateTimeOffset(2026, 7, 31, 0, 6, 0, TimeSpan.Zero),
            store.AdvancedNextExecutionAtUtc);
    }

    [TestMethod]
    public async Task ProcessDueAsync_UsesMySqlSkipLockedSelection()
    {
        var store = new DispatchStore();
        var dispatcher = CreateDispatcher(
            store,
            DatabaseProvider.MySql);

        var created = await dispatcher.ProcessDueAsync(
            3,
            CancellationToken.None);

        Assert.AreEqual(0, created);
        Assert.AreSame(JobSql.SelectDueSchedulesMySql, store.QueryStatement);
        Assert.AreEqual(3, store.ObservedBatchSize);
    }

    [TestMethod]
    public async Task ProcessDueAsync_RollsBackWhenLockedScheduleDoesNotAdvance()
    {
        var store = new DispatchStore(
            DueSchedule(JobMisfirePolicies.FireOnce))
        {
            AdvanceAffectedRows = 0,
        };
        var dispatcher = CreateDispatcher(
            store,
            DatabaseProvider.SqlServer);

        await Assert.ThrowsExactlyAsync<InvalidOperationException>(() =>
            dispatcher.ProcessDueAsync(1, CancellationToken.None));

        Assert.IsTrue(store.RollbackObserved);
    }

    [TestMethod]
    [DoNotParallelize]
    public async Task ProcessDueAsync_ReportsInvalidChainOnlyAfterCommit()
    {
        var schedule = DueSchedule(JobMisfirePolicies.FireOnce);
        schedule.SuccessorIdsJson = "broken-json";
        schedule.NextExecutionAtUtc = Now.AddMinutes(-5).AddSeconds(-20);
        schedule.SchedulePolicyJson = JobRunOptions.StorePolicy(new JobSchedulePolicy(MaxCatchUpRuns: 3));
        var outcomes = new List<string>();
        using var listener = new MeterListener
        {
            InstrumentPublished = (instrument, observer) =>
            {
                if (instrument.Meter.Name == JobsTelemetry.MeterName &&
                    instrument.Name == "fullnet.jobs.execution.transitions")
                {
                    observer.EnableMeasurementEvents(instrument);
                }
            },
        };
        listener.SetMeasurementEventCallback<long>((_, value, tags, _) =>
        {
            foreach (var tag in tags)
            {
                if (tag.Key == "outcome") outcomes.Add($"{tag.Value}:{value}");
            }
        });
        listener.Start();
        JobsTelemetry.InitializeFailureCounter();
        CollectionAssert.AreEqual(new[] { "failed:0" }, outcomes);
        outcomes.Clear();

        var rollback = new DispatchStore(schedule) { AdvanceAffectedRows = 0 };
        await Assert.ThrowsExactlyAsync<InvalidOperationException>(() =>
            CreateDispatcher(rollback, DatabaseProvider.SqlServer).ProcessDueAsync(5));
        Assert.IsEmpty(outcomes);

        var committed = new DispatchStore(schedule);
        Assert.AreEqual(1, await CreateDispatcher(committed, DatabaseProvider.SqlServer).ProcessDueAsync(5));
        CollectionAssert.AreEqual(new[] { 1 }, committed.AdvancedCounts);
        CollectionAssert.AreEqual(new[] { "failed:1" }, outcomes);
    }

    [TestMethod]
    public async Task CatchUp_UsesRemainingBatchBudgetAndLeavesLaterSchedulesUntouched()
    {
        var first = DueSchedule(JobMisfirePolicies.FireOnce);
        var backlog = DueSchedule(JobMisfirePolicies.FireOnce);
        backlog.Id = Guid.CreateVersion7();
        backlog.NextExecutionAtUtc = Now.AddMinutes(-5).AddSeconds(-20);
        backlog.SchedulePolicyJson = JobRunOptions.StorePolicy(new JobSchedulePolicy(MaxCatchUpRuns: 4));
        var store = new DispatchStore(first, backlog, DueSchedule(JobMisfirePolicies.FireOnce));
        var count = await CreateDispatcher(store, DatabaseProvider.SqlServer).ProcessDueAsync(3);
        Assert.AreEqual(3, count);
        CollectionAssert.AreEqual(new[] { 1, 2 }, store.AdvancedCounts);
        var latest = Now.AddSeconds(-20);
        CollectionAssert.AreEqual(new[] { latest, latest.AddMinutes(-1), latest }, store.ScheduledTimes);
        Assert.AreEqual(latest.AddMinutes(1), store.AdvancedNextExecutionAtUtc);
    }

    [TestMethod]
    public async Task CatchUp_StartupTriggerCreatesOnlyOneAndKeepsFutureCursor()
    {
        var schedule = DueSchedule(JobMisfirePolicies.FireOnce);
        schedule.NextExecutionAtUtc = Now.AddMinutes(2);
        schedule.StartupGeneration = 0;
        schedule.SchedulePolicyJson = JobRunOptions.StorePolicy(new JobSchedulePolicy(RunOnStart: true, MaxCatchUpRuns: 3));
        var store = new DispatchStore(schedule);
        var count = await CreateDispatcher(store, DatabaseProvider.MySql).ProcessDueAsync(10, startupGeneration: 1);
        Assert.AreEqual(1, count);
        Assert.AreEqual(Now, store.ScheduledTimes.Single());
        Assert.AreEqual(schedule.NextExecutionAtUtc, store.AdvancedNextExecutionAtUtc);
    }

    [TestMethod]
    public async Task CatchUp_UsesConfiguredLimitWhenBatchHasRoom()
    {
        var schedule = DueSchedule(JobMisfirePolicies.FireOnce);
        schedule.NextExecutionAtUtc = Now.AddMinutes(-5).AddSeconds(-20);
        schedule.SchedulePolicyJson = JobRunOptions.StorePolicy(new JobSchedulePolicy(MaxCatchUpRuns: 3));
        var store = new DispatchStore(schedule);
        Assert.AreEqual(3, await CreateDispatcher(store, DatabaseProvider.SqlServer).ProcessDueAsync(10));
        Assert.AreEqual(3, store.AdvancedCounts.Single());
        Assert.AreEqual(Now.AddSeconds(-20), store.ScheduledTimes.Last());
    }

    [TestMethod]
    public async Task ExcludedDate_SuppressesStartupAndKeepsFutureCursor()
    {
        var schedule = DueSchedule(JobMisfirePolicies.FireOnce);
        schedule.NextExecutionAtUtc = Now.AddDays(1);
        schedule.StartupGeneration = 0;
        schedule.SchedulePolicyJson = JobRunOptions.StorePolicy(new JobSchedulePolicy(
            RunOnStart: true, ExcludedDates: ["2026-07-31"]));
        var store = new DispatchStore(schedule);
        Assert.AreEqual(0, await CreateDispatcher(store, DatabaseProvider.SqlServer).ProcessDueAsync(10, startupGeneration: 1));
        Assert.AreEqual(0, store.AdvancedCounts.Single());
        Assert.AreEqual(schedule.NextExecutionAtUtc, store.AdvancedNextExecutionAtUtc);
    }

    [TestMethod]
    [DataRow(2L, 0)]
    [DataRow(1L, 1)]
    public async Task ProcessDueAsync_UsesDefinitionConcurrencyLimit(long active, int expected)
    {
        var schedule = DueSchedule(JobMisfirePolicies.FireOnce);
        schedule.AllowConcurrentExecutions = true;
        schedule.MaxConcurrentExecutions = 2;
        var store = new DispatchStore(schedule) { ActiveExecutions = active };
        Assert.AreEqual(expected, await CreateDispatcher(store, DatabaseProvider.SqlServer).ProcessDueAsync(5));
        Assert.AreEqual(expected, store.AdvancedCounts.Single());
        Assert.AreEqual(Now.AddSeconds(40), store.AdvancedNextExecutionAtUtc);
    }

    [TestMethod]
    [DataRow(DatabaseProvider.SqlServer)]
    [DataRow(DatabaseProvider.MySql)]
    public async Task Shared_definitions_reuse_running_count_only_inside_the_current_dispatch(DatabaseProvider provider)
    {
        var first = DueSchedule(JobMisfirePolicies.FireOnce);
        var second = DueSchedule(JobMisfirePolicies.FireOnce);
        second.Id = Guid.CreateVersion7();
        var third = DueSchedule(JobMisfirePolicies.FireOnce);
        third.Id = Guid.CreateVersion7();
        third.JobDefinitionId = Guid.CreateVersion7();
        var store = new DispatchStore(first, second, third);
        var dispatcher = CreateDispatcher(store, provider);
        Assert.AreEqual(3, await dispatcher.ProcessDueAsync(5));
        Assert.AreEqual(2, store.RunningReads);
        Assert.HasCount(3, store.CreatedExecutionIds);
        store.ActiveExecutions = 1;
        Assert.AreEqual(0, await dispatcher.ProcessDueAsync(5));
        Assert.AreEqual(4, store.RunningReads);
    }

    private static JobScheduleDispatcher CreateDispatcher(
        DispatchStore store,
        DatabaseProvider provider) =>
        new(
            store,
            store,
            store,
            Options.Create(new DatabaseOptions { Provider = provider }),
            new FixedClock(Now),
            new FixedIdGenerator(ExecutionId));

    private static JobScheduleRecord DueSchedule(string misfirePolicy) =>
        new()
        {
            Id = ScheduleId,
            JobDefinitionId = DefinitionId,
            TriggerKind = JobTriggerKinds.Cron,
            CronExpression = "* * * * *",
            TimeZoneId = "UTC",
            MisfirePolicy = misfirePolicy,
            IsEnabled = true,
            NextExecutionAtUtc =
                new DateTimeOffset(2026, 7, 31, 0, 5, 0, TimeSpan.Zero),
            CreatedAtUtc = Now.AddDays(-1),
            CreatedByUserId = Guid.CreateVersion7(),
            Version = 4,
        };

    private sealed class DispatchStore(params JobScheduleRecord[] schedules)
        : IQueryExecutor, ICommandExecutor, ICommandTransaction
    {
        private bool _transactionActive;

        public SqlStatement? QueryStatement { get; private set; }

        public int? ObservedBatchSize { get; private set; }

        public int TransactionCount { get; private set; }

        public List<string> CommandNames { get; } = [];

        public Guid? ExecutionId { get; private set; }

        public Guid? ExecutionScheduleId { get; private set; }

        public DateTimeOffset? ExecutionScheduledForUtc { get; private set; }

        public DateTimeOffset? AdvancedNextExecutionAtUtc { get; private set; }

        public List<DateTimeOffset> ScheduledTimes { get; } = [];

        public List<int> AdvancedCounts { get; } = [];

        public int AdvanceAffectedRows { get; init; } = 1;
        public HashSet<Guid> CreatedExecutionIds { get; } = [];
        public long ActiveExecutions { get; set; }
        public int RunningReads { get; private set; }

        public bool RollbackObserved { get; private set; }

        public Task<T?> QuerySingleOrDefaultAsync<T>(
            SqlStatement statement,
            object? parameters = null,
            CancellationToken cancellationToken = default)
        {
            if (statement == JobSql.HasActiveRunningForDefinition)
            {
                Assert.IsTrue(_transactionActive);
                cancellationToken.ThrowIfCancellationRequested();
                RunningReads++;
                return Task.FromResult<T?>((T)(object)ActiveExecutions);
            }

            throw new InvalidOperationException(
                $"Unexpected query '{statement.Name}'.");
        }

        public Task<IReadOnlyList<T>> QueryAsync<T>(
            SqlStatement statement,
            object? parameters = null,
            CancellationToken cancellationToken = default)
        {
            Assert.IsTrue(_transactionActive);
            QueryStatement = statement;
            ObservedBatchSize = ReadSqlParameter<int>(parameters, "BatchSize");
            return Task.FromResult<IReadOnlyList<T>>(
                schedules.Cast<T>().ToArray());
        }

        public Task<int> ExecuteAsync(
            SqlStatement statement,
            object? parameters = null,
            CancellationToken cancellationToken = default)
        {
            Assert.IsTrue(_transactionActive);
            CommandNames.Add(statement.Name);
            var values = ReadSqlParameters(parameters);
            if (statement == JobSql.InsertScheduledExecution)
            {
                ExecutionId = (Guid?)values["Id"];
                Assert.IsTrue(CreatedExecutionIds.Add(ExecutionId!.Value));
                ExecutionScheduleId = (Guid?)values["JobScheduleId"];
                ExecutionScheduledForUtc =
                    (DateTimeOffset?)values["ScheduledForUtc"];
                ScheduledTimes.Add(ExecutionScheduledForUtc!.Value);
                return Task.FromResult(1);
            }

            if (statement == JobSql.AdvanceSchedule)
            {
                AdvancedCounts.Add((int)values["CreatedRuns"]!);
                AdvancedNextExecutionAtUtc =
                    (DateTimeOffset?)values["NextExecutionAtUtc"];
                return Task.FromResult(AdvanceAffectedRows);
            }

            throw new InvalidOperationException(
                $"Unexpected command '{statement.Name}'.");
        }

        public async Task<T> ExecuteAsync<T>(
            Func<CancellationToken, Task<T>> action,
            CancellationToken cancellationToken)
        {
            TransactionCount++;
            _transactionActive = true;
            try
            {
                return await action(cancellationToken);
            }
            catch
            {
                RollbackObserved = true;
                throw;
            }
            finally
            {
                _transactionActive = false;
            }
        }
    }

    private sealed class FixedClock(DateTimeOffset utcNow) : IClock
    {
        public DateTimeOffset UtcNow => utcNow;
    }

    private sealed class FixedIdGenerator(Guid id) : IIdGenerator
    {
        private bool _first = true;
        public Guid NewId()
        {
            if (!_first) return Guid.CreateVersion7();
            _first = false;
            return id;
        }
    }
}
