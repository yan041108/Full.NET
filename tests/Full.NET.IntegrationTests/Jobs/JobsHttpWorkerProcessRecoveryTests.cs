using System.Text.Json;
using Full.NET.Abstractions.Tenancy;
using Full.NET.Data.Abstractions;
using Full.NET.IntegrationTests.Api;
using Full.NET.IntegrationTests.EnterpriseRequest;
using Full.NET.Modules.Jobs.Contracts;
using Full.NET.Modules.Jobs.Execution.Handlers;
using Full.NET.Modules.Jobs.Persistence;
using Full.NET.Modules.Jobs.Serialization;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;

namespace Full.NET.IntegrationTests.Jobs;

/// <summary>验证目标端已提交 HTTP 写入时，独立 Worker 进程退出和租约接手不会再次发送请求。</summary>
[TestClass]
[DoNotParallelize]
public sealed class JobsHttpWorkerProcessRecoveryTests
{
    [TestMethod]
    [DataRow(DatabaseProvider.SqlServer)]
    [DataRow(DatabaseProvider.MySql)]
    public async Task Expired_lease_does_not_resend_post_committed_by_the_receiver(DatabaseProvider provider)
    {
        using var deadline = new CancellationTokenSource(TimeSpan.FromMinutes(4));
        var evidence = Directory.CreateTempSubdirectory("fullnet-jobs-http-process-");
        try
        {
            await VerifyAsync(provider, evidence.FullName, deadline.Token);
        }
        catch
        {
            Console.WriteLine($"Jobs HTTP 进程恢复验收日志位于 {evidence.FullName}");
            throw;
        }

        if (evidence.Parent?.FullName == Path.GetFullPath(Path.TrimEndingDirectorySeparator(Path.GetTempPath())))
            evidence.Delete(recursive: true);
    }

    private static async Task VerifyAsync(DatabaseProvider provider, string evidence, CancellationToken token)
    {
        var database = provider == DatabaseProvider.SqlServer
            ? await SharedDatabaseFixture.CreateSqlServerDatabaseAsync()
            : await SharedDatabaseFixture.CreateMySqlDatabaseAsync();
        using var api = new FullNetApiFactory(provider, database, new Dictionary<string, string?>
        {
            ["Files:Local:RootPath"] = Path.Combine(evidence, "files"),
            ["DataProtection:KeyRingPath"] = Path.Combine(evidence, "keys"),
        });
        await api.InitializeAsync(token, useSchemaTemplate: false);

        var id = Guid.CreateVersion7();
        var commitLog = Path.Combine(evidence, "receiver-commits.log");
        var committed = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var fileLock = new object();
        var builder = WebApplication.CreateSlimBuilder(new WebApplicationOptions { EnvironmentName = "Testing" });
        builder.Logging.ClearProviders();
        builder.WebHost.UseUrls("http://127.0.0.1:0");
        await using var receiver = builder.Build();
        receiver.MapPost($"/commit/{id:D}", async (HttpContext context) =>
        {
            lock (fileLock)
            {
                // 每个请求都追加一条持久记录。先关闭文件，再暂停首条响应，区分接收端提交与 Worker 落账。
                File.AppendAllText(commitLog, $"{id:D}\n");
            }
            if (committed.TrySetResult())
            {
                await Task.Delay(Timeout.InfiniteTimeSpan, context.RequestAborted)
                    .ConfigureAwait(ConfigureAwaitOptions.SuppressThrowing);
            }
            context.Response.StatusCode = StatusCodes.Status204NoContent;
        });
        await receiver.StartAsync(token);
        var url = new Uri(new Uri(receiver.Urls.Single()), $"/commit/{id:D}");
        var args = JsonSerializer.Serialize(new HttpJobArgs(url.AbsoluteUri, "POST", TimeoutSeconds: 120),
            JobsJsonSerializerContext.Default.HttpJobArgs);
        await JobsExecutionCancelAssertions.SeedDefinitionAndPendingExecutionAsync(api, Guid.CreateVersion7(), id,
            token, JobHandlerKinds.Http, argsJson: args);

        await using var observer = api.Services.CreateAsyncScope();
        observer.ServiceProvider.GetRequiredService<CurrentTenantAccessor>().SetHost();
        var query = observer.ServiceProvider.GetRequiredService<IQueryExecutor>();
        var settings = new Dictionary<string, string?>
        {
            ["Jobs:Http:AllowPrivateNetwork"] = "true",
            ["Jobs:Worker:BatchSize"] = "1",
            ["Jobs:Worker:MaxConcurrency"] = "1",
            ["Jobs:Worker:LeaseSeconds"] = "30",
            ["Jobs:Worker:LeaseRenewalSeconds"] = "5",
            ["Jobs:Worker:PollMilliseconds"] = "100",
        };
        await using var first = await EnterpriseRequestWorkerProcess.StartAsync(api, evidence,
            "jobs-lease-recovery", Path.Combine(evidence, "first"), 1, additionalSettings: settings);
        await committed.Task.WaitAsync(TimeSpan.FromSeconds(30), token);
        var original = await ReadAsync(token);
        Assert.AreEqual(JobExecutionStatuses.Running, original.Status);
        Assert.AreEqual(1, original.AttemptCount);
        Assert.IsNotNull(original.LeaseId);
        CollectionAssert.AreEqual(new[] { id.ToString("D") }, await File.ReadAllLinesAsync(commitLog, token));

        var secondGate = Path.Combine(evidence, "second");
        await using var second = await EnterpriseRequestWorkerProcess.StartAsync(api, evidence,
            "jobs-lease-recovery", secondGate, 2, additionalSettings: settings);
        Assert.AreNotEqual(first.Id, second.Id);
        using var waitForPoll = CancellationTokenSource.CreateLinkedTokenSource(token);
        waitForPoll.CancelAfter(TimeSpan.FromSeconds(15));
        while (!File.Exists(secondGate + ".polled"))
            await Task.Delay(100, waitForPoll.Token);

        await first.CrashAsync();
        var abandoned = await ReadAsync(token);
        Assert.AreEqual(original.LeaseId, abandoned.LeaseId);
        Assert.AreEqual(JobExecutionStatuses.Running, abandoned.Status);
        Assert.AreEqual(1, abandoned.AttemptCount);
        Assert.IsNotNull(abandoned.LeaseExpiresAtUtc);

        using var waitForTerminal = CancellationTokenSource.CreateLinkedTokenSource(token);
        waitForTerminal.CancelAfter(TimeSpan.FromSeconds(45));
        JobExecutionRecord final;
        do
        {
            await Task.Delay(100, waitForTerminal.Token);
            final = await ReadAsync(waitForTerminal.Token);
        }
        while (final.Status == JobExecutionStatuses.Running);

        Assert.AreEqual(JobExecutionStatuses.Failed, final.Status);
        Assert.AreEqual(HttpJobExecutor.WriteReplayBlocked, final.ErrorMessage);
        Assert.AreEqual(2, final.AttemptCount);
        Assert.IsTrue(final.FinishedAtUtc >= abandoned.LeaseExpiresAtUtc);
        Assert.IsNull(final.LeaseId);
        Assert.IsNull(final.LeaseExpiresAtUtc);
        CollectionAssert.AreEqual(new[] { id.ToString("D") }, await File.ReadAllLinesAsync(commitLog, token));

        async Task<JobExecutionRecord> ReadAsync(CancellationToken cancellationToken) =>
            await query.QuerySingleOrDefaultAsync<JobExecutionRecord>(JobSql.FindExecutionById,
                JobsSqlParameters.Create(("Id", id)), cancellationToken)
            ?? throw new InvalidOperationException("找不到待核对的 HTTP 执行记录。");
    }
}
