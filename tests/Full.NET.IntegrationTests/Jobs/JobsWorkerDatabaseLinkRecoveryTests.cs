using System.Globalization;
using Full.NET.Abstractions.Tenancy;
using Full.NET.Data.Abstractions;
using Full.NET.IntegrationTests.Api;
using Full.NET.IntegrationTests.EnterpriseRequest;
using Full.NET.IntegrationTests.Messaging;
using Full.NET.Modules.Jobs.Contracts;
using Full.NET.Modules.Jobs.Persistence;
using Microsoft.Data.SqlClient;
using Microsoft.Extensions.DependencyInjection;
using MySqlConnector;

namespace Full.NET.IntegrationTests.Jobs;

/// <summary>两进程共享真实数据库，只暂停原 Worker 的请求，验证确认租约的期限和恢复边界。</summary>
[TestClass]
[DoNotParallelize]
public sealed class JobsWorkerDatabaseLinkRecoveryTests
{
    [TestMethod]
    [DataRow(DatabaseProvider.SqlServer)]
    [DataRow(DatabaseProvider.MySql)]
    public async Task Worker_stops_before_lease_expires_when_its_database_link_stalls(DatabaseProvider provider)
    {
        using var deadline = new CancellationTokenSource(TimeSpan.FromMinutes(4));
        var evidence = Directory.CreateTempSubdirectory("fullnet-jobs-db-link-");
        try
        {
            await VerifyAsync(provider, evidence.FullName, deadline.Token);
        }
        catch
        {
            Console.WriteLine($"Jobs 数据库链路验收日志位于 {evidence.FullName}");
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
        await JobsExecutionCancelAssertions.SeedDefinitionAndPendingExecutionAsync(api, Guid.CreateVersion7(), id,
            token, "jobs.test-lease-recovery");

        await using var observer = api.Services.CreateAsyncScope();
        observer.ServiceProvider.GetRequiredService<CurrentTenantAccessor>().SetHost();
        var query = observer.ServiceProvider.GetRequiredService<IQueryExecutor>();
        var command = observer.ServiceProvider.GetRequiredService<ICommandExecutor>();
        var link = new MessagingDatabaseFaultProxy.RequestGate();
        await using var proxy = CreateProxy(provider, database, link, out var proxiedConnection);
        var firstGate = Path.Combine(evidence, "first");
        var secondGate = Path.Combine(evidence, "second");
        var settings = new Dictionary<string, string?>
        {
            ["Jobs:Worker:BatchSize"] = "1",
            ["Jobs:Worker:MaxConcurrency"] = "1",
            ["Jobs:Worker:LeaseSeconds"] = "30",
            ["Jobs:Worker:LeaseRenewalSeconds"] = "5",
            ["Jobs:Worker:PollMilliseconds"] = "100",
        };
        var firstSettings = new Dictionary<string, string?>(settings)
        {
            ["Database:ConnectionString"] = proxiedConnection,
            ["Database:CommandTimeoutSeconds"] = "90",
        };
        await using var first = await EnterpriseRequestWorkerProcess.StartAsync(api, evidence,
            "jobs-database-link-recovery", firstGate, 1, additionalSettings: firstSettings);
        var before = await WaitForAsync(row => row.Status == JobExecutionStatuses.Running && row.LeaseId.HasValue
            && File.Exists(firstGate + ".started"), "第一个 Worker 未领取任务。");
        Assert.AreEqual(1, before.AttemptCount);
        var oldLeaseId = before.LeaseId!.Value;

        await using var second = await EnterpriseRequestWorkerProcess.StartAsync(api, evidence,
            "jobs-lease-recovery", secondGate, 2, additionalSettings: settings);
        Assert.AreNotEqual(first.Id, second.Id);
        var competing = await WaitForAsync(row => File.Exists(secondGate + ".polled"), "第二个 Worker 未执行领取查询。");
        var renewed = await WaitForAsync(row => row.LeaseExpiresAtUtc > competing.LeaseExpiresAtUtc,
            "第一个 Worker 未成功续租。");
        Assert.AreEqual(oldLeaseId, renewed.LeaseId);

        // 只暂停第一个 Worker 的数据库请求。后端命令超时大于租期，不能作为处理器的止损期限。
        var pausedAt = DateTimeOffset.UtcNow;
        link.Pause();
        await link.Held.WaitAsync(TimeSpan.FromSeconds(10), token);
        var abandoned = await ReadAsync(token);
        Assert.AreEqual(oldLeaseId, abandoned.LeaseId);
        Assert.IsNotNull(abandoned.LeaseExpiresAtUtc);
        await WaitForAsync(_ => File.Exists(firstGate + ".cancelled"), "数据库链路无响应时原处理器未收到取消。");
        var cancelledAt = DateTimeOffset.ParseExact(await File.ReadAllTextAsync(firstGate + ".cancelled", token),
            "O", CultureInfo.InvariantCulture);
        Assert.IsTrue(cancelledAt >= pausedAt && cancelledAt < abandoned.LeaseExpiresAtUtc,
            $"处理器取消时间 {cancelledAt:O} 必须在旧租约到期 {abandoned.LeaseExpiresAtUtc:O} 前。");

        var recovered = await WaitForAsync(row => row.Status == JobExecutionStatuses.Running && row.AttemptCount == 2
            && row.LeaseId.HasValue && File.Exists(secondGate + ".started"), "到期后第二个 Worker 未接手原执行。");
        Assert.AreNotEqual(oldLeaseId, recovered.LeaseId);
        var secondMarker = await File.ReadAllLinesAsync(secondGate + ".started", token);
        Assert.AreEqual(id.ToString("D"), secondMarker[0]);
        Assert.IsTrue(DateTimeOffset.ParseExact(secondMarker[1], "O", CultureInfo.InvariantCulture) >= abandoned.LeaseExpiresAtUtc);

        await File.WriteAllTextAsync(firstGate + ".observe-reconnect", string.Empty, token);
        link.Resume();
        await WaitForAsync(_ => File.Exists(firstGate + ".reconnected"), "原 Worker 恢复链路后未重新执行领取查询。");
        var staleWrite = await command.ExecuteAsync(JobSql.MarkExecutionSucceeded,
            JobsSqlParameters.Create(("Id", id), ("LeaseId", oldLeaseId), ("AttemptLogJson", (string?)null),
                ("SucceededStatus", JobExecutionStatuses.Succeeded), ("RunningStatus", JobExecutionStatuses.Running),
                ("FinishedAtUtc", DateTimeOffset.UtcNow)), token);
        Assert.AreEqual(0, staleWrite);
        Assert.AreEqual(recovered.LeaseId, (await ReadAsync(token)).LeaseId);

        await File.WriteAllTextAsync(secondGate + ".release", string.Empty, token);
        var final = await WaitForAsync(row => row.Status == JobExecutionStatuses.Succeeded, "新租约未成功落账。");
        Assert.AreEqual(id, final.Id);
        Assert.AreEqual(2, final.AttemptCount);
        Assert.IsNotNull(final.FinishedAtUtc);
        Assert.IsNull(final.LeaseId);
        Assert.IsNull(final.LeaseExpiresAtUtc);

        async Task<JobExecutionRecord> ReadAsync(CancellationToken cancellationToken) =>
            await query.QuerySingleOrDefaultAsync<JobExecutionRecord>(JobSql.FindExecutionById,
                JobsSqlParameters.Create(("Id", id)), cancellationToken)
            ?? throw new InvalidOperationException("执行记录在链路故障验收期间消失。");

        async Task<JobExecutionRecord> WaitForAsync(Func<JobExecutionRecord, bool> predicate, string message)
        {
            using var wait = CancellationTokenSource.CreateLinkedTokenSource(token);
            wait.CancelAfter(TimeSpan.FromSeconds(45));
            try
            {
                while (true)
                {
                    var row = await ReadAsync(wait.Token);
                    if (predicate(row)) return row;
                    await Task.Delay(100, wait.Token);
                }
            }
            catch (OperationCanceledException exception) when (!token.IsCancellationRequested)
            {
                throw new TimeoutException(message, exception);
            }
        }
    }

    private static MessagingDatabaseFaultProxy CreateProxy(DatabaseProvider provider, string source,
        MessagingDatabaseFaultProxy.RequestGate link, out string connection)
    {
        if (provider == DatabaseProvider.SqlServer)
        {
            var sql = new SqlConnectionStringBuilder(source) { ConnectTimeout = 60 };
            var port = int.Parse(sql.DataSource.Split(',')[^1], CultureInfo.InvariantCulture);
            var proxy = new MessagingDatabaseFaultProxy(port, requestGate: link);
            sql.DataSource = $"127.0.0.1,{proxy.Port}";
            connection = sql.ConnectionString;
            return proxy;
        }

        var mysql = new MySqlConnectionStringBuilder(source) { Server = "127.0.0.1", ConnectionTimeout = 60 };
        var listener = new MessagingDatabaseFaultProxy((int)mysql.Port, requestGate: link);
        mysql.Port = (uint)listener.Port;
        connection = mysql.ConnectionString;
        return listener;
    }
}
