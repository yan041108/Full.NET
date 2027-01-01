using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using OpenTelemetry.Metrics;

namespace Full.NET.Modules.Jobs.Execution;

/// <summary>在 API 接收请求以及 Worker 开始领取前初始化失败计数。</summary>
internal sealed class JobsTelemetryInitializer(IServiceProvider services) : IHostedService
{
    public Task StartAsync(CancellationToken cancellationToken)
    {
        // 确保 SDK 已订阅 Meter 后再记录零值，首个失败才能产生可观测的增量。
        services.GetRequiredService<MeterProvider>();
        JobsTelemetry.InitializeFailureCounter();
        return Task.CompletedTask;
    }

    public Task StopAsync(CancellationToken cancellationToken) => Task.CompletedTask;
}
