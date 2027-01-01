using System.Text.Json;
using Full.NET.Abstractions.Results;
using Full.NET.Modules.Jobs.Contracts;
using Full.NET.Modules.Jobs.Execution;
using Full.NET.Modules.Jobs.Execution.Handlers;
using Full.NET.Modules.Settings.Contracts;
using Microsoft.Extensions.Options;

namespace Full.NET.UnitTests.Jobs;

/// <summary>单元测试（后台作业）：Http Job Executor。</summary>
[TestClass]
public sealed class HttpJobExecutorTests
{
    [TestMethod]
    public async Task ExecuteAsync_RejectsPersistedPlaintextSensitiveHeader_BeforeSending()
    {
        var clientFactory = new RecordingHttpClientFactory();
        var executor = new HttpJobExecutor(
            clientFactory,
            new UnusedSecretValueResolver(),
            Options.Create(new JobsHttpOptions()));
        var argsJson = JsonSerializer.Serialize(
            new HttpJobArgs(
                "https://example.com/health",
                "GET",
                new Dictionary<string, string>
                {
                    ["Authorization"] = "Bearer persisted-secret",
                }),
            new JsonSerializerOptions(JsonSerializerDefaults.Web));
        var context = new JobExecutionContext(
            Guid.CreateVersion7(),
            Guid.CreateVersion7(),
            "ops.health",
            JobHandlerKinds.Http,
            argsJson,
            JobTriggerKinds.Manual);

        await Assert.ThrowsExactlyAsync<InvalidOperationException>(
            () => executor.ExecuteAsync(context, CancellationToken.None));
        Assert.AreEqual(0, clientFactory.CreateCount);
    }

    [TestMethod]
    [DataRow("GET", 503, true)]
    [DataRow("HEAD", 429, true)]
    [DataRow("GET", 403, false)]
    [DataRow("POST", 503, false)]
    [DataRow("DELETE", 503, false)]
    public async Task Only_transient_read_responses_signal_retry(string method, int status, bool retry)
    {
        using var http = new HttpClient(new StatusHandler(status));
        var executor = new HttpJobExecutor(new TestClientFactory(http), new UnusedSecretValueResolver(),
            Options.Create(new JobsHttpOptions { AllowPrivateNetwork = true }));
        var args = new HttpJobArgs("http://127.0.0.1/test", method);
        var context = new JobExecutionContext(Guid.CreateVersion7(), Guid.CreateVersion7(), "jobs.test",
            JobHandlerKinds.Http, JsonSerializer.Serialize(args), JobTriggerKinds.Manual);
        if (retry)
        {
            await Assert.ThrowsExactlyAsync<RetryableJobException>(() => executor.ExecuteAsync(context, CancellationToken.None));
        }
        else
        {
            await Assert.ThrowsExactlyAsync<InvalidOperationException>(() => executor.ExecuteAsync(context, CancellationToken.None));
        }

        // 自定义成功码始终先于可重试状态判断。
        await executor.ExecuteAsync(context with
        {
            ArgsJson = JsonSerializer.Serialize(args with { SuccessStatusCodes = [status] })
        }, CancellationToken.None);
    }

    private sealed class TestClientFactory(HttpClient client) : IHttpClientFactory
    {
        public HttpClient CreateClient(string name) => client;
    }

    private sealed class StatusHandler(int status) : HttpMessageHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken) =>
            Task.FromResult(new HttpResponseMessage((System.Net.HttpStatusCode)status));
    }

    private sealed class RecordingHttpClientFactory : IHttpClientFactory
    {
        public int CreateCount { get; private set; }

        public HttpClient CreateClient(string name)
        {
            CreateCount++;
            return new HttpClient();
        }
    }

    private sealed class UnusedSecretValueResolver : ISettingsSecretValueResolver
    {
        public Task<Result<string>> ResolveSecretValueAsync(
            string configKey,
            CancellationToken cancellationToken = default) =>
            throw new InvalidOperationException("不应解析密钥。");
    }
}
