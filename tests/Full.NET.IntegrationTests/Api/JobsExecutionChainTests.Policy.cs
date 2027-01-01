using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Full.NET.Abstractions.Results;
using Full.NET.Abstractions.Tenancy;
using Full.NET.IntegrationTests.Jobs;
using Full.NET.Modules.Jobs.Contracts;
using Full.NET.Modules.Jobs.Scheduling;
using Microsoft.Extensions.DependencyInjection;

namespace Full.NET.IntegrationTests.Api;

public sealed partial class JobsExecutionChainTests
{
    /// <summary>真实 HTTP 探针区分定义参数和计划参数，验证部署代次、连续失败暂停及次数上限。</summary>
    private static async Task<Guid> VerifyRuntimePolicyAsync(FullNetApiFactory factory, HttpClient client, Func<Task<int>> process, CancellationToken token)
    {
        const string path = "/api/v1/jobs/host-schedules";
        await using var listener = await JobsHttpHandlerAssertions.LoopbackProbe.StartAsync(token);
        var args = new HttpJobArgs(listener.Url + "/transient", "GET");
        using var created = await client.PostAsJsonAsync("/api/v1/jobs/host-definitions",
            new CreateHostJobDefinitionRequest("jobs.schedule.policy", JobHandlerKinds.Http, args,
                "计划覆盖", null, null, RetryCount: 2, RetryDelaySeconds: 60), token);
        var job = (await created.Content.ReadFromJsonAsync<HostJobDefinitionResponse>(token))!;
        var policy = new JobSchedulePolicy(2, 1, 0, null, true, ExecutionTimeoutSeconds: 17);
        var request = new CreateHostJobScheduleRequest(job.Id, "cron", "@every 3600s", "UTC", null,
            JobMisfirePolicies.FireOnce, null, null, null, Policy: policy, StartPaused: true, Description: "  日终汇总_100%![A]  ");
        foreach (var invalid in new[] { request with { Args = "broken" }, request with { Policy = new(MaxRuns: 0) },
                     request with { Policy = new(ExecutionTimeoutSeconds: 0) }, request with { Policy = new(ExecutionTimeoutSeconds: 86401) },
                     request with { Description = new string('x', 501) }, request with { Description = "a\0b" },
                     request with { Policy = new(MaxTotalFailures: 0) },
                     request with { TriggerKind = JobTriggerKinds.OneTime, OneTimeAtUtc = DateTimeOffset.UtcNow.AddHours(2),
                         CronExpression = null, Policy = new(MaxTotalFailures: 2) },
                     request with { Policy = new(RetryCount: 10) }, request with { CronExpression = "@every 0s" } })
        {
            using var rejected = await client.PostAsJsonAsync(path, invalid, token);
            Assert.AreEqual(HttpStatusCode.BadRequest, rejected.StatusCode);
        }
        using var plan = await client.PostAsJsonAsync(path, request, token);
        Assert.AreEqual(HttpStatusCode.Created, plan.StatusCode, await plan.Content.ReadAsStringAsync(token));
        var schedule = (await plan.Content.ReadFromJsonAsync<HostJobScheduleResponse>(token))!;
        var url = $"{path}/{schedule.Id:D}";

        Task<HttpResponseMessage> ResetAsync(int version) =>
            client.PostAsJsonAsync(url + "/reset-counters", new ChangeHostJobScheduleStateRequest(version), token);
        Assert.AreEqual(policy, schedule.Policy);
        Assert.AreEqual("日终汇总_100%![A]", schedule.Description);
        async Task CheckSearchAsync(string keyword, string? expectedDescription)
        {
            var page = (await client.GetFromJsonAsync<PagedResult<HostJobScheduleResponse>>(
                $"{path}?jobDefinitionId={job.Id:D}&search={Uri.EscapeDataString(keyword)}&page=1&pageSize=1", token))!;
            Assert.AreEqual(expectedDescription is null ? 0L : 1L, page.Total, keyword);
            if (expectedDescription is null) Assert.IsEmpty(page.Items);
            else
            {
                Assert.AreEqual(schedule.Id, page.Items.Single().Id);
                Assert.AreEqual(expectedDescription, page.Items.Single().Description);
            }
        }
        await CheckSearchAsync("  汇总_100%![A]  ", schedule.Description);
        await CheckSearchAsync("@every 3600s", schedule.Description);
        await CheckSearchAsync("日终%汇总", null);
        await CheckSearchAsync("jobs_schedu", null);
        async Task AssertStateAsync(string state, bool included)
        {
            var page = await client.GetFromJsonAsync<PagedResult<HostJobScheduleResponse>>(
                $"{path}?jobDefinitionId={job.Id:D}&state={state}&page=1&pageSize=1", token);
            Assert.IsNotNull(page);
            Assert.AreEqual(included ? 1L : 0L, page.Total, state);
            Assert.AreEqual(included ? 1 : 0, page.Items.Count, state);
            if (included) Assert.AreEqual(schedule.Id, page.Items.Single().Id);
        }
        using var invalidFilter = await client.GetAsync($"{path}?state=invalid", token);
        Assert.AreEqual(HttpStatusCode.BadRequest, invalidFilter.StatusCode);
        Assert.IsFalse(schedule.IsEnabled);
        await AssertStateAsync("paused", true);
        await AssertStateAsync("completed", false);
        await AssertStateAsync("failure_limit", false);
        async Task DispatchAsync(int generation, int expected = 1)
        {
            await using var scope = factory.Services.CreateAsyncScope();
            var tenant = scope.ServiceProvider.GetRequiredService<CurrentTenantAccessor>();
            tenant.SetHost();
            try
            {
                var dispatcher = scope.ServiceProvider.GetRequiredService<JobScheduleDispatcher>();
                var started = DateTimeOffset.UtcNow.AddSeconds(1);
                Assert.AreEqual(expected, await dispatcher.ProcessDueAsync(10, token, generation, started));
                Assert.AreEqual(0, await dispatcher.ProcessDueAsync(10, token, generation, started));
            }
            finally { tenant.Clear(); }
        }
        // 暂停创建必须在首个事务中生效，启动触发也不能抢先入队。
        await DispatchAsync(1, 0);
        using var activated = await client.PostAsJsonAsync(url + "/resume", new ChangeHostJobScheduleStateRequest(schedule.Version), token);
        Assert.AreEqual(HttpStatusCode.OK, activated.StatusCode);
        await AssertStateAsync("enabled", true);
        await AssertStateAsync("paused", false);
        await DispatchAsync(1);
        Assert.AreEqual(1, await process());
        var paused = (await client.GetFromJsonAsync<HostJobScheduleResponse>(url, token))!;
        Assert.IsFalse(paused.IsEnabled);
        Assert.AreEqual(1, paused.FailureStreak);
        await AssertStateAsync("failure_limit", true);
        await AssertStateAsync("paused", true);
        Assert.AreEqual(1L, paused.NumberOfErrors);
        var successArgs = JsonSerializer.Serialize(args with { Url = listener.Url + "/ok" });
        using var edit = await client.PutAsJsonAsync(url, new UpdateHostJobScheduleRequest("cron", "0 0 1 * * *", "UTC",
            null, request.MisfirePolicy, null, null, successArgs, paused.Version, Policy: policy, Description: new string('测', 500)), token);
        Assert.AreEqual(HttpStatusCode.OK, edit.StatusCode, await edit.Content.ReadAsStringAsync(token));
        var updated = (await edit.Content.ReadFromJsonAsync<HostJobScheduleResponse>(token))!;
        Assert.AreEqual(new string('测', 500), updated.Description);
        await CheckSearchAsync("日终汇总", null);
        await CheckSearchAsync("测测", updated.Description);
        using var resumed = await client.PostAsJsonAsync(url + "/resume", new ChangeHostJobScheduleStateRequest(updated.Version), token);
        Assert.AreEqual(HttpStatusCode.OK, resumed.StatusCode);
        await DispatchAsync(2);
        // 次数达到上限时已停止调度，但未完成的执行仍可能回写失败数。
        var pending = (await client.GetFromJsonAsync<HostJobScheduleResponse>(url, token))!;
        using var busy = await ResetAsync(pending.Version);
        Assert.AreEqual(HttpStatusCode.Conflict, busy.StatusCode);
        Assert.AreEqual(1, await process());
        var finished = (await client.GetFromJsonAsync<HostJobScheduleResponse>(url, token))!;
        Assert.AreEqual(2L, finished.NumberOfRuns);
        Assert.AreEqual(0, finished.FailureStreak);
        Assert.IsNotNull(finished.CompletedAtUtc);
        await AssertStateAsync("completed", true);
        await AssertStateAsync("paused", false);
        await AssertStateAsync("failure_limit", false);
        Assert.IsNull(finished.NextExecutionAtUtc);
        var admin = client.DefaultRequestHeaders.Authorization;
        client.DefaultRequestHeaders.Authorization = new("Bearer",
            await factory.CreateHostAccessTokenAsync([HostJobPermissions.SchedulesUpdate], token));
        using var denied = await ResetAsync(finished.Version);
        Assert.AreEqual(HttpStatusCode.Forbidden, denied.StatusCode);
        client.DefaultRequestHeaders.Authorization = admin;
        using var reset = await ResetAsync(finished.Version);
        Assert.AreEqual(HttpStatusCode.OK, reset.StatusCode, await reset.Content.ReadAsStringAsync(token));
        var cleared = (await reset.Content.ReadFromJsonAsync<HostJobScheduleResponse>(token))!;
        Assert.IsFalse(cleared.IsEnabled);
        Assert.IsNull(cleared.CompletedAtUtc);
        Assert.IsNull(cleared.NextExecutionAtUtc);
        Assert.AreEqual(0L, cleared.NumberOfRuns);
        Assert.AreEqual(0L, cleared.NumberOfErrors);
        Assert.AreEqual(0, cleared.FailureStreak);
        Assert.AreEqual(finished.LastExecutionAtUtc, cleared.LastExecutionAtUtc);
        Assert.AreEqual(policy, cleared.Policy);
        Assert.AreEqual(updated.Description, cleared.Description);
        Assert.AreEqual(finished.Version + 1, cleared.Version);
        using var stale = await ResetAsync(finished.Version);
        Assert.AreEqual(HttpStatusCode.Conflict, stale.StatusCode);
        await AssertStateAsync("paused", true);
        using var restarted = await client.PostAsJsonAsync(url + "/resume", new ChangeHostJobScheduleStateRequest(cleared.Version), token);
        Assert.AreEqual(HttpStatusCode.OK, restarted.StatusCode);
        var enabled = (await restarted.Content.ReadFromJsonAsync<HostJobScheduleResponse>(token))!;
        using var live = await ResetAsync(enabled.Version);
        Assert.AreEqual(HttpStatusCode.BadRequest, live.StatusCode);
        await DispatchAsync(2, 0);
        var rows = (await client.GetFromJsonAsync<PagedResult<HostJobExecutionResponse>>(
            $"/api/v1/jobs/host-executions?jobScheduleId={schedule.Id:D}", token))!.Items;
        Assert.AreEqual(2, rows.Count);
        Assert.IsTrue(rows.Any(r => r.Status == "succeeded"));
        var failed = rows.Single(r => r.Status == "failed");
        var detail = (await client.GetFromJsonAsync<HostJobExecutionResponse>($"/api/v1/jobs/host-executions/{failed.Id:D}", token))!;
        Assert.AreEqual(1, detail.Attempts!.Length);
        Assert.AreEqual("failed", detail.Attempts[0].Status);
        Assert.IsNotNull(detail.Attempts[0].ErrorCode);

        // 失败、成功、再失败。成功清连续计数，累计计数跨越成功轮次。
        var limits = new JobSchedulePolicy(MaxConsecutiveFailures: 3, MaxTotalFailures: 2, RetryCount: 0, RunOnStart: true);
        async Task<HttpResponseMessage> SetLimitsAsync(int version, string? overrideArgs, int maxErrors) =>
            await client.PutAsJsonAsync(url, new UpdateHostJobScheduleRequest("cron", "@every 3600s", "UTC",
                null, request.MisfirePolicy, null, null, overrideArgs, version,
                Policy: limits with { MaxTotalFailures = maxErrors }, Description: "   "), token);
        var current = enabled;
        for (var generation = 3; generation <= 5; generation++)
        {
            using var changed = await SetLimitsAsync(current.Version, generation == 4 ? successArgs : null, 2);
            Assert.AreEqual(HttpStatusCode.OK, changed.StatusCode, await changed.Content.ReadAsStringAsync(token));
            await DispatchAsync(generation);
            Assert.AreEqual(1, await process());
            current = (await client.GetFromJsonAsync<HostJobScheduleResponse>(url, token))!;
            Assert.AreEqual(limits, current.Policy);
            Assert.IsNull(current.Description);
            Assert.AreEqual(generation == 5 ? 2L : 1L, current.NumberOfErrors);
            Assert.AreEqual(generation == 4 ? 0 : 1, current.FailureStreak);
            Assert.AreEqual(generation < 5, current.IsEnabled);
            await AssertStateAsync("failure_limit", generation == 5);
        }
        await DispatchAsync(6, 0);
        var version = new ChangeHostJobScheduleStateRequest(current.Version);
        using var blocked = await client.PostAsJsonAsync(url + "/resume", version, token);
        Assert.AreEqual(HttpStatusCode.BadRequest, blocked.StatusCode);
        using var batch = await client.PostAsJsonAsync(path + "/batch-resume",
            new BatchChangeHostJobScheduleStateRequest([new(schedule.Id, current.Version)]), token);
        Assert.AreEqual(HttpStatusCode.OK, batch.StatusCode);
        var report = (await batch.Content.ReadFromJsonAsync<BatchChangeHostJobScheduleStateResponse>(token))!;
        Assert.AreEqual(0, report.SucceededCount);
        Assert.AreEqual(JobsErrorCodes.ScheduleValidationFailed, report.Results.Single().ErrorCode);
        using var unchanged = await SetLimitsAsync(current.Version, null, 2);
        Assert.AreEqual(HttpStatusCode.BadRequest, unchanged.StatusCode);
        using var raised = await SetLimitsAsync(current.Version, null, 3);
        Assert.AreEqual(HttpStatusCode.OK, raised.StatusCode);
        await AssertStateAsync("failure_limit", false);
        var adjusted = (await raised.Content.ReadFromJsonAsync<HostJobScheduleResponse>(token))!;
        Assert.IsFalse(adjusted.IsEnabled);
        using var resumeRaised = await client.PostAsJsonAsync(url + "/resume", new ChangeHostJobScheduleStateRequest(adjusted.Version), token);
        Assert.AreEqual(HttpStatusCode.OK, resumeRaised.StatusCode);
        await DispatchAsync(6);
        Assert.AreEqual(1, await process());
        var stopped = (await client.GetFromJsonAsync<HostJobScheduleResponse>(url, token))!;
        Assert.AreEqual(3L, stopped.NumberOfErrors);
        Assert.IsFalse(stopped.IsEnabled);
        using var resetLimit = await ResetAsync(stopped.Version);
        Assert.AreEqual(HttpStatusCode.OK, resetLimit.StatusCode);
        await AssertStateAsync("failure_limit", false);
        var fresh = (await resetLimit.Content.ReadFromJsonAsync<HostJobScheduleResponse>(token))!;
        Assert.AreEqual(0L, fresh.NumberOfErrors);
        Assert.AreEqual(3, fresh.Policy!.MaxTotalFailures);
        using var unblocked = await client.PostAsJsonAsync(url + "/resume", new ChangeHostJobScheduleStateRequest(fresh.Version), token);
        Assert.AreEqual(HttpStatusCode.OK, unblocked.StatusCode);
        return failed.Id;
    }
}
