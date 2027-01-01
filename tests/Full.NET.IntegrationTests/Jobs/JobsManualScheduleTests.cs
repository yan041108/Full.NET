using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using Full.NET.Abstractions.Tenancy;
using Full.NET.Data.Abstractions;
using Full.NET.IntegrationTests.Api;
using Full.NET.Modules.Jobs.Contracts;
using Full.NET.Modules.Jobs.Execution;
using Full.NET.Modules.Jobs.Persistence;
using Microsoft.Extensions.DependencyInjection;

namespace Full.NET.IntegrationTests.Jobs;

/// <summary>通过真实 Host API 验证手动派发的权限、幂等、策略快照与自动调度的隔离。</summary>
[TestClass]
public sealed class JobsManualScheduleTests
{
    [TestMethod]
    [DataRow(DatabaseProvider.SqlServer)]
    [DataRow(DatabaseProvider.MySql)]
    public async Task Manual_schedule_uses_snapshot_and_never_advances_schedule(DatabaseProvider provider)
    {
        var database = provider == DatabaseProvider.SqlServer
            ? await SharedDatabaseFixture.CreateSqlServerDatabaseAsync()
            : await SharedDatabaseFixture.CreateMySqlDatabaseAsync();
        using var factory = new FullNetApiFactory(provider, database);
        await factory.InitializeAsync();
        using var client = factory.CreateClientForHost("localhost");
        async Task AuthorizeAsync(params string[] permissions)
        {
            var user = await factory.CreateHostIdentityAsync("jobs-" + Guid.NewGuid().ToString("N"), permissions);
            client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", user.AccessToken);
        }
        await AuthorizeAsync(HostJobPermissions.DefinitionsRead, HostJobPermissions.DefinitionsCreate,
            HostJobPermissions.DefinitionsTrigger, HostJobPermissions.SchedulesRead,
            HostJobPermissions.SchedulesCreate, HostJobPermissions.SchedulesPause);
        async Task<Guid> CreateAsync(string key)
        {
            using var response = await client.PostAsJsonAsync("/api/v1/jobs/host-definitions",
                new CreateHostJobDefinitionRequest(key, JobHandlerKinds.Ping, null, key, null, null));
            Assert.AreEqual(HttpStatusCode.Created, response.StatusCode);
            return (await response.Content.ReadFromJsonAsync<HostJobDefinitionResponse>())!.Id;
        }
        var first = await CreateAsync("manual.first");
        var second = await CreateAsync("manual.second");
        using var create = await client.PostAsJsonAsync("/api/v1/jobs/host-schedules",
            new CreateHostJobScheduleRequest(first, JobTriggerKinds.Cron, "0 9 * * *", "UTC", null,
                JobMisfirePolicies.Skip, null, null, null, [second],
                new JobSchedulePolicy(RetryCount: 2, RetryDelaySeconds: 30, ExecutionTimeoutSeconds: 45)));
        Assert.AreEqual(HttpStatusCode.Created, create.StatusCode);
        var schedule = await create.Content.ReadFromJsonAsync<HostJobScheduleResponse>();
        Assert.IsNotNull(schedule);
        var path = $"/api/v1/jobs/host-schedules/{schedule.Id:D}";
        Task<HttpResponseMessage> Trigger(Guid id, int version) => client.PostAsJsonAsync(
            $"{path}/trigger?requestId={id:D}", new ChangeHostJobScheduleStateRequest(version));
        var requestId = Guid.NewGuid();
        using var stale = await Trigger(requestId, schedule.Version + 1);
        Assert.AreEqual(HttpStatusCode.Conflict, stale.StatusCode);
        using var submitted = await Trigger(requestId, schedule.Version);
        Assert.AreEqual(HttpStatusCode.Created, submitted.StatusCode);
        var run = await submitted.Content.ReadFromJsonAsync<HostJobExecutionResponse>();
        Assert.IsNotNull(run);
        Assert.AreEqual(first, run.JobDefinitionId);
        Assert.AreEqual(JobTriggerKinds.Manual, run.TriggerKind);
        Assert.IsNull(run.JobScheduleId);
        Assert.AreEqual(2, run.ChainLength);

        await using var scope = factory.Services.CreateAsyncScope();
        scope.ServiceProvider.GetRequiredService<CurrentTenantAccessor>().SetHost();
        var stored = await scope.ServiceProvider.GetRequiredService<IQueryExecutor>()
            .QuerySingleOrDefaultAsync<JobExecutionRecord>(JobSql.FindExecutionById,
                JobsSqlParameters.Create(("Id", run.Id)), CancellationToken.None);
        Assert.IsNotNull(stored);
        Assert.AreEqual(new JobRunOptions(null, 2, 30, 45), JobRunOptions.Read(stored));
        var runner = scope.ServiceProvider.GetRequiredService<JobExecutionRunner>();
        await runner.ProcessPendingAsync(1, CancellationToken.None);
        await runner.ProcessPendingAsync(1, CancellationToken.None);
        var after = await client.GetFromJsonAsync<HostJobScheduleResponse>(path);
        Assert.IsNotNull(after);
        Assert.AreEqual(schedule.Version, after.Version);
        Assert.AreEqual(schedule.NextExecutionAtUtc, after.NextExecutionAtUtc);
        Assert.AreEqual(0L, after.NumberOfRuns);
        Assert.AreEqual(0L, after.NumberOfErrors);
        using var pause = await client.PostAsJsonAsync(path + "/pause", new ChangeHostJobScheduleStateRequest(schedule.Version));
        Assert.AreEqual(HttpStatusCode.OK, pause.StatusCode);
        var paused = await pause.Content.ReadFromJsonAsync<HostJobScheduleResponse>();
        Assert.IsNotNull(paused);
        using var rejected = await Trigger(Guid.NewGuid(), paused.Version);
        Assert.AreEqual(HttpStatusCode.BadRequest, rejected.StatusCode);
        using var replay = await Trigger(requestId, schedule.Version);
        Assert.AreEqual(HttpStatusCode.Created, replay.StatusCode);
        var result = await replay.Content.ReadFromJsonAsync<HostJobExecutionResponse>();
        Assert.IsNotNull(result);
        Assert.AreEqual(run.Id, result.Id);
        Assert.AreEqual(JobExecutionStatuses.Succeeded, result.Status);
        using var conflict = await Trigger(requestId, paused.Version);
        Assert.AreEqual(HttpStatusCode.Conflict, conflict.StatusCode);
        foreach (var permission in new[] { HostJobPermissions.DefinitionsTrigger, HostJobPermissions.SchedulesRead })
        {
            await AuthorizeAsync(permission);
            using var denied = await Trigger(Guid.NewGuid(), paused.Version);
            Assert.AreEqual(HttpStatusCode.Forbidden, denied.StatusCode);
        }
    }
}
