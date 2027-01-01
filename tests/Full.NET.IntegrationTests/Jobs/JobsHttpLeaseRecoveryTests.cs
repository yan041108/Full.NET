using System.Net;
using System.Text.Json;
using Full.NET.Abstractions.Ids;
using Full.NET.Abstractions.Messaging;
using Full.NET.Abstractions.Tenancy;
using Full.NET.Abstractions.Time;
using Full.NET.Data.Abstractions;
using Full.NET.IntegrationTests.Api;
using Full.NET.Modules.Jobs.Contracts;
using Full.NET.Modules.Jobs.Execution;
using Full.NET.Modules.Jobs.Execution.Handlers;
using Full.NET.Modules.Jobs.Persistence;
using Full.NET.Modules.Jobs.Serialization;
using Full.NET.Modules.Settings.Contracts;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;

namespace Full.NET.IntegrationTests.Jobs;

/// <summary>用真实数据库领取与恢复执行，观察 HTTP 处理器是否重复发送请求。</summary>
[TestClass]
[DoNotParallelize]
public sealed class JobsHttpLeaseRecoveryTests
{
    [TestMethod]
    [DataRow(DatabaseProvider.SqlServer)]
    [DataRow(DatabaseProvider.MySql)]
    public async Task Reclaimed_http_execution_blocks_writes_and_allows_reads(DatabaseProvider provider)
    {
        using var deadline = new CancellationTokenSource(TimeSpan.FromMinutes(3));
        var token = deadline.Token;
        var database = provider == DatabaseProvider.SqlServer
            ? await SharedDatabaseFixture.CreateSqlServerDatabaseAsync()
            : await SharedDatabaseFixture.CreateMySqlDatabaseAsync();
        using var api = new FullNetApiFactory(provider, database);
        await api.InitializeAsync(token);
        await using var scope = api.Services.CreateAsyncScope();
        var services = scope.ServiceProvider;
        services.GetRequiredService<CurrentTenantAccessor>().SetHost();
        var query = services.GetRequiredService<IQueryExecutor>();

        foreach (var method in new[] { HttpMethod.Post, HttpMethod.Get })
        {
            var id = Guid.CreateVersion7();
            var args = JsonSerializer.Serialize(new HttpJobArgs("http://127.0.0.1/jobs-probe", method.Method),
                JobsJsonSerializerContext.Default.HttpJobArgs);
            await JobsExecutionCancelAssertions.SeedDefinitionAndPendingExecutionAsync(api, Guid.CreateVersion7(), id,
                token, JobHandlerKinds.Http, argsJson: args);

            using var interrupted = CancellationTokenSource.CreateLinkedTokenSource(token);
            var transport = new InterruptedHttpTransport(interrupted);
            using var client = new HttpClient(transport);
            var executor = new HttpJobExecutor(new TestClientFactory(client),
                services.GetRequiredService<ISettingsSecretValueResolver>(),
                Options.Create(new JobsHttpOptions { AllowPrivateNetwork = true }));
            var clock = new RecoveryClock { UtcNow = DateTimeOffset.UtcNow };

            // 模拟目标端收到请求，但原 Worker 在写入终态前退出。只有请求传入传输层才触发退出。
            await Assert.ThrowsAsync<OperationCanceledException>(() =>
                CreateRunner(services, clock, executor).ProcessPendingAsync(1, interrupted.Token));
            Assert.AreEqual(1, transport.RequestCount);
            var stranded = await ReadExecutionAsync(id);
            Assert.AreEqual(JobExecutionStatuses.Running, stranded.Status);
            Assert.AreEqual(1, stranded.AttemptCount);
            Assert.IsNotNull(stranded.LeaseExpiresAtUtc);

            clock.UtcNow = stranded.LeaseExpiresAtUtc.Value.AddSeconds(1);
            Assert.AreEqual(1, await CreateRunner(services, clock, executor).ProcessPendingAsync(1, token));
            var recovered = await ReadExecutionAsync(id);
            Assert.AreEqual(2, recovered.AttemptCount);
            Assert.IsNotNull(recovered.FinishedAtUtc);
            Assert.IsNull(recovered.LeaseId);
            Assert.IsNull(recovered.LeaseExpiresAtUtc);
            if (method == HttpMethod.Post)
            {
                Assert.AreEqual(1, transport.RequestCount);
                Assert.AreEqual(JobExecutionStatuses.Failed, recovered.Status);
                Assert.AreEqual(HttpJobExecutor.WriteReplayBlocked, recovered.ErrorMessage);
                Assert.AreEqual(HttpJobExecutor.WriteReplayBlocked, JobRunOptions.Attempts(recovered).Single().ErrorCode);
            }
            else
            {
                Assert.AreEqual(2, transport.RequestCount);
                Assert.AreEqual(JobExecutionStatuses.Succeeded, recovered.Status);
            }
        }

        async Task<JobExecutionRecord> ReadExecutionAsync(Guid id) =>
            await query.QuerySingleOrDefaultAsync<JobExecutionRecord>(JobSql.FindExecutionById,
                JobsSqlParameters.Create(("Id", id)), token)
            ?? throw new InvalidOperationException("找不到待核对的 HTTP 执行记录。");
    }

    private static JobExecutionRunner CreateRunner(IServiceProvider services, IClock clock, IJobHandlerExecutor executor) =>
        new(services.GetRequiredService<IQueryExecutor>(), services.GetRequiredService<ICommandExecutor>(),
            services.GetRequiredService<ICommandTransaction>(), new JobHandlerKindRegistry([executor]), clock,
            services.GetRequiredService<IIdGenerator>(), services.GetRequiredService<IOptions<DatabaseOptions>>(),
            Options.Create(new JobsWorkerOptions { LeaseSeconds = 30, LeaseRenewalSeconds = 5 }),
            NullLogger<JobExecutionRunner>.Instance);

    private sealed class RecoveryClock : IClock
    {
        public DateTimeOffset UtcNow { get; set; }
    }

    private sealed class TestClientFactory(HttpClient client) : IHttpClientFactory
    {
        public HttpClient CreateClient(string name) => client;
    }

    private sealed class InterruptedHttpTransport(CancellationTokenSource interrupted) : HttpMessageHandler
    {
        public int RequestCount { get; private set; }

        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            RequestCount++;
            if (RequestCount == 1)
            {
                interrupted.Cancel();
                cancellationToken.ThrowIfCancellationRequested();
            }

            return Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK));
        }
    }
}
