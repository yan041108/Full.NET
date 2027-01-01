using System.Globalization;
using Full.NET.Abstractions.Tenancy;
using Full.NET.Data.Abstractions;
using Full.NET.IntegrationTests.Api;
using Full.NET.IntegrationTests.EnterpriseRequest;
using Full.NET.Modules.Jobs.Contracts;
using Full.NET.Modules.Jobs.Persistence;
using Microsoft.Extensions.DependencyInjection;

namespace Full.NET.IntegrationTests.Jobs;

/// <summary>用独立 Worker 进程和真实数据库验证续租、进程崩溃和租约恢复。</summary>
[TestClass]
[DoNotParallelize]
public sealed class JobsWorkerProcessLeaseRecoveryTests
{
    [TestMethod]
    [DataRow(DatabaseProvider.SqlServer)]
    [DataRow(DatabaseProvider.MySql)]
    public async Task Surviving_worker_recovers_only_after_crashed_workers_lease_expires(DatabaseProvider provider)
    {
        using var deadline = new CancellationTokenSource(TimeSpan.FromMinutes(4));
        var token = deadline.Token;
        var database = provider == DatabaseProvider.SqlServer
            ? await SharedDatabaseFixture.CreateSqlServerDatabaseAsync()
            : await SharedDatabaseFixture.CreateMySqlDatabaseAsync();
        var evidence = Directory.CreateTempSubdirectory("fullnet-jobs-process-lease-");
        var passed = false;
        try
        {
            using var api = new FullNetApiFactory(provider, database, new Dictionary<string, string?>
            {
                ["Files:Local:RootPath"] = Path.Combine(evidence.FullName, "files"),
                ["DataProtection:KeyRingPath"] = Path.Combine(evidence.FullName, "keys")
            });
            await api.InitializeAsync(token, useSchemaTemplate: false);
            var id = Guid.CreateVersion7();
            await JobsExecutionCancelAssertions.SeedDefinitionAndPendingExecutionAsync(api, Guid.CreateVersion7(), id,
                token, "jobs.test-lease-recovery");
            await using var observer = api.Services.CreateAsyncScope();
            observer.ServiceProvider.GetRequiredService<CurrentTenantAccessor>().SetHost();
            var query = observer.ServiceProvider.GetRequiredService<IQueryExecutor>();
            var command = observer.ServiceProvider.GetRequiredService<ICommandExecutor>();
            var firstGate = Path.Combine(evidence.FullName, "first");
            var secondGate = Path.Combine(evidence.FullName, "second");
            var settings = new Dictionary<string, string?>
            {
                ["Jobs:Worker:BatchSize"] = "1",
                ["Jobs:Worker:MaxConcurrency"] = "1",
                ["Jobs:Worker:LeaseSeconds"] = "30",
                ["Jobs:Worker:LeaseRenewalSeconds"] = "5",
                ["Jobs:Worker:PollMilliseconds"] = "100"
            };

            await using var first = await EnterpriseRequestWorkerProcess.StartAsync(api, evidence.FullName,
                "jobs-lease-recovery", firstGate, 1, additionalSettings: settings);
            var before = await WaitForAsync(row => row.Status == JobExecutionStatuses.Running &&
                row.LeaseId is not null && row.LeaseExpiresAtUtc is not null && File.Exists(firstGate + ".started"),
                "第一个 Worker 未领取任务并进入处理器。");
            Assert.AreEqual(1, before.AttemptCount);
            Assert.IsNotNull(before.StartedAtUtc);
            var firstLeaseId = before.LeaseId!.Value;
            var firstExpiresAt = before.LeaseExpiresAtUtc!.Value;
            await ReadStartedAsync(firstGate, id, token);

            await using var second = await EnterpriseRequestWorkerProcess.StartAsync(api, evidence.FullName,
                "jobs-lease-recovery", secondGate, 2, additionalSettings: settings);
            Assert.AreNotEqual(first.Id, second.Id);
            var renewed = await WaitForAsync(row => row.LeaseExpiresAtUtc > firstExpiresAt &&
                File.Exists(secondGate + ".polled"), "第一个 Worker 未续租，或第二个 Worker 未完成领取轮询。");
            Assert.AreEqual(firstLeaseId, renewed.LeaseId);
            Assert.AreEqual(1, renewed.AttemptCount);
            Assert.IsFalse(File.Exists(secondGate + ".started"));

            await first.CrashAsync();
            var stranded = await ReadAsync(token);
            Assert.AreEqual(JobExecutionStatuses.Running, stranded.Status);
            Assert.AreEqual(firstLeaseId, stranded.LeaseId);
            Assert.AreEqual(1, stranded.AttemptCount);
            var expires = stranded.LeaseExpiresAtUtc
                ?? throw new InvalidOperationException("进程退出后应保留旧租约供其他 Worker 恢复。");
            var beforeExpiry = expires - DateTimeOffset.UtcNow - TimeSpan.FromSeconds(3);
            Assert.IsTrue(beforeExpiry > TimeSpan.Zero, "旧租约应有足够时间观察竞争 Worker。");
            await Task.Delay(beforeExpiry, token);
            var waiting = await ReadAsync(token);
            Assert.AreEqual(firstLeaseId, waiting.LeaseId);
            Assert.AreEqual(1, waiting.AttemptCount);
            Assert.IsFalse(File.Exists(secondGate + ".started"), "租约到期前不能重复派发。");

            var recovered = await WaitForAsync(row => row.Status == JobExecutionStatuses.Running &&
                row.AttemptCount == 2 && row.LeaseId is not null && File.Exists(secondGate + ".started"),
                "旧租约到期后，第二个 Worker 未恢复原执行记录。");
            var recoveredAt = await ReadStartedAsync(secondGate, id, token);
            Assert.IsTrue(recoveredAt >= expires);
            Assert.AreNotEqual(firstLeaseId, recovered.LeaseId);
            Assert.AreEqual(before.StartedAtUtc, recovered.StartedAtUtc);
            var staleWrite = await command.ExecuteAsync(JobSql.MarkExecutionSucceeded,
                JobsSqlParameters.Create(("Id", id), ("LeaseId", firstLeaseId), ("AttemptLogJson", (string?)null),
                    ("SucceededStatus", JobExecutionStatuses.Succeeded), ("RunningStatus", JobExecutionStatuses.Running),
                    ("FinishedAtUtc", DateTimeOffset.UtcNow)), token);
            Assert.AreEqual(0, staleWrite, "用旧租约提交的终态写入必须被拒绝。");
            Assert.AreEqual(recovered.LeaseId, (await ReadAsync(token)).LeaseId);

            await File.WriteAllTextAsync(secondGate + ".release", string.Empty, token);
            var final = await WaitForAsync(row => row.Status == JobExecutionStatuses.Succeeded,
                "第二个 Worker 未提交成功终态。");
            Assert.AreEqual(id, final.Id);
            Assert.AreEqual(2, final.AttemptCount);
            Assert.IsNull(final.LeaseId);
            Assert.IsNull(final.LeaseExpiresAtUtc);
            Assert.IsNotNull(final.FinishedAtUtc);
            passed = true;

            async Task<JobExecutionRecord> ReadAsync(CancellationToken cancellationToken) =>
                await query.QuerySingleOrDefaultAsync<JobExecutionRecord>(JobSql.FindExecutionById,
                    JobsSqlParameters.Create(("Id", id)), cancellationToken)
                ?? throw new InvalidOperationException("执行记录在租约观察期间消失。");

            async Task<JobExecutionRecord> WaitForAsync(Func<JobExecutionRecord, bool> condition, string message)
            {
                using var wait = CancellationTokenSource.CreateLinkedTokenSource(token);
                wait.CancelAfter(TimeSpan.FromSeconds(35));
                try
                {
                    while (true)
                    {
                        var row = await ReadAsync(wait.Token);
                        if (condition(row)) return row;
                        await Task.Delay(100, wait.Token);
                    }
                }
                catch (OperationCanceledException exception) when (!token.IsCancellationRequested)
                {
                    throw new TimeoutException(message, exception);
                }
            }
        }
        catch
        {
            passed = false;
            throw;
        }
        finally
        {
            if (passed && evidence.Parent?.FullName == Path.GetFullPath(Path.TrimEndingDirectorySeparator(Path.GetTempPath())))
                evidence.Delete(recursive: true);
            else
                Console.WriteLine($"Jobs 进程恢复验收日志位于 {evidence.FullName}");
        }
    }

    private static async Task<DateTimeOffset> ReadStartedAsync(string gate, Guid executionId, CancellationToken token)
    {
        var marker = await File.ReadAllLinesAsync(gate + ".started", token);
        Assert.HasCount(2, marker);
        Assert.AreEqual(executionId.ToString("D"), marker[0]);
        return DateTimeOffset.ParseExact(marker[1], "O", CultureInfo.InvariantCulture);
    }
}
