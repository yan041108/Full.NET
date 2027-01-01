using Full.NET.Abstractions.Tenancy;
using Microsoft.Extensions.Configuration;
using Full.NET.Modules.Tenancy.Contracts;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;

namespace Full.NET.Modules.Growth.Features;

/// <summary>按独立任务扫描已配置的产品清单，每个产品使用独立的活动租户作用域。</summary>
internal sealed partial class ActivationWorker(IServiceScopeFactory scopes, ILogger<ActivationWorker> logger) : BackgroundService
{
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        using var timer = new PeriodicTimer(TimeSpan.FromMinutes(1));
        while (await timer.WaitForNextTickAsync(stoppingToken).ConfigureAwait(false))
            await RunOnceAsync(stoppingToken).ConfigureAwait(false);
    }

    /// <summary>每轮重新解析目录和租户，不依赖实例内游标。扫描中断时由下个实例重新核对原件。</summary>
    internal async Task RunOnceAsync(CancellationToken stoppingToken)
    {
        await using var directory = scopes.CreateAsyncScope();
        var configuration = directory.ServiceProvider.GetRequiredService<IConfiguration>();
        var activations = configuration.GetSection("FullNet:Growth:ActivationRewards").Exists();
        var courses = directory.ServiceProvider.GetRequiredService<DailyTaskRules>().Read()
            .Where(x => x.LearningCourseId.HasValue).Select(x => (x.TenantId, x.Product, x.AdmissionVersion)).ToHashSet();
        if (!activations && courses.Count == 0)
            return;
        foreach (var product in directory.ServiceProvider.GetRequiredService<IProductAdmission>().MaintenanceScopes())
        {
            if (activations && ActivationRule.Read(configuration, product) is not null)
                await RunProductAsync(product, false).ConfigureAwait(false);
            if (courses.Contains((product.TenantId, product.ProductCode, product.Version)))
                await RunProductAsync(product, true).ConfigureAwait(false);
        }

        async Task RunProductAsync(ProductAdmission product, bool learning)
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
                        return;
                    current.SetTenant(tenant);
                    if (learning)
                        await services.GetRequiredService<LearningRewards>().ScanAsync(product, timeout.Token).ConfigureAwait(false);
                    else
                        await services.GetRequiredService<ActivationRewards>().ScanAsync(product, timeout.Token).ConfigureAwait(false);
                }
                finally
                {
                    current.Clear();
                }
            }
            catch (Exception ex) when (!stoppingToken.IsCancellationRequested)
            {
                Failed(logger, learning ? "Learning" : "Activation", ex.GetType().Name);
            }
        }
    }

    [LoggerMessage(1, LogLevel.Error, "{Kind} 奖励扫描失败，下轮重新核对产品原件。错误类别 {ErrorType}")]
    private static partial void Failed(ILogger logger, string kind, string errorType);
}
