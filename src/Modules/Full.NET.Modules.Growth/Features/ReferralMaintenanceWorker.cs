using Full.NET.Abstractions.Tenancy;
using Full.NET.Modules.Growth.Persistence;
using Full.NET.Modules.Tenancy.Contracts;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;

namespace Full.NET.Modules.Growth.Features;

/// <summary>在可信租户产品内分批处理推广来源和观察原单。</summary>
internal sealed partial class ReferralMaintenanceWorker(IServiceScopeFactory scopes, ILogger<ReferralMaintenanceWorker> logger)
    : BackgroundService
{
    private const int BatchesPerCycle = 4;

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        using var timer = new PeriodicTimer(TimeSpan.FromMinutes(1));
        while (await timer.WaitForNextTickAsync(stoppingToken).ConfigureAwait(false))
            await RunOnceAsync(stoppingToken).ConfigureAwait(false);
    }

    internal async Task RunOnceAsync(CancellationToken stoppingToken)
    {
        await using var directory = scopes.CreateAsyncScope();
        var products = directory.ServiceProvider.GetRequiredService<IProductAdmission>();
        foreach (var product in products.MaintenanceScopes())
        {
            stoppingToken.ThrowIfCancellationRequested();
            using var timeout = CancellationTokenSource.CreateLinkedTokenSource(stoppingToken);
            timeout.CancelAfter(TimeSpan.FromSeconds(30));
            try
            {
                await using var scope = scopes.CreateAsyncScope();
                var services = scope.ServiceProvider;
                var current = services.GetRequiredService<ICurrentTenantContextWriter>();
                current.SetHost();
                try
                {
                    var tenant = await services.GetRequiredService<IActiveTenantContextResolver>()
                        .ResolveActiveByIdAsync(product.TenantId, timeout.Token).ConfigureAwait(false);
                    if (tenant is null)
                        continue;
                    current.SetTenant(tenant);
                    bool CanMaintain() => products.MaintenanceScopes().Any(x => x.TenantId == product.TenantId
                        && x.ProductCode == product.ProductCode && x.Version == product.Version);
                    await RunProductTaskAsync("观察核验", ct => services.GetRequiredService<ReferralObservations>()
                        .VerifyDueAsync(product, CanMaintain, ct), stoppingToken).ConfigureAwait(false);
                    await RunProductTaskAsync("结算投递", ct => services.GetRequiredService<ReferralSettlementDispatch>()
                        .EnqueueAsync(product, CanMaintain, ct), stoppingToken).ConfigureAwait(false);
                    await RunProductTaskAsync("来源清理", async ct =>
                    {
                        var retention = services.GetRequiredService<ReferralSourceRetention>();
                        for (var batch = 0; batch < BatchesPerCycle && CanMaintain(); batch++)
                        {
                            if (await retention.PruneBatchAsync(product, ct).ConfigureAwait(false) < ReferralRetentionSql.BatchSize)
                                break;
                        }
                    }, stoppingToken).ConfigureAwait(false);
                }
                finally
                {
                    current.Clear();
                }
            }
            catch (Exception ex) when (!stoppingToken.IsCancellationRequested)
            {
                Failed(logger, "建立维护作用域", ex.GetType().Name);
            }
        }
    }

    private async Task RunProductTaskAsync(string activity, Func<CancellationToken, Task> work, CancellationToken stoppingToken)
    {
        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(stoppingToken);
        timeout.CancelAfter(TimeSpan.FromSeconds(30));
        try
        {
            await work(timeout.Token).ConfigureAwait(false);
        }
        catch (Exception ex) when (!stoppingToken.IsCancellationRequested)
        {
            Failed(logger, activity, ex.GetType().Name);
        }
    }

    [LoggerMessage(1, LogLevel.Error, "推广{Activity}失败，下轮根据持久状态重试。错误类别 {ErrorType}")]
    private static partial void Failed(ILogger logger, string activity, string errorType);
}
