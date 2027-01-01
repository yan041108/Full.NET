using Full.NET.Abstractions.Tenancy;
using Full.NET.Modules.Tenancy.Contracts;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;

namespace Full.NET.Modules.Points.Features;

/// <summary>每个产品独立解析活动租户，单次只处理有界批次。取消后由下一轮从数据库继续。</summary>
internal sealed partial class PointsExpiryWorker(IServiceScopeFactory scopes, ILogger<PointsExpiryWorker> logger) : BackgroundService
{
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        using var timer = new PeriodicTimer(TimeSpan.FromMinutes(1));
        while (await timer.WaitForNextTickAsync(stoppingToken).ConfigureAwait(false))
            await RunOnceAsync(stoppingToken).ConfigureAwait(false);
    }

    /// <summary>每轮重新解析目录和租户，不依赖实例内游标。扫描中断时由下个实例按未结批次继续。</summary>
    internal async Task RunOnceAsync(CancellationToken stoppingToken)
    {
        await using var directory = scopes.CreateAsyncScope();
        var products = directory.ServiceProvider.GetRequiredService<IProductAdmission>().MaintenanceScopes();
        foreach (var product in products)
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
                    var admission = services.GetRequiredService<IProductAdmission>();
                    bool CanMaintain() => admission.MaintenanceScopes().Any(x => x.TenantId == product.TenantId
                        && x.ProductCode == product.ProductCode && x.Version == product.Version);
                    var points = services.GetRequiredService<PointsService>();
                    await points.ExpireAsync(product.ProductCode, CanMaintain, timeout.Token).ConfigureAwait(false);
                    if (services.GetService<ReferralAppealProcessor>() is { } appeals && CanMaintain())
                        await appeals.RetryFundedAsync(product.ProductCode, timeout.Token).ConfigureAwait(false);
                }
                finally
                {
                    current.Clear();
                }
            }
            catch (Exception ex) when (!stoppingToken.IsCancellationRequested)
            {
                Failed(logger, ex.GetType().Name);
            }
        }
    }

    [LoggerMessage(1, LogLevel.Error, "积分到期扫描失败，下轮从未处理批次继续。错误类别 {ErrorType}")]
    private static partial void Failed(ILogger logger, string errorType);
}
