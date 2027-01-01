using System.Collections.Concurrent;
using Full.NET.Abstractions.Ids;
using Full.NET.Abstractions.Messaging;
using Full.NET.Abstractions.Results;
using Full.NET.Abstractions.Tenancy;
using Full.NET.Abstractions.Time;
using Full.NET.Data.Abstractions;
using Full.NET.IntegrationTests.Api;
using Full.NET.IntegrationTests.Data;
using Full.NET.Modules.Jobs.Contracts;
using Full.NET.Modules.Jobs.Execution;
using Full.NET.Modules.Jobs.Features.ManageHostJobDefinitions;
using Full.NET.Modules.Jobs.Features.ManageHostJobExecutions;
using Full.NET.Modules.Jobs.Features.ManageHostJobSchedules;
using Full.NET.Modules.Jobs.Persistence;
using Full.NET.Modules.Jobs.Scheduling;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;

namespace Full.NET.IntegrationTests.Jobs;

[TestClass]
[DoNotParallelize]
public sealed class JobsProviderDatabaseTests
{
    [TestMethod]
    [DataRow(DatabaseProvider.SqlServer)]
    [DataRow(DatabaseProvider.MySql)]
    [DataRow(DatabaseProvider.PostgreSql)]
    [DataRow(DatabaseProvider.Oracle)]
    public async Task Jobs_dispatch_and_claim_preserve_queue_boundaries(DatabaseProvider provider)
    {
        using var deadline = new CancellationTokenSource(TimeSpan.FromMinutes(7));
        var token = deadline.Token;
        await using var extra = provider is DatabaseProvider.PostgreSql or DatabaseProvider.Oracle
            ? await AdditionalDatabaseFixture.StartAsync(provider, token) : null;
        var connection = provider switch
        {
            DatabaseProvider.SqlServer => await SharedDatabaseFixture.CreateSqlServerDatabaseAsync(),
            DatabaseProvider.MySql => await SharedDatabaseFixture.CreateMySqlDatabaseAsync(),
            _ => extra!.ConnectionString,
        };
        await using var factory = new FullNetApiFactory(provider, connection);
        await factory.InitializeAsync(token, useSchemaTemplate: false);
        await new JobsProviderDatabaseScenario().VerifyAsync(factory.Services, token);
    }
}

/// <summary>六库共用任务生命周期，并在分布式库持有首屏锁验证跨轮续扫。</summary>
internal sealed class JobsProviderDatabaseScenario : IClock
{
    private readonly Guid _definition = Guid.CreateVersion7();
    private readonly Guid _limited = Guid.CreateVersion7();
    private readonly Guid _actor = Guid.CreateVersion7();
    private readonly Guid _futureRetry = Guid.CreateVersion7();
    private readonly Guid _staleHeartbeat = Guid.CreateVersion7();
    private readonly RecordingHandler _handler = new();
    private readonly IOptions<JobsWorkerOptions> _worker = Options.Create(new JobsWorkerOptions { MaxConcurrency = 1 });
    public DateTimeOffset UtcNow { get; private set; } = new(2025, 1, 1, 12, 0, 0, TimeSpan.Zero);

    internal async Task VerifyAsync(IServiceProvider services, CancellationToken token)
    {
        await using var scope = services.CreateAsyncScope();
        var sp = scope.ServiceProvider;
        var query = sp.GetRequiredService<IQueryExecutor>();
        var commands = sp.GetRequiredService<ICommandExecutor>();
        var transaction = sp.GetRequiredService<ICommandTransaction>();
        var database = sp.GetRequiredService<IOptions<DatabaseOptions>>();
        var ids = sp.GetRequiredService<IIdGenerator>();
        sp.GetRequiredService<ICurrentTenantContextWriter>().SetHost();
        var distributed = database.Value.Provider is DatabaseProvider.TiDb or DatabaseProvider.OceanBase;
        await SeedDefinitionAsync(commands, _definition, "jobs.dialect.normal", null, token);
        await SeedDefinitionAsync(commands, _limited, "jobs.dialect.limited", 2, token);

        var definitions = new HostJobDefinitionQueryService(query, database);
        var page = Read(await definitions.ListAsync(1, 1, token, new HostJobDefinitionListFilter(JobKey: "jobs.dialect")));
        Assert.AreEqual(2L, page.Total);
        Assert.HasCount(1, page.Items);
        Assert.IsEmpty(Read(await definitions.ListAsync(int.MaxValue, 100, token,
            new HostJobDefinitionListFilter(JobKey: "jobs.dialect"))).Items);

        var dispatcher = new JobScheduleDispatcher(query, commands, transaction, database, this, ids);
        var schedules = await SeedSchedulesAsync(commands, distributed ? 17 : 1, token);
        var scheduleQuery = new HostJobScheduleService(query, commands, transaction, this, ids, database);
        var list = Read(await scheduleQuery.ListAsync(1, 1, _definition, null, true, "one_time", token));
        Assert.AreEqual((long)schedules.Length, list.Total);
        Assert.IsEmpty(Read(await scheduleQuery.ListAsync(int.MaxValue, 200, _definition, null, true, "one_time", token)).Items);

        if (distributed)
        {
            var scan = new JobsQueueScanState();
            await WhileLockedAsync(services, "fn_jobs_schedule", schedules[..^1], async ct =>
            {
                Assert.AreEqual(0, await dispatcher.ProcessDueAsync(1, ct, scan: scan));
                Assert.IsNotNull(scan.Position);
                Assert.AreEqual(1, await dispatcher.ProcessDueAsync(1, ct, scan: scan));
                return true;
            }, token);
        }
        else
        {
            Assert.AreEqual(1, await dispatcher.ProcessDueAsync(1, token));
            Assert.AreEqual(0, await dispatcher.ProcessDueAsync(1, token));
        }

        var backlog = new JobsBacklogReader(query, database);
        var snapshot = await backlog.ReadAsync(UtcNow, token);
        Assert.AreEqual(1L, snapshot.PendingCount);
        var executions = new HostJobExecutionQueryService(query, commands, transaction, this, database);
        var scheduled = Read(await executions.ListAsync(1, 10, null, schedules[^1], "queued", null, null, token)).Items.Single();
        Assert.AreEqual(schedules[^1], scheduled.JobScheduleId);
        Assert.AreEqual(1, await RunAsync(services, 1, token));
        Assert.AreEqual(JobExecutionStatuses.Succeeded, Read(await executions.GetByIdAsync(scheduled.Id, token)).Status);

        // 延迟重试即使排序更靠前，也不能被当前轮次领取。
        await SeedExecutionAsync(commands, _futureRetry, _definition, UtcNow.AddHours(-4), token, retry: UtcNow.AddHours(1));
        if (distributed)
        {
            var locked = Enumerable.Range(0, 16).Select(_ => Guid.CreateVersion7()).ToArray();
            for (var index = 0; index < locked.Length; index++)
                await SeedExecutionAsync(commands, locked[index], _definition, UtcNow.AddMinutes(-30).AddSeconds(index), token);
            var eligible = Guid.CreateVersion7();
            await SeedExecutionAsync(commands, eligible, _definition, UtcNow.AddMinutes(-20), token);
            var scan = new JobsQueueScanState();
            await WhileLockedAsync(services, "fn_jobs_execution", locked, async ct =>
            {
                Assert.AreEqual(0, await RunAsync(services, 1, ct, scan));
                Assert.IsNotNull(scan.Position);
                Assert.AreEqual(1, await RunAsync(services, 1, ct, scan));
                Assert.IsTrue(_handler.Deliveries.ContainsKey(eligible));
                return true;
            }, token);
            var workers = await Task.WhenAll(RunAsync(services, 50, token), RunAsync(services, 50, token));
            Assert.AreEqual(locked.Length, workers.Sum());
            foreach (var id in locked) Assert.AreEqual(1, _handler.Deliveries[id]);
        }

        await VerifyConcurrentLimitAsync(services, commands, token);
        var expired = Guid.CreateVersion7();
        await SeedExecutionAsync(commands, expired, _definition, UtcNow.AddMinutes(-5), token, leased: true);
        Assert.AreEqual(1, await RunAsync(services, 1, token));
        var ready = Read(await executions.GetByIdAsync(expired, token));
        Assert.AreEqual(JobExecutionStatuses.Succeeded, ready.Status);
        Assert.AreEqual(2, ready.AttemptCount);
        Assert.AreEqual(JobExecutionStatuses.Pending, Read(await executions.GetByIdAsync(_futureRetry, token)).Status);
        Assert.IsEmpty(Read(await executions.ListAsync(int.MaxValue, 100, _definition, null, null, null, null, token)).Items);

        await VerifyHeartbeatAsync(services, commands, query, database, token);
        Assert.IsTrue((await executions.ClearAsync(_definition, token)).IsSuccess);
        Assert.AreEqual(JobExecutionStatuses.Pending, Read(await executions.GetByIdAsync(_futureRetry, token)).Status);
    }

    private async Task VerifyConcurrentLimitAsync(IServiceProvider services, ICommandExecutor commands, CancellationToken token)
    {
        var jobs = Enumerable.Range(0, 3).Select(_ => Guid.CreateVersion7()).ToArray();
        for (var index = 0; index < jobs.Length; index++)
            await SeedExecutionAsync(commands, jobs[index], _limited, UtcNow.AddMinutes(-10).AddMilliseconds(index), token);

        // 独立事务领取后，两个 Handler 并发等待。第三个 Worker 必须看到共同占用的定义名额。
        var gate = new HandlerGate();
        _handler.Gate = gate;
        var left = RunAsync(services, 1, token);
        var right = RunAsync(services, 1, token);
        try
        {
            await gate.Started.Task.WaitAsync(TimeSpan.FromSeconds(20), token);
            Assert.AreEqual(0, await RunAsync(services, 1, token));
            Assert.IsFalse(_handler.Deliveries.ContainsKey(jobs[2]));
        }
        finally
        {
            gate.Release.TrySetResult();
            await Task.WhenAll(left, right);
            _handler.Gate = null;
        }
        Assert.AreEqual(1, await RunAsync(services, 1, token));
        foreach (var id in jobs) Assert.AreEqual(1, _handler.Deliveries[id]);
    }

    private async Task VerifyHeartbeatAsync(IServiceProvider services, ICommandExecutor commands, IQueryExecutor query,
        IOptions<DatabaseOptions> database, CancellationToken token)
    {
        await commands.ExecuteAsync(new("test.jobs.seed_heartbeat", """
            INSERT INTO fn_jobs_worker_instance (InstanceId, HostProfile, StartedAtUtc, LastHeartbeatAtUtc)
            VALUES (@Id, 'fixture-stale', @Stale, @Stale)
            """, SqlDataScope.HostOnly), new { Id = _staleHeartbeat, Stale = UtcNow.AddDays(-2) }, token);
        var service = new JobWorkerHeartbeatService(services.GetRequiredService<IServiceScopeFactory>(), this, database, _worker);
        await service.UpsertAsync(token);
        UtcNow = UtcNow.AddSeconds(1);
        await service.UpsertAsync(token);
        var count = await query.QuerySingleOrDefaultAsync<long>(new("test.jobs.read_heartbeat",
            "SELECT COUNT(*) FROM fn_jobs_worker_instance WHERE TenantId IS NULL AND LastHeartbeatAtUtc=@Observed",
            SqlDataScope.HostOnly), new { Observed = UtcNow }, token);
        Assert.AreEqual(1L, count);
        Assert.AreEqual(0L, await query.QuerySingleOrDefaultAsync<long>(new("test.jobs.read_stale_heartbeat",
            "SELECT COUNT(*) FROM fn_jobs_worker_instance WHERE TenantId IS NULL AND InstanceId=@Id",
            SqlDataScope.HostOnly), new { Id = _staleHeartbeat }, token));
    }

    private async Task<int> RunAsync(IServiceProvider services, int batchSize, CancellationToken token, JobsQueueScanState? scan = null)
    {
        await using var scope = services.CreateAsyncScope();
        var sp = scope.ServiceProvider;
        sp.GetRequiredService<ICurrentTenantContextWriter>().SetHost();
        var runner = new JobExecutionRunner(sp.GetRequiredService<IQueryExecutor>(), sp.GetRequiredService<ICommandExecutor>(),
            sp.GetRequiredService<ICommandTransaction>(), new JobHandlerKindRegistry([_handler]), this,
            sp.GetRequiredService<IIdGenerator>(), sp.GetRequiredService<IOptions<DatabaseOptions>>(), _worker,
            NullLogger<JobExecutionRunner>.Instance);
        return await runner.ProcessPendingAsync(batchSize, token, scan);
    }

    private static async Task<T> WhileLockedAsync<T>(IServiceProvider services, string table, Guid[] ids,
        Func<CancellationToken, Task<T>> action, CancellationToken token)
    {
        await using var scope = services.CreateAsyncScope();
        var sp = scope.ServiceProvider;
        sp.GetRequiredService<ICurrentTenantContextWriter>().SetHost();
        return await sp.GetRequiredService<ICommandTransaction>().ExecuteAsync(async ct =>
        {
            var query = sp.GetRequiredService<IQueryExecutor>();
            var locked = await query.QueryAsync<Guid>(new("test.jobs.hold_queue_head",
                $"SELECT Id FROM {table} WHERE Id IN @Ids AND TenantId IS NULL FOR UPDATE", SqlDataScope.HostOnly),
                new { Ids = ids }, ct);
            Assert.HasCount(ids.Length, locked);
            return await action(ct).WaitAsync(TimeSpan.FromSeconds(20), ct);
        }, token);
    }

    private Task<int> SeedDefinitionAsync(ICommandExecutor commands, Guid id, string key, int? limit, CancellationToken token) =>
        commands.ExecuteAsync(new("test.jobs.seed_definition", """
            INSERT INTO fn_jobs_definition
                (Id, JobKey, DisplayName, HandlerKind, IsEnabled, AllowConcurrentExecutions,
                 MaxConcurrentExecutions, CreatedAtUtc, CreatedByUserId, Version)
            VALUES (@Id, @Key, 'dialect fixture', 'ping', 1, 1, @Limit, @Now, @Actor, 1)
            """, SqlDataScope.HostOnly), new { Id = id, Key = key, Limit = limit, Now = UtcNow, Actor = _actor }, token);

    private async Task<Guid[]> SeedSchedulesAsync(ICommandExecutor commands, int count, CancellationToken token)
    {
        var ids = Enumerable.Range(0, count).Select(_ => Guid.CreateVersion7()).ToArray();
        for (var index = 0; index < ids.Length; index++)
            await commands.ExecuteAsync(new("test.jobs.seed_schedule",
                """
                INSERT INTO fn_jobs_schedule
                    (Id, JobDefinitionId, TriggerKind, TimeZoneId, OneTimeAtUtc, MisfirePolicy, IsEnabled,
                     NextExecutionAtUtc, CreatedAtUtc, CreatedByUserId, Version)
                VALUES (@Id, @Definition, 'one_time', 'UTC', @Due, 'fire_once', 1, @Due, @Created, @Actor, 1)
                """, SqlDataScope.HostOnly), new { Id = ids[index], Definition = _definition,
                    Due = UtcNow.AddMinutes(-2).AddSeconds(index), Created = UtcNow.AddHours(-1), Actor = _actor }, token);
        return ids;
    }

    private Task<int> SeedExecutionAsync(ICommandExecutor commands, Guid id, Guid job, DateTimeOffset created,
        CancellationToken token, DateTimeOffset? retry = null, bool leased = false) =>
        commands.ExecuteAsync(new("test.jobs.seed_execution", """
            INSERT INTO fn_jobs_execution
                (Id,JobDefinitionId,Status,TriggerKind,CreatedAtUtc,AttemptCount,NextAttemptAtUtc,LeaseId,LeaseExpiresAtUtc)
            VALUES (@Id,@Job,@Status,'manual',@Created,@Attempts,@Retry,@LeaseId,@Expires)
            """, SqlDataScope.HostOnly), new { Id = id, Job = job, Status = leased ? "running" : "pending", Created = created,
                Attempts = leased ? 1 : 0, Retry = retry, LeaseId = leased ? (Guid?)Guid.CreateVersion7() : null,
                Expires = leased ? (DateTimeOffset?)UtcNow.AddMinutes(-1) : null }, token);

    private static T Read<T>(Result<T> result) where T : class
    {
        Assert.IsTrue(result.IsSuccess, result.Error?.Code);
        Assert.IsNotNull(result.Value);
        return result.Value;
    }

    private sealed class HandlerGate
    {
        internal readonly TaskCompletionSource Started = new(TaskCreationOptions.RunContinuationsAsynchronously);
        internal readonly TaskCompletionSource Release = new(TaskCreationOptions.RunContinuationsAsynchronously);
        private int _started;

        internal Task EnterAsync(CancellationToken token)
        {
            if (Interlocked.Increment(ref _started) == 2) Started.TrySetResult();
            return Release.Task.WaitAsync(token);
        }
    }

    private sealed class RecordingHandler : IJobHandlerExecutor
    {
        internal ConcurrentDictionary<Guid, int> Deliveries { get; } = new();
        internal HandlerGate? Gate { get; set; }
        public string HandlerKind => JobHandlerKinds.Ping;

        public Task ExecuteAsync(JobExecutionContext context, CancellationToken cancellationToken)
        {
            Deliveries.AddOrUpdate(context.ExecutionId, 1, (_, count) => count + 1);
            return Gate?.EnterAsync(cancellationToken) ?? Task.CompletedTask;
        }
    }
}
