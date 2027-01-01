using Full.NET.Abstractions.Results;
using Full.NET.Abstractions.Time;
using Full.NET.Data.Dapper;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace Full.NET.Modules.Notifications.Execution;

/// <summary>Worker 轮询投递；满批立即继续，未满才等待 Poll。</summary>
internal sealed class NotificationDeliveryHostedProcessor(
    IServiceScopeFactory scopeFactory,
    IClock clock,
    IOptions<NotificationDeliveryWorkerOptions> options,
    ILogger<NotificationDeliveryHostedProcessor> logger) : BackgroundService
{
    private readonly NotificationDeliveryWorkerOptions _options = options.Value;
    private readonly DistributedQueueScanState _claimScan = new();
    private DateTimeOffset _nextBacklogSampleAtUtc = DateTimeOffset.MinValue;

    internal TimeSpan PollingDelay => TimeSpan.FromMilliseconds(_options.PollMilliseconds);

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        if (!_options.Enabled)
        {
            logger.LogInformation("Notification delivery is disabled by Worker configuration.");
            return;
        }

        while (!stoppingToken.IsCancellationRequested)
        {
            var processedCount = 0;
            TimeSpan? capacityDelay = null;
            try
            {
                processedCount = await ProcessOnceAsync(stoppingToken).ConfigureAwait(false);
            }
            catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
            {
                break;
            }
            catch (ServiceCapacityExceededException exception)
            {
                // 准入压力遵守数据库等待提示，并用有界抖动错开多个通知实例的重试。
                var pollingDelay = PollingDelay;
                var minimum = exception.RetryAfter > pollingDelay ? exception.RetryAfter : pollingDelay;
                var jitterLimit = Math.Min(pollingDelay.TotalMilliseconds / 4, 1000);
                capacityDelay = minimum + TimeSpan.FromMilliseconds(Random.Shared.NextDouble() * jitterLimit);
                logger.LogWarning("Notification delivery polling delayed by database capacity ({CapacityFailure}) for {RetryDelayMilliseconds} ms.",
                    exception.Kind, capacityDelay.Value.TotalMilliseconds);
            }
            catch (Exception exception)
            {
                logger.LogError(exception, "Notification delivery worker iteration failed.");
            }

            var delay = capacityDelay ?? GetDelayAfterBatch(processedCount);
            if (delay > TimeSpan.Zero)
            {
                await Task.Delay(delay, stoppingToken).ConfigureAwait(false);
            }
        }
    }

    internal async Task<int> ProcessOnceAsync(CancellationToken cancellationToken)
    {
        await using var scope = scopeFactory.CreateAsyncScope();
        var processor = scope.ServiceProvider.GetRequiredService<NotificationDeliveryBatchProcessor>();
        var observedAtUtc = clock.UtcNow;
        if (observedAtUtc >= _nextBacklogSampleAtUtc)
        {
            _nextBacklogSampleAtUtc = observedAtUtc.AddSeconds(_options.BacklogSampleSeconds);
            try
            {
                await processor.SampleBacklogAsync(cancellationToken).ConfigureAwait(false);
            }
            catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
            {
                throw;
            }
            catch (Exception exception)
            {
                logger.LogWarning(exception, "Notification delivery backlog sampling failed.");
            }
        }

        return await processor.ProcessPendingAsync(cancellationToken, _claimScan).ConfigureAwait(false);
    }

    internal TimeSpan GetDelayAfterBatch(int processedCount) =>
        processedCount >= _options.BatchSize ? TimeSpan.Zero : PollingDelay;
}
