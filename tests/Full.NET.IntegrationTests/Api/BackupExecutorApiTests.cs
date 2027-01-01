using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using Full.NET.Abstractions.Results;
using Full.NET.Abstractions.Tenancy;
using Full.NET.Data.Abstractions;
using Full.NET.IntegrationTests.Data;
using Full.NET.Modules.Platform.Contracts;
using Microsoft.Extensions.DependencyInjection;

namespace Full.NET.IntegrationTests.Api;

/// <summary>使用真实数据库验证备份目录、运行结果筛选和受控产物下载。</summary>
[TestClass]
[DoNotParallelize]
public sealed class BackupExecutorApiTests
{
    private const string BasePath = "/api/v1/platform/backup-executor";
    private const string ArtifactName = "sample.dump";
    private static readonly byte[] Artifact = "fullnet backup artifact"u8.ToArray();
    private static readonly SqlStatement InsertRun = new(
        "test.insert_backup_run",
        """
        INSERT INTO fn_platform_backup_run (
            Id, TaskId, Status, StartedAtUtc, CompletedAtUtc,
            ArtifactFileName, ArtifactSizeBytes, ArtifactContentType, CreatedAtUtc)
        VALUES (
            @Id, @TaskId, @Status, @StartedAtUtc, @CompletedAtUtc,
            @ArtifactFileName, @ArtifactSizeBytes, @ArtifactContentType, @StartedAtUtc)
        """,
        SqlDataScope.HostOnly);

    [TestMethod]
    [DataRow(DatabaseProvider.SqlServer, "sql-server-full")]
    [DataRow(DatabaseProvider.MySql, "mysql-full")]
    [DataRow(DatabaseProvider.PostgreSql, "postgresql-full")]
    [DataRow(DatabaseProvider.Oracle, "oracle-full")]
    public async Task Runs_filter_and_page_and_artifact_download_requires_its_own_permission(
        DatabaseProvider provider, string taskKey)
    {
        using var timeout = new CancellationTokenSource(TimeSpan.FromMinutes(6));
        var ct = timeout.Token;
        await using var database = provider switch
        {
            DatabaseProvider.PostgreSql => await AdditionalDatabaseFixture.StartPostgreSqlAsync(ct),
            DatabaseProvider.Oracle => await AdditionalDatabaseFixture.StartAsync(provider, ct),
            _ => null
        };
        var connection = provider switch
        {
            DatabaseProvider.SqlServer => await SharedDatabaseFixture.CreateSqlServerDatabaseAsync(),
            DatabaseProvider.MySql => await SharedDatabaseFixture.CreateMySqlDatabaseAsync(),
            _ => database!.ConnectionString
        };
        var root = Directory.CreateTempSubdirectory("fullnet-backup-executor-");
        try
        {
            var taskDirectory = root.CreateSubdirectory(taskKey);
            await File.WriteAllBytesAsync(Path.Combine(taskDirectory.FullName, ArtifactName), Artifact, ct);
            using var factory = new FullNetApiFactory(provider, connection, new Dictionary<string, string?>
            {
                ["FullNet:Platform:BackupExecutor:ArtifactRootPath"] = root.FullName
            });
            await factory.InitializeAsync(ct);
            using var reader = factory.CreateClientForHost("localhost");
            reader.DefaultRequestHeaders.Authorization = new("Bearer", await factory.CreateHostAccessTokenAsync(
                [PlatformPermissions.BackupTasksRead, PlatformPermissions.BackupRunsRead], ct));
            var status = await GetAsync<BackupExecutorStatusResponse>(reader, "/status", ct);
            Assert.IsTrue(status.ArtifactRootExists);
            Assert.IsGreaterThanOrEqualTo(4, status.EnabledTaskCount);
            var tasks = await GetAsync<BackupTaskResponse[]>(reader, "/tasks", ct);
            var task = tasks.Single(item => item.TaskKey == taskKey);
            var otherTask = tasks.First(item => item.Id != task.Id);
            Assert.AreEqual(task, await GetAsync<BackupTaskResponse>(reader, $"/tasks/{task.Id:D}", ct));

            var started = new DateTimeOffset(2026, 12, 1, 15, 30, 0, TimeSpan.Zero);
            var succeeded = await RecordRunAsync(factory, task.Id, BackupRunStatuses.Succeeded, started, ct);
            var failed = await RecordRunAsync(factory, task.Id, BackupRunStatuses.Failed, started.AddHours(-2), ct);
            var other = await RecordRunAsync(factory, otherTask.Id, BackupRunStatuses.Running, started.AddHours(2), ct);

            var unfiltered = await GetAsync<PagedResult<BackupRunResponse>>(reader, "/runs", ct);
            Assert.AreEqual(3L, unfiltered.Total);
            CollectionAssert.AreEqual(new[] { other, succeeded, failed }, unfiltered.Items.Select(run => run.Id).ToArray());

            var taskFilter = $"/runs?taskId={task.Id:D}&pageSize=1";
            var first = await GetAsync<PagedResult<BackupRunResponse>>(reader, taskFilter, ct);
            var second = await GetAsync<PagedResult<BackupRunResponse>>(reader, taskFilter + "&page=2", ct);
            Assert.AreEqual(2L, first.Total);
            Assert.AreEqual(2L, second.Total);
            Assert.AreEqual(succeeded, first.Items.Single().Id);
            Assert.AreEqual(failed, second.Items.Single().Id);

            // 边界传入带偏移的时间，先换算为 UTC，再按闭区间包含原记录。
            var boundary = Uri.EscapeDataString(started.ToOffset(TimeSpan.FromHours(8)).ToString("O"));
            var filtered = await GetAsync<PagedResult<BackupRunResponse>>(
                reader, $"/runs?status=succeeded&fromUtc={boundary}&toUtc={boundary}", ct);
            Assert.AreEqual(1L, filtered.Total);
            var run = filtered.Items.Single();
            Assert.AreEqual(succeeded, run.Id);
            Assert.AreEqual(started, run.StartedAtUtc);
            Assert.AreEqual(TimeSpan.Zero, run.StartedAtUtc.Offset);
            Assert.IsTrue(run.CanDownload);
            Assert.IsFalse(second.Items.Single().CanDownload);
            Assert.AreEqual(run, await GetAsync<BackupRunResponse>(reader, $"/runs/{succeeded:D}", ct));

            var distantPage = await GetAsync<PagedResult<BackupRunResponse>>(
                reader, $"/runs?page={int.MaxValue}&pageSize=100", ct);
            Assert.AreEqual(3L, distantPage.Total);
            Assert.IsEmpty(distantPage.Items);
            var emptyTask = await GetAsync<PagedResult<BackupRunResponse>>(reader, $"/runs?taskId={Guid.Empty:D}", ct);
            Assert.AreEqual(0L, emptyTask.Total);
            Assert.IsEmpty(emptyTask.Items);

            var downloadPath = $"{BasePath}/runs/{succeeded:D}/download";
            using var denied = await reader.GetAsync(downloadPath, ct);
            Assert.AreEqual(HttpStatusCode.Forbidden, denied.StatusCode);
            using var downloader = factory.CreateClientForHost("localhost");
            downloader.DefaultRequestHeaders.Authorization = new("Bearer",
                await factory.CreateHostAccessTokenAsync([PlatformPermissions.BackupRunsDownload], ct));
            using var request = new HttpRequestMessage(HttpMethod.Get, downloadPath);
            request.Headers.Range = new RangeHeaderValue(2, 7);
            using var response = await downloader.SendAsync(request, ct);
            Assert.AreEqual(HttpStatusCode.PartialContent, response.StatusCode, await response.Content.ReadAsStringAsync(ct));
            Assert.AreEqual(new ContentRangeHeaderValue(2, 7, Artifact.Length), response.Content.Headers.ContentRange);
            CollectionAssert.AreEqual(Artifact[2..8], await response.Content.ReadAsByteArrayAsync(ct));
            using var failedDownload = await downloader.GetAsync($"{BasePath}/runs/{failed:D}/download", ct);
            Assert.AreEqual(HttpStatusCode.BadRequest, failedDownload.StatusCode);
        }
        finally
        {
            root.Delete(recursive: true);
        }
    }

    private static async Task<T> GetAsync<T>(HttpClient client, string path, CancellationToken ct)
    {
        using var response = await client.GetAsync(BasePath + path, ct);
        Assert.AreEqual(HttpStatusCode.OK, response.StatusCode, await response.Content.ReadAsStringAsync(ct));
        var body = await response.Content.ReadFromJsonAsync<T>(ct);
        Assert.IsNotNull(body);
        return body;
    }

    private static async Task<Guid> RecordRunAsync(
        FullNetApiFactory factory, Guid taskId, string status, DateTimeOffset started, CancellationToken ct)
    {
        await using var scope = factory.Services.CreateAsyncScope();
        scope.ServiceProvider.GetRequiredService<ICurrentTenantContextWriter>().SetHost();
        // 模拟部署侧执行器登记运行结果，只使用测试目录中的产物。
        var id = Guid.CreateVersion7();
        var succeeded = status == BackupRunStatuses.Succeeded;
        var parameters = new Dictionary<string, object?>
        {
            ["Id"] = id,
            ["TaskId"] = taskId,
            ["Status"] = status,
            ["StartedAtUtc"] = started,
            ["CompletedAtUtc"] = status == BackupRunStatuses.Running ? null : started.AddMinutes(1),
            ["ArtifactFileName"] = succeeded ? ArtifactName : null,
            ["ArtifactSizeBytes"] = succeeded ? Artifact.LongLength : null,
            ["ArtifactContentType"] = succeeded ? "application/octet-stream" : null
        };
        Assert.AreEqual(1, await scope.ServiceProvider.GetRequiredService<ICommandExecutor>().ExecuteAsync(InsertRun, parameters, ct));
        return id;
    }
}
