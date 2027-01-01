using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using Full.NET.Abstractions.Results;
using Full.NET.Abstractions.Tenancy;
using Full.NET.Data.Abstractions;
using Full.NET.IntegrationTests.Data;
using Full.NET.IntegrationTests.Jobs;
using Full.NET.Modules.Jobs.Contracts;
using Full.NET.Modules.Jobs.Execution;
using Microsoft.Extensions.DependencyInjection;

namespace Full.NET.IntegrationTests.Api;

/// <summary>真实 API 建链，每次在独立的 Worker 作用域领取，验证跨批次推进与停止条件。</summary>
[TestClass]
[DoNotParallelize]
public sealed partial class JobsExecutionChainTests
{
    [TestMethod]
    [DataRow(DatabaseProvider.SqlServer)]
    [DataRow(DatabaseProvider.MySql)]
    [DataRow(DatabaseProvider.PostgreSql)]
    [DataRow(DatabaseProvider.Oracle)]
    public async Task Manual_and_scheduled_chains_advance_only_after_success(DatabaseProvider provider)
    {
        using var timeout = new CancellationTokenSource(TimeSpan.FromMinutes(6));
        var token = timeout.Token;
        if (provider is DatabaseProvider.PostgreSql or DatabaseProvider.Oracle)
        {
            await using var db = await AdditionalDatabaseFixture.StartAsync(provider, token);
            await VerifyAsync(provider, db.ConnectionString, token);
            return;
        }
        await VerifyAsync(provider, provider == DatabaseProvider.SqlServer
            ? await SharedDatabaseFixture.CreateSqlServerDatabaseAsync()
            : await SharedDatabaseFixture.CreateMySqlDatabaseAsync(), token);
    }

    private static async Task VerifyAsync(DatabaseProvider provider, string connectionString, CancellationToken token)
    {
        using var factory = new FullNetApiFactory(provider, connectionString,
            new Dictionary<string, string?>
            {
                ["Jobs:Http:AllowPrivateNetwork"] = "true",
                ["Jobs:FailureNotifications:Enabled"] = "true",
                ["Jobs:FailureNotifications:Inbox"] = "true",
                ["Jobs:FailureNotifications:RecipientUserIds:0"] = Guid.CreateVersion7().ToString("D")
            });
        await factory.InitializeAsync(token);
        using var client = factory.CreateClientForHost("localhost");
        var admin = await JobsHostDefinitionAssertions.LoginAsHostAdminAsync(client, token);
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", admin);
        const string jobs = "/api/v1/jobs/host-definitions";
        const string runs = "/api/v1/jobs/host-executions";
        async Task<HostJobDefinitionResponse> CreateAsync(string key)
        {
            using var result = await client.PostAsJsonAsync(jobs,
                new CreateHostJobDefinitionRequest(key, JobHandlerKinds.Ping, null, key, null, null), token);
            Assert.AreEqual(HttpStatusCode.Created, result.StatusCode);
            return (await result.Content.ReadFromJsonAsync<HostJobDefinitionResponse>(token))!;
        }
        async Task<int> ProcessAsync()
        {
            await using var scope = factory.Services.CreateAsyncScope();
            var tenant = scope.ServiceProvider.GetRequiredService<CurrentTenantAccessor>();
            tenant.SetHost();
            try
            {
                return await scope.ServiceProvider.GetRequiredService<JobExecutionRunner>().ProcessPendingAsync(10, token);
            }
            finally { tenant.Clear(); }
        }
        var first = await CreateAsync("jobs.chain.first");
        var second = await CreateAsync("jobs.chain.second");
        var third = await CreateAsync("jobs.chain.third");
        var path = $"{jobs}/{first.Id:D}/trigger-chain";
        async Task<HostJobExecutionResponse> SubmitAsync()
        {
            using var response = await client.PostAsJsonAsync(path, new TriggerHostJobChainRequest([second.Id, third.Id]), token);
            Assert.AreEqual(HttpStatusCode.Created, response.StatusCode);
            return (await response.Content.ReadFromJsonAsync<HostJobExecutionResponse>(token))!;
        }
        async Task<HostJobExecutionResponse> ReadAsync(Guid? id) =>
            (await client.GetFromJsonAsync<HostJobExecutionResponse>($"{runs}/{id:D}", token))!;

        foreach (var ids in new Guid[][] { [], [first.Id], [second.Id, second.Id], [Guid.Empty],
                     Enumerable.Range(0, 10).Select(_ => Guid.CreateVersion7()).ToArray() })
        {
            using var rejected = await client.PostAsJsonAsync(path, new TriggerHostJobChainRequest(ids), token);
            Assert.AreEqual(HttpStatusCode.BadRequest, rejected.StatusCode);
        }
        using var missing = await client.PostAsJsonAsync(path, new TriggerHostJobChainRequest([Guid.CreateVersion7()]), token);
        Assert.AreEqual(HttpStatusCode.NotFound, missing.StatusCode);
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer",
            await factory.CreateHostAccessTokenAsync([HostJobPermissions.DefinitionsRead], token));
        using var denied = await client.PostAsJsonAsync(path, new TriggerHostJobChainRequest([second.Id]), token);
        Assert.AreEqual(HttpStatusCode.Forbidden, denied.StatusCode);
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", admin);
        Assert.AreEqual(0, await ProcessAsync());

        const string health = "/api/v1/jobs/host-health";
        const string control = health + "/control";
        var currentControl = (await client.GetFromJsonAsync<HostJobHealthResponse>(health, token))!.Control!;
        Assert.AreEqual("running", currentControl.DispatchMode);
        var stop = new ChangeHostJobControlRequest("stopped", currentControl.Version);
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer",
            await factory.CreateHostAccessTokenAsync([HostJobPermissions.HealthRead], token));
        using var noControl = await client.PutAsJsonAsync(control, stop, token);
        Assert.AreEqual(HttpStatusCode.Forbidden, noControl.StatusCode);
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", admin);
        var requestId = Guid.CreateVersion7();
        var submitPath = $"{path}?requestId={requestId:D}";
        var body = new TriggerHostJobChainRequest([second.Id, third.Id]);
        var submissions = await Task.WhenAll(Enumerable.Range(0, 2).Select(async _ =>
        {
            using var response = await client.PostAsJsonAsync(submitPath, body, token);
            Assert.AreEqual(HttpStatusCode.Created, response.StatusCode, await response.Content.ReadAsStringAsync(token));
            return (await response.Content.ReadFromJsonAsync<HostJobExecutionResponse>(token))!;
        }));
        var root = submissions[0];
        Assert.AreEqual(root.Id, submissions[1].Id);
        await VerifyQueueAsync(factory, client, root, token);
        using var mismatch = await client.PostAsJsonAsync(submitPath, new TriggerHostJobChainRequest([third.Id, second.Id]), token);
        Assert.AreEqual(HttpStatusCode.Conflict, mismatch.StatusCode);
        using var stopped = await client.PutAsJsonAsync(control, stop, token);
        Assert.AreEqual(HttpStatusCode.OK, stopped.StatusCode, await stopped.Content.ReadAsStringAsync(token));
        using var conflict = await client.PutAsJsonAsync(control, stop, token);
        Assert.AreEqual(HttpStatusCode.Conflict, conflict.StatusCode);
        Assert.AreEqual(0, await ProcessAsync());
        using var blockedSubmission = await client.PostAsync($"{jobs}/{first.Id:D}/trigger", null, token);
        Assert.AreEqual(HttpStatusCode.Conflict, blockedSubmission.StatusCode);
        using var replay = await client.PostAsJsonAsync(submitPath, body, token);
        Assert.AreEqual(root.Id, (await replay.Content.ReadFromJsonAsync<HostJobExecutionResponse>(token))!.Id);
        using var resumed = await client.PutAsJsonAsync(control, new ChangeHostJobControlRequest("running", currentControl.Version + 1), token);
        Assert.AreEqual(HttpStatusCode.OK, resumed.StatusCode);
        Assert.AreEqual(root.Id, root.ChainRootId);
        Assert.AreEqual(3, root.ChainLength);
        Assert.AreEqual(1, root.ChainStep);
        Assert.IsNull(root.NextExecutionId);
        Assert.IsNull(root.ChainSteps);
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer",
            await factory.CreateHostAccessTokenAsync([HostJobPermissions.DefinitionsRead], token));
        using var deniedDetail = await client.GetAsync($"{runs}/{root.Id:D}", token);
        Assert.AreEqual(HttpStatusCode.Forbidden, deniedDetail.StatusCode);
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer",
            await factory.CreateHostAccessTokenAsync([HostJobPermissions.ExecutionsRead], token));
        var initial = (await ReadAsync(root.Id)).ChainSteps!;
        CollectionAssert.AreEqual(new[] { "pending", "waiting", "waiting" }, initial.Select(s => s.Status).ToArray());
        Assert.IsTrue(initial.Skip(1).All(s => s.ExecutionId is null && s.AttemptCount is null));
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", admin);
        Assert.AreEqual(1, await ProcessAsync());
        var done = await ReadAsync(root.Id);
        Assert.AreEqual(JobExecutionStatuses.Succeeded, done.Status);
        Assert.IsNotNull(done.NextExecutionId);
        Assert.AreEqual(done.NextExecutionId, done.ChainSteps![1].ExecutionId);
        Assert.AreEqual("pending", done.ChainSteps[1].Status);
        var next = await ReadAsync(done.NextExecutionId);
        Assert.AreEqual(JobExecutionStatuses.Pending, next.Status);
        Assert.AreEqual(JobTriggerKinds.Dependency, next.TriggerKind);
        Assert.AreEqual(root.Id, next.PreviousExecutionId);
        Assert.AreEqual(second.Id, next.JobDefinitionId);
        Assert.AreEqual(1, await ProcessAsync());
        var last = await ReadAsync((await ReadAsync(next.Id)).NextExecutionId);
        Assert.AreEqual(third.Id, last.JobDefinitionId);
        Assert.AreEqual(root.Id, last.ChainRootId);
        Assert.AreEqual(3, last.ChainStep);
        Assert.AreEqual(1, await ProcessAsync());
        Assert.AreEqual(JobExecutionStatuses.Succeeded, (await ReadAsync(last.Id)).Status);
        var complete = (await ReadAsync(next.Id)).ChainSteps!;
        CollectionAssert.AreEqual(new[] { root.Id, next.Id, last.Id }, complete.Select(s => s.ExecutionId!.Value).ToArray());
        Assert.IsTrue(complete.All(s => s.Status == "succeeded" && s.AttemptCount == 1));
        using var clear = await client.PostAsync($"{runs}/clear?jobDefinitionId={second.Id:D}", null, token);
        Assert.AreEqual(HttpStatusCode.NoContent, clear.StatusCode);
        var partial = (await ReadAsync(root.Id)).ChainSteps!;
        Assert.AreEqual("unavailable", partial[1].Status);
        Assert.IsNull(partial[1].ExecutionId);
        Assert.AreEqual(last.Id, partial[2].ExecutionId);
        Assert.AreEqual(0, await ProcessAsync());

        var cancelled = await SubmitAsync();
        using var cancel = await client.PostAsJsonAsync($"{runs}/{cancelled.Id:D}/cancel", new { }, token);
        Assert.IsTrue(cancel.IsSuccessStatusCode);
        Assert.AreEqual(0, await ProcessAsync());
        Assert.IsNull((await ReadAsync(cancelled.Id)).NextExecutionId);
        Assert.IsTrue((await ReadAsync(cancelled.Id)).ChainSteps!.Skip(1).All(s => s.Status == "skipped"));

        async Task<Guid> RestartAsync()
        {
            using var response = await client.PostAsync($"{runs}/{cancelled.Id:D}/restart", null, token);
            Assert.AreEqual(HttpStatusCode.OK, response.StatusCode, await response.Content.ReadAsStringAsync(token));
            return (await response.Content.ReadFromJsonAsync<HostJobExecutionResponse>(token))!.Id;
        }
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer",
            await factory.CreateHostAccessTokenAsync([HostJobPermissions.ExecutionsRead], token));
        using var forbidden = await client.PostAsync($"{runs}/{cancelled.Id:D}/restart", null, token);
        Assert.AreEqual(HttpStatusCode.Forbidden, forbidden.StatusCode);
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", admin);
        var restarts = await Task.WhenAll(RestartAsync(), RestartAsync());
        Assert.AreEqual(restarts[0], restarts[1]);
        Assert.AreEqual(restarts[0], (await ReadAsync(cancelled.Id)).RestartExecutionId);
        Assert.AreEqual(1, await ProcessAsync());
        Assert.AreEqual(1, await ProcessAsync());
        Assert.AreEqual(1, await ProcessAsync());
        Assert.AreEqual(0, await ProcessAsync());
        Assert.AreEqual(restarts[0], await RestartAsync());
        using var refused = await client.PostAsync($"{runs}/{root.Id:D}/restart", null, token);
        Assert.AreEqual(HttpStatusCode.Conflict, refused.StatusCode);

        var blocked = await SubmitAsync();
        using var disable = await client.PostAsJsonAsync($"{jobs}/{second.Id:D}/disable",
            new DisableHostJobDefinitionRequest(second.Version), token);
        Assert.IsTrue(disable.IsSuccessStatusCode);
        Assert.AreEqual(1, await ProcessAsync());
        var completed = await ReadAsync(blocked.Id);
        Assert.AreEqual(JobExecutionStatuses.Succeeded, completed.Status);
        Assert.IsNull(completed.NextExecutionId);
        Assert.IsTrue(completed.ChainSteps!.Skip(1).All(s => s.Status == "skipped"));
        Assert.AreEqual(0, await ProcessAsync());
        using var disabled = await client.PostAsJsonAsync(path, new TriggerHostJobChainRequest([second.Id]), token);
        Assert.AreEqual(HttpStatusCode.BadRequest, disabled.StatusCode);
        await VerifyTriggerRetentionAsync(factory, client, first.Id, token);
        await VerifyScheduledAsync(factory, client, admin, first.Id, third, disabledId: second.Id, ProcessAsync, token);
        var failedExecutionId = await VerifyRuntimePolicyAsync(factory, client, ProcessAsync, token);
        await VerifyAlertsAsync(factory, client, admin, failedExecutionId, token);
        await OpenApiJobsHostDefinitionsContractAssertions.VerifyAsync(client, token);
    }

    private static async Task VerifyTriggerRetentionAsync(FullNetApiFactory factory, HttpClient client,
        Guid definition, CancellationToken token)
    {
        var trigger = $"/api/v1/jobs/host-definitions/{definition:D}/trigger?requestId={Guid.CreateVersion7():D}";
        using var first = await client.PostAsync(trigger, null, token);
        Assert.AreEqual(HttpStatusCode.Created, first.StatusCode);
        var run = (await first.Content.ReadFromJsonAsync<HostJobExecutionResponse>(token))!;
        Assert.AreEqual(JobExecutionStatuses.Succeeded, run.Status);
        using var duplicate = await client.PostAsync(trigger, null, token);
        Assert.AreEqual(run.Id, (await duplicate.Content.ReadFromJsonAsync<HostJobExecutionResponse>(token))!.Id);
        await using var scope = factory.Services.CreateAsyncScope();
        var tenant = scope.ServiceProvider.GetRequiredService<CurrentTenantAccessor>();
        tenant.SetHost();
        try
        {
            var cleaner = ActivatorUtilities.CreateInstance<JobHistoryCleaner>(scope.ServiceProvider);
            var commands = scope.ServiceProvider.GetRequiredService<ICommandExecutor>();
            await commands.ExecuteAsync(new SqlStatement("test.jobs.age_run", """
                UPDATE fn_jobs_execution SET CreatedAtUtc = @Old, StartedAtUtc = @Old, FinishedAtUtc = @Old
                WHERE TenantId IS NULL AND Id = @Id
                """, SqlDataScope.HostOnly), new { Old = DateTimeOffset.UtcNow.AddDays(-8), run.Id }, token);
            Assert.AreEqual(0, await cleaner.CleanAsync(0, token));
            Assert.AreEqual(0, await cleaner.CleanAsync(30, token));
            Assert.AreEqual(1, await cleaner.CleanAsync(7, token));
            Assert.AreEqual(0, await cleaner.CleanAsync(7, token));
            using var cleared = await client.PostAsync(trigger, null, token);
            Assert.AreEqual(HttpStatusCode.NotFound, cleared.StatusCode);
            await commands.ExecuteAsync(new SqlStatement("test.jobs.age_receipt", """
                UPDATE fn_jobs_trigger_receipt SET CreatedAtUtc = @Old WHERE Id = @Id
                """, SqlDataScope.HostOnly), new { Old = DateTimeOffset.UtcNow.AddDays(-2), run.Id }, token);
            Assert.AreEqual(0, await cleaner.CleanAsync(0, token));
            using var fresh = await client.PostAsync(trigger, null, token);
            Assert.AreEqual(HttpStatusCode.Created, fresh.StatusCode);
            Assert.AreNotEqual(run.Id, (await fresh.Content.ReadFromJsonAsync<HostJobExecutionResponse>(token))!.Id);
        }
        finally { tenant.Clear(); }
    }

    /// <summary>在 Worker 首次领取前移动重试时间，验证健康积压与记录列表按同一边界分类。</summary>
    private static async Task VerifyQueueAsync(
        FullNetApiFactory factory, HttpClient client, HostJobExecutionResponse root, CancellationToken token)
    {
        await using var scope = factory.Services.CreateAsyncScope();
        var tenant = scope.ServiceProvider.GetRequiredService<CurrentTenantAccessor>();
        tenant.SetHost();
        try
        {
            var commands = scope.ServiceProvider.GetRequiredService<ICommandExecutor>();
            async Task SetRetryAsync(DateTimeOffset? retry)
            {
                var updated = await commands.ExecuteAsync(new SqlStatement("test.jobs.queue_retry", """
                    UPDATE fn_jobs_execution SET NextAttemptAtUtc = @Retry
                    WHERE TenantId IS NULL AND Id = @Id AND Status = 'pending'
                    """, SqlDataScope.HostOnly), new { Retry = retry, root.Id }, token);
                Assert.AreEqual(1, updated);
            }

            async Task CheckAsync(string queue)
            {
                var snapshot = (await client.GetFromJsonAsync<HostJobHealthResponse>("/api/v1/jobs/host-health", token))!.Backlog;
                Assert.AreEqual(1L, snapshot.PendingCount);
                Assert.AreEqual(queue == "retry_due" ? 1L : 0L, snapshot.DueRetryCount);
                foreach (var status in new[] { "pending", "queued", "retry_waiting", "retry_due" })
                {
                    var page = (await client.GetFromJsonAsync<PagedResult<HostJobExecutionResponse>>(
                        $"/api/v1/jobs/host-executions?jobDefinitionId={root.JobDefinitionId:D}&status={status}&page=1&pageSize=1", token))!;
                    var expected = status == "pending" || status == queue;
                    Assert.AreEqual(expected ? 1L : 0L, page.Total, status);
                    if (expected)
                    {
                        var row = page.Items.Single();
                        Assert.AreEqual(root.Id, row.Id);
                        Assert.AreEqual("pending", row.Status);
                        Assert.AreEqual(queue == "queued", row.NextAttemptAtUtc is null);
                    }
                    else Assert.IsEmpty(page.Items);
                }
            }

            await CheckAsync("queued");
            await SetRetryAsync(DateTimeOffset.UtcNow.AddHours(1));
            await CheckAsync("retry_waiting");
            await SetRetryAsync(DateTimeOffset.UtcNow.AddHours(-1));
            await CheckAsync("retry_due");
            await SetRetryAsync(null);
        }
        finally { tenant.Clear(); }
    }
}
