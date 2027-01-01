using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using Full.NET.Data.Abstractions;
using Full.NET.IntegrationTests.Data;
using Full.NET.IntegrationTests.Jobs;
using Full.NET.Modules.Jobs.Contracts;

namespace Full.NET.IntegrationTests.Api;

/// <summary>通过真实 Host API 验证任务级重试、超时策略和处理器参数独立持久化。</summary>
[TestClass]
[DoNotParallelize]
public sealed class JobsExecutionPolicyTests
{
    [TestMethod]
    public async Task Execution_policy_roundtrips_and_schedules_transient_failure_with_sql_server() =>
        await VerifyAsync(DatabaseProvider.SqlServer, await SharedDatabaseFixture.CreateSqlServerDatabaseAsync());

    [TestMethod]
    public async Task Execution_policy_roundtrips_and_schedules_transient_failure_with_mysql() =>
        await VerifyAsync(DatabaseProvider.MySql, await SharedDatabaseFixture.CreateMySqlDatabaseAsync());

    [TestMethod]
    [DataRow(DatabaseProvider.PostgreSql)]
    [DataRow(DatabaseProvider.Oracle)]
    public async Task Execution_policy_roundtrips_and_schedules_transient_failure_with_additional_provider(DatabaseProvider provider)
    {
        using var timeout = new CancellationTokenSource(TimeSpan.FromMinutes(6));
        await using var database = await AdditionalDatabaseFixture.StartAsync(provider, timeout.Token);
        await VerifyAsync(provider, database.ConnectionString, timeout.Token);
    }

    private static async Task VerifyAsync(
        DatabaseProvider provider, string connectionString, CancellationToken token = default)
    {
        using var factory = new FullNetApiFactory(provider, connectionString,
            new Dictionary<string, string?> { ["Jobs:Http:AllowPrivateNetwork"] = "true" });
        await factory.InitializeAsync(token);
        using var client = factory.CreateClientForHost("localhost");
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer",
            await JobsHostDefinitionAssertions.LoginAsHostAdminAsync(client, token));
        await using var listener = await JobsHttpHandlerAssertions.LoopbackProbe.StartAsync(token);
        const string definitions = "/api/v1/jobs/host-definitions";
        var args = new HttpJobArgs(listener.Url + "/transient", "GET", TimeoutSeconds: 5);
        var input = new CreateHostJobDefinitionRequest("jobs.policy", JobHandlerKinds.Http, args,
            "任务策略测试", null, null, RetryCount: 2, RetryDelaySeconds: 41, ExecutionTimeoutSeconds: 30);

        foreach (var invalid in new[]
        {
            input with { RetryCount = 10 }, input with { RetryCount = -1 },
            input with { RetryCount = 0 }, input with { RetryDelaySeconds = 0 },
            input with { RetryDelaySeconds = 86401 }, input with { ExecutionTimeoutSeconds = 0 },
            input with { ExecutionTimeoutSeconds = 86401 }, input with { Args = args with { Method = "POST" } }
        })
        {
            using var rejected = await client.PostAsJsonAsync(definitions, invalid, token);
            Assert.AreEqual(HttpStatusCode.BadRequest, rejected.StatusCode);
        }

        using var created = await client.PostAsJsonAsync(definitions, input, token);
        Assert.AreEqual(HttpStatusCode.Created, created.StatusCode);
        var job = await created.Content.ReadFromJsonAsync<HostJobDefinitionResponse>(token);
        Assert.IsNotNull(job);
        var path = $"{definitions}/{job.Id:D}";
        Assert.AreEqual(2, job.RetryCount);
        Assert.AreEqual(41, job.RetryDelaySeconds);
        Assert.AreEqual(30, job.ExecutionTimeoutSeconds);
        Assert.AreEqual(5, job.Args?.TimeoutSeconds);

        // 手动触发与 Worker 使用同一个领取和落账实现，真实 503 应在首次失败后重新排期。
        var before = DateTimeOffset.UtcNow;
        using var trigger = await client.PostAsJsonAsync(path + "/trigger", new { }, token);
        Assert.AreEqual(HttpStatusCode.Created, trigger.StatusCode);
        var run = await trigger.Content.ReadFromJsonAsync<HostJobExecutionResponse>(token);
        Assert.IsNotNull(run);
        Assert.AreEqual(JobExecutionStatuses.Pending, run.Status, run.ErrorMessage);
        Assert.AreEqual(1, run.AttemptCount);
        Assert.IsNotNull(run.NextAttemptAtUtc);
        var detail = await client.GetFromJsonAsync<HostJobExecutionResponse>(
            $"/api/v1/jobs/host-executions/{run.Id:D}", token);
        Assert.IsNotNull(detail?.Attempts);
        Assert.HasCount(1, detail.Attempts);
        Assert.AreEqual("retry_scheduled", detail.Attempts[0].Status);
        Assert.AreEqual(run.NextAttemptAtUtc, detail.Attempts[0].NextAttemptAtUtc);
        Assert.IsTrue(run.NextAttemptAtUtc >= before.AddSeconds(40)
            && run.NextAttemptAtUtc <= DateTimeOffset.UtcNow.AddSeconds(42));

        var update = new UpdateHostJobDefinitionRequest(job.DisplayName, null, null, JobHandlerKinds.Http,
            args, false, job.Version, RetryCount: 0);
        using var invalidUpdate = await client.PutAsJsonAsync(path, update with { RetryCount = 17 }, token);
        Assert.AreEqual(HttpStatusCode.BadRequest, invalidUpdate.StatusCode);
        using var saved = await client.PutAsJsonAsync(path, update, token);
        Assert.AreEqual(HttpStatusCode.OK, saved.StatusCode);
        var changed = await client.GetFromJsonAsync<HostJobDefinitionResponse>(path, token);
        Assert.IsNotNull(changed);
        Assert.AreEqual(0, changed.RetryCount);
        Assert.IsNull(changed.RetryDelaySeconds);
        Assert.IsNull(changed.ExecutionTimeoutSeconds);
        Assert.AreEqual(5, changed.Args?.TimeoutSeconds);
        using var reset = await client.PutAsJsonAsync(path, update with
        {
            Version = changed.Version, RetryCount = null
        }, token);
        Assert.AreEqual(HttpStatusCode.OK, reset.StatusCode);
        var inherited = await reset.Content.ReadFromJsonAsync<HostJobDefinitionResponse>(token);
        Assert.IsNotNull(inherited);
        Assert.IsNull(inherited.RetryCount);
        await OpenApiJobsHostDefinitionsContractAssertions.VerifyAsync(client, token);
    }
}
