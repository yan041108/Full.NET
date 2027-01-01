using System.Diagnostics.Metrics;
using Full.NET.Modules.Jobs.Execution;

namespace Full.NET.Host.Worker;

/// <summary>只在测试进程中挂起处理器，轮询、领取、续租和终态写入沿正式 Worker 管线执行。</summary>
internal static class JobsLeaseRecoveryFixture
{
    internal static bool TryRegister(IServiceCollection services, IConfiguration configuration, HashSet<ServiceDescriptor> existing)
    {
        var mode = configuration["RecoveryFixture:Pause"];
        var scheduledHttp = mode == "jobs-http-schedule";
        if (!scheduledHttp && mode is not ("jobs-lease-recovery" or "jobs-database-link-recovery")) return false;
        foreach (var descriptor in services.Where(d => d.ServiceType == typeof(IHostedService) && !existing.Contains(d)
            && d.ImplementationType?.Name != "JobExecutionHostedProcessor"
            && !(scheduledHttp && d.ImplementationType?.Name == "JobsControlPlaneHostedProcessor")).ToArray())
            services.Remove(descriptor);

        // Cron 验收保留正式派发和执行，HTTP 请求沿正式客户端发出。
        if (scheduledHttp) return true;
        var gate = configuration["RecoveryFixture:GateFile"]
            ?? throw new InvalidOperationException("缺少 Jobs 租约恢复测试闸门。");
        services.Insert(0, ServiceDescriptor.Singleton<IHostedService>(_ =>
            new ClaimWitness(gate, watchReconnect: mode == "jobs-database-link-recovery")));
        services.AddSingleton<IJobHandlerExecutor>(new PausingHandler(gate));
        return true;
    }

    private static async Task PublishAsync(string file, string value, CancellationToken token)
    {
        var temporary = file + ".tmp";
        await File.WriteAllTextAsync(temporary, value, token);
        File.Move(temporary, file);
    }

    private sealed class PausingHandler(string gate) : IJobHandlerExecutor
    {
        public string HandlerKind => "jobs.test-lease-recovery";

        public async Task ExecuteAsync(JobExecutionContext context, CancellationToken cancellationToken)
        {
            await PublishAsync(gate + ".started",
                FormattableString.Invariant($"{context.ExecutionId:D}\n{DateTimeOffset.UtcNow:O}"), cancellationToken);
            try
            {
                while (!File.Exists(gate + ".release"))
                    await Task.Delay(100, cancellationToken);
            }
            catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
            {
                await PublishAsync(gate + ".cancelled", FormattableString.Invariant($"{DateTimeOffset.UtcNow:O}"),
                    CancellationToken.None);
                throw;
            }
        }
    }

    private sealed class ClaimWitness(string gate, bool watchReconnect) : BackgroundService
    {
        protected override async Task ExecuteAsync(CancellationToken stoppingToken)
        {
            var attempted = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
            var reconnected = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
            using var listener = new MeterListener
            {
                InstrumentPublished = (instrument, monitor) =>
                {
                    if (instrument.Meter.Name == "fullnet.data.dapper" && instrument.Name == "fullnet.data.sql.executions")
                        monitor.EnableMeasurementEvents(instrument);
                }
            };
            listener.SetMeasurementEventCallback<long>((_, _, tags, _) =>
            {
                var claim = false;
                var success = false;
                foreach (var tag in tags)
                {
                    if (tag.Key == "statement_name")
                        claim = tag.Value is "jobs.acquire_host_executions.sql_server" or "jobs.select_claimable_host_execution_ids.mysql";
                    if (tag.Key == "outcome") success = tag.Value is "success";
                }
                if (claim && success && !attempted.TrySetResult() && watchReconnect && File.Exists(gate + ".observe-reconnect"))
                    reconnected.TrySetResult();
            });
            listener.Start();
            await attempted.Task.WaitAsync(stoppingToken);
            await PublishAsync(gate + ".polled", string.Empty, stoppingToken);
            if (watchReconnect)
            {
                await reconnected.Task.WaitAsync(stoppingToken);
                await PublishAsync(gate + ".reconnected", string.Empty, stoppingToken);
            }
        }
    }
}
