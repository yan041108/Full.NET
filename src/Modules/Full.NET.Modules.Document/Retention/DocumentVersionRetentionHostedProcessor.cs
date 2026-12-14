using Full.NET.Abstractions.Tenancy;
using Full.NET.Modules.Document.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace Full.NET.Modules.Document.Retention;

/// <summary>在 Worker 中按最新保留设置分批清理历史版本。</summary>
/// <remarks>每轮先从数据库刷新设置；刷新失败则跳过清理，并按轮询间隔等待下一轮。</remarks>
internal sealed class DocumentVersionRetentionHostedProcessor(
    IServiceScopeFactory scopeFactory,
    DocumentVersionRetentionSettingsBootstrap settingsBootstrap,
    IOptionsMonitor<DocumentVersionRetentionOptions> options,
    ILogger<DocumentVersionRetentionHostedProcessor> logger) : BackgroundService
{
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        while (!stoppingToken.IsCancellationRequested)
        {
            try
            {
                await ProcessOnceAsync(stoppingToken).ConfigureAwait(false);
            }
            catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
            {
                break;
            }
            catch (Exception exception)
            {
                DocumentVersionRetentionHostedProcessorLog.IterationFailed(logger, exception);
            }

            var delay = TimeSpan.FromSeconds(Math.Max(options.CurrentValue.PollSeconds, 60));
            await Task.Delay(delay, stoppingToken).ConfigureAwait(false);
        }
    }

    /// <summary>刷新保留设置，并在独立的 Host 作用域内执行一轮清理。</summary>
    /// <param name="cancellationToken">本轮操作的取消令牌。</param>
    /// <returns>本轮处理和删除的计数；清理禁用时返回空结果。</returns>
    internal async Task<DocumentVersionRetentionResult> ProcessOnceAsync(
        CancellationToken cancellationToken)
    {
        // API 与 Worker 位于不同进程；每轮先重读，包括此前禁用的状态，才能发现启停和收紧策略。
        // 数据库读取失败直接结束本轮，不得按陈旧的宽松策略执行删除。
        await settingsBootstrap.ReloadAsync(cancellationToken).ConfigureAwait(false);
        var currentOptions = options.CurrentValue;
        if (currentOptions.MaximumRetainedHistoryVersions <= 0)
        {
            return DocumentVersionRetentionResult.Empty;
        }

        await using var scope = scopeFactory.CreateAsyncScope();
        var currentTenant = scope.ServiceProvider.GetRequiredService<ICurrentTenantContextWriter>();
        currentTenant.SetHost();
        try
        {
            var result = await scope.ServiceProvider
                .GetRequiredService<DocumentVersionRetentionRunner>()
                .RunOnceAsync(currentOptions, cancellationToken)
                .ConfigureAwait(false);
            DocumentVersionRetentionHostedProcessorLog.IterationCompleted(
                logger,
                result.VersionsDeleted,
                result.ItemsProcessed);
            return result;
        }
        finally
        {
            currentTenant.Clear();
        }
    }
}

internal static partial class DocumentVersionRetentionHostedProcessorLog
{
    [LoggerMessage(
        EventId = 4701,
        Level = LogLevel.Information,
        Message = "Document version retention deleted {DeletedVersions} versions across {ItemsProcessed} items")]
    public static partial void IterationCompleted(
        ILogger logger,
        int deletedVersions,
        int itemsProcessed);

    [LoggerMessage(
        EventId = 4702,
        Level = LogLevel.Error,
        Message = "Document version retention iteration failed")]
    public static partial void IterationFailed(
        ILogger logger,
        Exception exception);
}
