using System.Diagnostics.Metrics;
using Full.NET.Hosting.Observability;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using OpenTelemetry;
using OpenTelemetry.Metrics;

namespace Full.NET.UnitTests.Hosting;

/// <summary>同一请求同时触发多项条件时只进入一种结果，业务拒绝不计入分母。</summary>
[TestClass]
[DoNotParallelize]
public sealed class ApiAvailabilityTests
{
    [TestMethod]
    [DataRow(200, 1000, false, false, false, "good")]
    [DataRow(200, 1001, false, false, false, "slow")]
    [DataRow(403, 1500, false, false, false, null)]
    [DataRow(401, 1500, false, false, false, null)]
    [DataRow(422, 1500, false, false, false, null)]
    [DataRow(429, 1500, false, false, true, null)]
    [DataRow(429, 1500, false, false, false, "overload")]
    [DataRow(503, 1500, false, false, true, "server_error")]
    [DataRow(504, 1500, true, true, false, "timeout")]
    [DataRow(408, 1500, false, true, false, "timeout")]
    [DataRow(200, 1500, true, false, false, "server_error")]
    [DataRow(200, 1500, true, true, false, null)]
    public void Classify_counts_each_eligible_request_once(int status, int elapsedMs, bool failed,
        bool aborted, bool quotaWindow, string? expected)
    {
        Assert.AreEqual(expected, ApiAvailability.Classify(status, TimeSpan.FromMilliseconds(elapsedMs),
            new ApiLatencyBudget(1000).Limit, failed, aborted, quotaWindow));
    }

    [TestMethod]
    public async Task Host_defaults_export_the_availability_counter_through_the_registered_meter()
    {
        var builder = Microsoft.Extensions.Hosting.Host.CreateApplicationBuilder(
            new HostApplicationBuilderSettings { EnvironmentName = Environments.Development });
        // 不允许本机外部采集器配置影响隔离验收，仍使用正式宿主的 Meter 注册。
        builder.Configuration["OTEL_EXPORTER_OTLP_ENDPOINT"] = null;
        builder.AddFullNetServiceDefaults();
        using var exporter = new AvailabilityExporter();
        using var reader = new BaseExportingMetricReader(exporter);
        builder.Services.ConfigureOpenTelemetryMeterProvider(metrics => metrics.AddReader(reader));
        using var host = builder.Build();
        await host.StartAsync();
        try
        {
            var provider = host.Services.GetRequiredService<MeterProvider>();
            var context = new DefaultHttpContext();
            context.Request.Path = "/api/v1/me";
            await ApiAvailability.InvokeAsync(context, request =>
            {
                request.Response.StatusCode = StatusCodes.Status503ServiceUnavailable;
                return Task.CompletedTask;
            });
            Assert.IsTrue(provider.ForceFlush(5000));
            Assert.AreEqual(1L, exporter.Errors);
        }
        finally
        {
            await host.StopAsync();
        }
    }

    private sealed class AvailabilityExporter : BaseExporter<Metric>
    {
        public long Errors { get; private set; }

        public override ExportResult Export(in Batch<Metric> batch)
        {
            foreach (var metric in batch)
            {
                if (metric.Name != "fullnet.api.slo.requests") continue;
                foreach (ref readonly var point in metric.GetMetricPoints())
                {
                    foreach (var tag in point.Tags)
                    {
                        if (tag.Key == "outcome" && tag.Value is "server_error") Errors = point.GetSumLong();
                    }
                }
            }
            return ExportResult.Success;
        }
    }

    [TestMethod]
    public async Task Pipeline_emits_only_one_bounded_outcome_per_eligible_request()
    {
        var observed = new List<string>();
        using var listener = new MeterListener();
        listener.InstrumentPublished = (instrument, source) =>
        {
            if (instrument.Meter.Name == ApiAvailability.MeterName)
                source.EnableMeasurementEvents(instrument);
        };
        listener.SetMeasurementEventCallback<long>((instrument, count, tags, _) =>
        {
            Assert.AreEqual("fullnet.api.slo.requests", instrument.Name);
            Assert.AreEqual(1L, count);
            Assert.AreEqual(1, tags.Length);
            Assert.AreEqual("outcome", tags[0].Key);
            observed.Add((string)tags[0].Value!);
        });
        listener.Start();

        static Task SendAsync(int status, bool quota = false, string path = "/api/v1/me", string method = "GET")
        {
            var context = new DefaultHttpContext();
            context.Request.Path = path;
            context.Request.Method = method;
            return ApiAvailability.InvokeAsync(context, request =>
            {
                if (quota) ApiAvailability.MarkQuotaWindow(request);
                request.Response.StatusCode = status;
                return Task.CompletedTask;
            });
        }

        await SendAsync(200);
        await SendAsync(429, quota: true);
        await SendAsync(429);
        await SendAsync(403);
        await SendAsync(500, path: "/health/ready");
        await SendAsync(500, method: "OPTIONS");
        await SendAsync(504);
        await SendAsync(503);
        var failed = new DefaultHttpContext();
        failed.Request.Path = "/api/v1/me";
        await Assert.ThrowsExactlyAsync<InvalidOperationException>(() =>
            ApiAvailability.InvokeAsync(failed, _ => throw new InvalidOperationException()));
        CollectionAssert.AreEqual(new[] { "good", "overload", "timeout", "server_error", "server_error" },
            observed.ToArray());
    }

    [TestMethod]
    public void Budget_must_be_positive()
    {
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => new ApiLatencyBudget(0));
    }
}
