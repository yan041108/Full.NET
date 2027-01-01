using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using Full.NET.Abstractions.Results;
using Full.NET.Abstractions.Tenancy;
using Full.NET.Data.Abstractions;
using Full.NET.Modules.Jobs.Contracts;
using Full.NET.Modules.Jobs.Scheduling;
using Microsoft.Extensions.DependencyInjection;

namespace Full.NET.IntegrationTests.Api;

public sealed partial class JobsExecutionChainTests
{
    /// <summary>将计划游标推进到过去，在真实提供程序中验收同一触发点的多步执行与失效保护。</summary>
    private static async Task VerifyScheduledAsync(FullNetApiFactory factory, HttpClient client, string admin,
        Guid root, HostJobDefinitionResponse successor, Guid disabledId, Func<Task<int>> process, CancellationToken token)
    {
        const string path = "/api/v1/jobs/host-schedules";
        var request = new CreateHostJobScheduleRequest(root, JobTriggerKinds.Cron, "0 1 * * *", "UTC",
            null, JobMisfirePolicies.FireOnce, null, null, null, [successor.Id]);
        foreach (var ids in new Guid[][] { [root], [disabledId], [successor.Id, successor.Id], [Guid.Empty],
                     [Guid.CreateVersion7()], Enumerable.Range(0, 10).Select(_ => Guid.CreateVersion7()).ToArray() })
        {
            using var denied = await client.PostAsJsonAsync(path, request with { SuccessorIds = ids }, token);
            Assert.AreEqual(HttpStatusCode.BadRequest, denied.StatusCode);
        }
        async Task<HostJobScheduleResponse> CreateAsync(CreateHostJobScheduleRequest input)
        {
            using var response = await client.PostAsJsonAsync(path, input, token);
            Assert.AreEqual(HttpStatusCode.Created, response.StatusCode);
            var schedule = await response.Content.ReadFromJsonAsync<HostJobScheduleResponse>(token);
            Assert.IsNotNull(schedule);
            CollectionAssert.AreEqual(new[] { successor.Id }, schedule.SuccessorIds);
            return schedule;
        }
        async Task DispatchAsync(Guid id)
        {
            await using var scope = factory.Services.CreateAsyncScope();
            var tenant = scope.ServiceProvider.GetRequiredService<CurrentTenantAccessor>();
            tenant.SetHost();
            try
            {
                await scope.ServiceProvider.GetRequiredService<ICommandExecutor>().ExecuteAsync(
                    new SqlStatement("test.jobs.chain_due", """
                        UPDATE fn_jobs_schedule SET NextExecutionAtUtc = @DueAtUtc
                        WHERE TenantId IS NULL AND Id = @Id
                        """, SqlDataScope.HostOnly),
                    new { Id = id, DueAtUtc = DateTimeOffset.UtcNow.AddMinutes(-2) }, token);
                var dispatcher = scope.ServiceProvider.GetRequiredService<JobScheduleDispatcher>();
                const string health = "/api/v1/jobs/host-health";
                var version = (await client.GetFromJsonAsync<HostJobHealthResponse>(health, token))!.Control!.Version;
                using var paused = await client.PutAsJsonAsync(health + "/control",
                    new ChangeHostJobControlRequest("paused", version), token);
                Assert.AreEqual(HttpStatusCode.OK, paused.StatusCode);
                Assert.AreEqual(0, await dispatcher.ProcessDueAsync(10, token));
                using var resumed = await client.PutAsJsonAsync(health + "/control",
                    new ChangeHostJobControlRequest("running", version + 1), token);
                Assert.AreEqual(HttpStatusCode.OK, resumed.StatusCode);
                Assert.AreEqual(1, await dispatcher.ProcessDueAsync(10, token));
                Assert.AreEqual(0, await dispatcher.ProcessDueAsync(10, token));
            }
            finally { tenant.Clear(); }
        }
        async Task<HostJobExecutionResponse[]> RunsAsync(Guid id)
        {
            var page = await client.GetFromJsonAsync<PagedResult<HostJobExecutionResponse>>(
                $"/api/v1/jobs/host-executions?jobScheduleId={id:D}", token);
            return page!.Items.OrderBy(row => row.ChainStep).ToArray();
        }

        var cron = await CreateAsync(request);
        var url = $"{path}/{cron.Id:D}";
        var edit = new UpdateHostJobScheduleRequest(request.TriggerKind, request.CronExpression, "UTC", null,
            request.MisfirePolicy, null, null, null, cron.Version);
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer",
            await factory.CreateHostAccessTokenAsync([HostJobPermissions.SchedulesRead, HostJobPermissions.SchedulesUpdate], token));
        using var forbidden = await client.PutAsJsonAsync(url, edit with { SuccessorIds = [] }, token);
        Assert.AreEqual(HttpStatusCode.Forbidden, forbidden.StatusCode);
        using var preserved = await client.PutAsJsonAsync(url, edit, token);
        Assert.AreEqual(HttpStatusCode.OK, preserved.StatusCode);
        var saved = await preserved.Content.ReadFromJsonAsync<HostJobScheduleResponse>(token);
        CollectionAssert.AreEqual(new[] { successor.Id }, saved!.SuccessorIds);
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", admin);
        using var detached = await client.PutAsJsonAsync(url, edit with { Version = saved.Version, SuccessorIds = [] }, token);
        Assert.AreEqual(HttpStatusCode.OK, detached.StatusCode);
        var single = await detached.Content.ReadFromJsonAsync<HostJobScheduleResponse>(token);
        Assert.IsNull(single!.SuccessorIds);
        using var linked = await client.PutAsJsonAsync(url, edit with { Version = single.Version, SuccessorIds = [successor.Id] }, token);
        Assert.AreEqual(HttpStatusCode.OK, linked.StatusCode);
        var once = await CreateAsync(request with
        {
            TriggerKind = JobTriggerKinds.OneTime, OneTimeAtUtc = DateTimeOffset.UtcNow.AddHours(1), CronExpression = null
        });
        var roots = new HashSet<Guid>();
        foreach (var schedule in new[] { once, cron, cron })
        {
            await DispatchAsync(schedule.Id);
            Assert.AreEqual(1, await process());
            Assert.AreEqual(1, await process());
            Assert.AreEqual(0, await process());
            var rows = await RunsAsync(schedule.Id);
            var head = rows.Single(r => r.ChainStep == 1 && !roots.Contains(r.Id));
            Assert.IsTrue(roots.Add(head.Id));
            var tail = rows.Single(r => r.PreviousExecutionId == head.Id);
            Assert.IsTrue(rows.All(row => row.ChainSteps is null));
            var detail = await client.GetFromJsonAsync<HostJobExecutionResponse>(
                $"/api/v1/jobs/host-executions/{tail.Id:D}", token);
            Assert.AreEqual(head.Id, detail!.ChainSteps![0].ExecutionId);
            Assert.AreEqual(tail.Id, detail.ChainSteps[1].ExecutionId);
            Assert.AreEqual(head.NextExecutionId, tail.Id);
            Assert.AreEqual(head.ScheduledForUtc, tail.ScheduledForUtc);
            Assert.AreEqual(schedule.TriggerKind, head.TriggerKind);
            Assert.AreEqual(JobTriggerKinds.Dependency, tail.TriggerKind);
            Assert.AreEqual(successor.Id, tail.JobDefinitionId);
            Assert.AreEqual(JobExecutionStatuses.Succeeded, tail.Status);
        }
        using var stop = await client.PostAsJsonAsync($"/api/v1/jobs/host-definitions/{successor.Id:D}/disable",
            new DisableHostJobDefinitionRequest(successor.Version), token);
        Assert.IsTrue(stop.IsSuccessStatusCode);
        await DispatchAsync(cron.Id);
        Assert.AreEqual(0, await process());
        var failure = (await RunsAsync(cron.Id)).Single(row => row.Status == JobExecutionStatuses.Failed);
        Assert.AreEqual(0, failure.AttemptCount);
        Assert.AreEqual(JobsErrorCodes.DefinitionDisabled, failure.ErrorMessage);
        var paused = await client.GetFromJsonAsync<HostJobScheduleResponse>(url, token);
        Assert.IsFalse(paused!.IsEnabled);
        Assert.AreEqual(1L, paused.NumberOfErrors);
        using var resume = await client.PostAsJsonAsync(url + "/resume", new ChangeHostJobScheduleStateRequest(paused.Version), token);
        Assert.AreEqual(HttpStatusCode.BadRequest, resume.StatusCode);
    }
}
