using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using Full.NET.Abstractions.Tenancy;
using Full.NET.Data.Abstractions;
using Full.NET.IntegrationTests.Api;
using Full.NET.IntegrationTests.Data;
using Full.NET.Modules.Jobs.Contracts;
using Full.NET.Modules.Jobs.Execution;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;

namespace Full.NET.IntegrationTests.Jobs;

/// <summary>验证同一定义的运行名额由数据库在不同 Worker 事务之间共同维护。</summary>
[TestClass]
[DoNotParallelize]
public sealed class JobsConcurrencyLimitTests
{
    [TestMethod]
    [DataRow(DatabaseProvider.SqlServer)]
    [DataRow(DatabaseProvider.MySql)]
    [DataRow(DatabaseProvider.PostgreSql)]
    [DataRow(DatabaseProvider.Oracle)]
    public async Task ConcurrentWorkers_RespectDefinitionLimitAndReleaseCapacity(DatabaseProvider provider)
    {
        using var deadline = new CancellationTokenSource(TimeSpan.FromMinutes(6));
        var token = deadline.Token;
        await using var additional = provider is DatabaseProvider.PostgreSql or DatabaseProvider.Oracle
            ? await AdditionalDatabaseFixture.StartAsync(provider, token) : null;
        var database = additional?.ConnectionString ?? (provider == DatabaseProvider.SqlServer
            ? await SharedDatabaseFixture.CreateSqlServerDatabaseAsync()
            : await SharedDatabaseFixture.CreateMySqlDatabaseAsync());
        var handler = new GatedPing();
        await using var factory = new FullNetApiFactory(provider, database, configureTestServices: services =>
        {
            services.RemoveAll<IJobHandlerExecutor>();
            services.AddSingleton<IJobHandlerExecutor>(handler);
        });
        await factory.InitializeAsync(token, useSchemaTemplate: additional is null);
        using var client = factory.CreateClientForHost("localhost");
        var actor = await factory.CreateHostIdentityAsync("jobs-limit-" + Guid.NewGuid().ToString("N"),
            [HostJobPermissions.DefinitionsCreate, HostJobPermissions.DefinitionsRead,
             HostJobPermissions.DefinitionsUpdate], token);
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", actor.AccessToken);
        const string path = "/api/v1/jobs/host-definitions";
        var request = new CreateHostJobDefinitionRequest("limit.test", JobHandlerKinds.Ping, null,
            "concurrency limit", null, null, AllowConcurrentExecutions: true, MaxConcurrentExecutions: 2);
        foreach (var invalid in new[] { request with { MaxConcurrentExecutions = 1 },
                     request with { MaxConcurrentExecutions = 65 }, request with { AllowConcurrentExecutions = false } })
        {
            using var rejected = await client.PostAsJsonAsync(path, invalid, token);
            Assert.AreEqual(HttpStatusCode.BadRequest, rejected.StatusCode);
        }
        using var response = await client.PostAsJsonAsync(path, request, token);
        Assert.AreEqual(HttpStatusCode.Created, response.StatusCode);
        var job = await response.Content.ReadFromJsonAsync<HostJobDefinitionResponse>(token);
        Assert.IsNotNull(job);
        Assert.AreEqual(2, job.MaxConcurrentExecutions);

        await using var setup = factory.Services.CreateAsyncScope();
        setup.ServiceProvider.GetRequiredService<CurrentTenantAccessor>().SetHost();
        var command = setup.ServiceProvider.GetRequiredService<ICommandExecutor>();
        var insert = new SqlStatement("test.jobs.seed_for_concurrency_limit",
            """
            INSERT INTO fn_jobs_execution (Id, JobDefinitionId, Status, TriggerKind, CreatedAtUtc, AttemptCount)
            VALUES (@Id, @Job, 'pending', 'manual', @Now, 0)
            """, SqlDataScope.HostOnly);
        var now = DateTimeOffset.UtcNow;
        var executionIds = new Guid[4];
        for (var i = 0; i < 4; i++)
        {
            executionIds[i] = Guid.CreateVersion7();
            await command.ExecuteAsync(insert, new { Id = executionIds[i], Job = job.Id, Now = now.AddMilliseconds(i) }, token);
        }

        var start = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var skipped = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var emptyWorkers = 0;
        async Task<int> RunWorkerAsync(int size)
        {
            await start.Task.WaitAsync(token);
            await using var scope = factory.Services.CreateAsyncScope();
            var tenant = scope.ServiceProvider.GetRequiredService<CurrentTenantAccessor>();
            tenant.SetHost();
            try
            {
                var processed = await scope.ServiceProvider.GetRequiredService<JobExecutionRunner>().ProcessPendingAsync(size, token);
                if (processed == 0 && Interlocked.Increment(ref emptyWorkers) == 2) skipped.TrySetResult();
                return processed;
            }
            finally { tenant.Clear(); }
        }

        var workers = Enumerable.Range(0, 4).Select(_ => RunWorkerAsync(1)).ToArray();
        int[] processed;
        start.SetResult();
        try
        {
            await Task.WhenAll(handler.TwoStarted, skipped.Task).WaitAsync(TimeSpan.FromSeconds(25), token);
            Assert.AreEqual(2, handler.Calls);
        }
        finally
        {
            handler.Release();
            processed = await Task.WhenAll(workers);
        }

        Assert.AreEqual(2, processed.Sum());
        // 模拟旧执行已收到取消请求，仍持有有效租约。单批只能领取剩下的一个名额。
        var occupy = new SqlStatement("test.jobs.occupy_cancelling_slot",
            """
            UPDATE fn_jobs_execution SET Status = 'cancelling', LeaseId = @Lease, LeaseExpiresAtUtc = @Expires, FinishedAtUtc = NULL
            WHERE Id = @Id AND TenantId IS NULL AND Status = 'succeeded'
            """, SqlDataScope.HostOnly);
        Assert.AreEqual(1, await command.ExecuteAsync(occupy,
            new { Id = executionIds[0], Lease = Guid.CreateVersion7(), Expires = DateTimeOffset.UtcNow.AddMinutes(3) }, token));
        Assert.AreEqual(1, await RunWorkerAsync(4));
        Assert.AreEqual(1, await RunWorkerAsync(4));
        Assert.AreEqual(4, handler.Calls);

        // 已过期的运行记录仍占原名额，恢复时重新领取这一条，不额外申请名额。
        var expire = new SqlStatement("test.jobs.expire_reserved_slot",
            """
            UPDATE fn_jobs_execution SET Status = 'running', LeaseId = @Lease, LeaseExpiresAtUtc = @Expires, FinishedAtUtc = NULL
            WHERE Id = @Id AND TenantId IS NULL AND Status = 'succeeded'
            """, SqlDataScope.HostOnly);
        Assert.AreEqual(1, await command.ExecuteAsync(expire,
            new { Id = executionIds[1], Lease = Guid.CreateVersion7(), Expires = DateTimeOffset.UtcNow.AddMinutes(-1) }, token));
        Assert.AreEqual(1, await RunWorkerAsync(4));
        Assert.AreEqual(5, handler.Calls);

        var update = new UpdateHostJobDefinitionRequest(job.DisplayName, null, null, JobHandlerKinds.Ping,
            null, false, job.Version);
        using var updated = await client.PutAsJsonAsync($"{path}/{job.Id:D}", update, token);
        Assert.AreEqual(HttpStatusCode.OK, updated.StatusCode);
        var serial = await updated.Content.ReadFromJsonAsync<HostJobDefinitionResponse>(token);
        Assert.IsNotNull(serial);
        Assert.IsFalse(serial.AllowConcurrentExecutions);
        Assert.IsNull(serial.MaxConcurrentExecutions);
    }

    private sealed class GatedPing : IJobHandlerExecutor
    {
        private readonly TaskCompletionSource _twoStarted = new(TaskCreationOptions.RunContinuationsAsynchronously);
        private readonly TaskCompletionSource _release = new(TaskCreationOptions.RunContinuationsAsynchronously);
        private int _calls;

        public string HandlerKind => JobHandlerKinds.Ping;
        public int Calls => Volatile.Read(ref _calls);
        public Task TwoStarted => _twoStarted.Task;
        public void Release() => _release.TrySetResult();

        public Task ExecuteAsync(JobExecutionContext context, CancellationToken cancellationToken)
        {
            if (Interlocked.Increment(ref _calls) == 2) _twoStarted.TrySetResult();
            return _release.Task.WaitAsync(cancellationToken);
        }
    }
}
