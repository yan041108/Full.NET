using Full.NET.Modules.Jobs;
using Full.NET.Modules.Jobs.Execution;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using OpenTelemetry;
using OpenTelemetry.Metrics;

namespace Full.NET.UnitTests.Jobs;

/// <summary>用实际 OpenTelemetry SDK 验证 API 的手动执行失败计数注册。</summary>
[TestClass]
[DoNotParallelize]
public sealed class JobsTelemetryRegistrationTests
{
    [TestMethod]
    public async Task Api_meter_exports_zero_before_first_failure_and_counts_the_failure()
    {
        using var exporter = new FailureCounterExporter();
        using var reader = new BaseExportingMetricReader(exporter);
        var builder = Microsoft.Extensions.Hosting.Host.CreateApplicationBuilder(new HostApplicationBuilderSettings { EnvironmentName = "Testing" });
        new JobsModule().AddServices(builder.Services, builder.Configuration);
        builder.Services.ConfigureOpenTelemetryMeterProvider(metrics => metrics.AddReader(reader));
        using var host = builder.Build();
        await host.StartAsync();
        var provider = host.Services.GetRequiredService<MeterProvider>();

        Assert.IsTrue(provider.ForceFlush(5000));
        Assert.AreEqual(0L, exporter.Failed);

        JobsTelemetry.RecordFailed(retryExhausted: false);
        Assert.IsTrue(provider.ForceFlush(5000));
        Assert.AreEqual(1L, exporter.Failed);
        await host.StopAsync();
    }

    private sealed class FailureCounterExporter : BaseExporter<Metric>
    {
        public long? Failed { get; private set; }

        public override ExportResult Export(in Batch<Metric> batch)
        {
            foreach (var metric in batch)
            {
                if (metric.Name != "fullnet.jobs.execution.transitions") continue;
                foreach (ref readonly var point in metric.GetMetricPoints())
                {
                    foreach (var tag in point.Tags)
                    {
                        if (tag.Key == "outcome" && tag.Value is "failed") Failed = point.GetSumLong();
                    }
                }
            }
            return ExportResult.Success;
        }
    }
}
