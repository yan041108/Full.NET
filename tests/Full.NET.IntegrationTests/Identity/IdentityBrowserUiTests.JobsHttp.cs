using Full.NET.Data.Abstractions;
using Full.NET.IntegrationTests.Api;
using Full.NET.IntegrationTests.EnterpriseRequest;
using Full.NET.IntegrationTests.NativeAot;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.Logging;

namespace Full.NET.IntegrationTests.Identity;

public sealed partial class IdentityBrowserUiTests
{
    /// <summary>真实 Vue 创建 HTTP 任务，独立 Worker 处理到期计划，并检查生产环境的出站限制。</summary>
    [TestMethod]
    [DoNotParallelize]
    [DataRow(DatabaseProvider.SqlServer, false)]
    [DataRow(DatabaseProvider.MySql, false)]
    [DataRow(DatabaseProvider.SqlServer, true)]
    [DataRow(DatabaseProvider.MySql, true)]
    public Task Real_browser_jobs_http_cron_dispatch_and_production_gate(DatabaseProvider provider, bool production)
        => RunBrowserAsync(provider, false, false, jobsHttpProduction: production);

    private static WebApplication CreateJobReceiver(JobsHttpReceipt receipt)
    {
        var builder = WebApplication.CreateSlimBuilder(new WebApplicationOptions { EnvironmentName = "Testing" });
        builder.Logging.ClearProviders();
        builder.WebHost.UseUrls("http://127.0.0.1:0");
        var receiver = builder.Build();
        receiver.MapPost("/job", () =>
        {
            receipt.Record();
            return Results.NoContent();
        });
        return receiver;
    }

    private static ProductionLogHostTestAssets CreateJobsProductionAssets(string repository)
        => new(Path.Combine(repository, ".tmp"));

    private static async Task<EnterpriseRequestWorkerProcess> StartScheduledJobsWorkerAsync(
        FullNetApiFactory factory, WebApplication receiver, ProductionLogHostTestAssets? productionAssets,
        string root, Dictionary<string, string> environment)
    {
        const string mode = "jobs-http-schedule";
        using var readiness = new CancellationTokenSource(TimeSpan.FromSeconds(20));
        await receiver.StartAsync(readiness.Token);
        environment["FULLNET_BFF_JOBS_HTTP_URL"] = new Uri(new Uri(receiver.Urls.Single()), "/job").AbsoluteUri;
        environment["FULLNET_BFF_JOBS_HTTP_STATUS"] = productionAssets is null ? "succeeded" : "failed";
        var settings = new Dictionary<string, string?>
        {
            ["Jobs:Http:AllowPrivateNetwork"] = "true",
            ["Jobs:Worker:PollMilliseconds"] = "200",
        };

        if (productionAssets is not null)
        {
            await productionAssets.ApplyToAsync(settings);
            // 生产夹具关闭实时推送，清空进程助手为 Testing 共用的 Backplane 配置。
            settings["Realtime:RedisBackplaneConnectionString"] = string.Empty;
            // 拒绝在 Production 放宽私网限制，与执行阶段拒绝回环目标分别取证。
            await Assert.ThrowsAsync<InvalidOperationException>(async () =>
            {
                await using var invalid = await EnterpriseRequestWorkerProcess.StartAsync(factory, root, mode,
                    Path.Combine(root, "invalid-worker"), 0, additionalSettings: settings);
            });
            var logs = new List<string>();
            foreach (var path in Directory.EnumerateFiles(root, "worker-0-*.log"))
                logs.Add(await File.ReadAllTextAsync(path));
            Assert.IsTrue(logs.Any(log => log.Contains("Jobs:Http:AllowPrivateNetwork must remain false in Production.",
                StringComparison.Ordinal)), "Production 拒绝启动必须源于 Jobs 私网配置门禁。");
            settings["Jobs:Http:AllowPrivateNetwork"] = "false";
        }

        return await EnterpriseRequestWorkerProcess.StartAsync(factory, root, mode,
            Path.Combine(root, "jobs-http-worker"), 1, additionalSettings: settings);
    }

    private sealed class JobsHttpReceipt
    {
        private int _count;

        internal int Count => Volatile.Read(ref _count);
        internal void Record() => Interlocked.Increment(ref _count);
    }
}
