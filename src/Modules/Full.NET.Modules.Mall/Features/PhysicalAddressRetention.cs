using Full.NET.Abstractions.Tenancy;
using Full.NET.Abstractions.Time;
using Full.NET.Data.Abstractions;
using Full.NET.Modules.Mall.Persistence;
using Full.NET.Modules.Tenancy.Contracts;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using static Full.NET.Modules.Mall.Persistence.MallStore;

namespace Full.NET.Modules.Mall.Features;

/// <summary>后台仅删除超期且原单已完结的收件密文。保留访问审计与履约原件。</summary>
internal sealed class PhysicalAddressRetention(MallStore store, ICommandExecutor commands, IClock clock)
{
    internal async Task<int> PruneAsync(string product, CancellationToken token)
    {
        var now = clock.UtcNow;
        var due = await store.ListAsync<Guid>(store.Fetch ? PhysicalSql.DueFetch : PhysicalSql.DueLimit,
            Args(product, ("NowUtc", now)), token).ConfigureAwait(false);
        var deleted = 0;
        foreach (var id in due)
            deleted += await commands.ExecuteAsync(PhysicalSql.RemoveAddress,
                Args(product, ("Id", id), ("NowUtc", now)), token).ConfigureAwait(false);
        return deleted;
    }
}

/// <summary>对登记为可维护的产品分批清理，始终在重新核实的活动租户范围内执行。</summary>
internal sealed partial class PhysicalAddressRetentionWorker(IServiceScopeFactory scopes, PhysicalMallOptions options,
    ILogger<PhysicalAddressRetentionWorker> logger)
    : BackgroundService
{
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        using var timer = new PeriodicTimer(TimeSpan.FromHours(1));
        while (await timer.WaitForNextTickAsync(stoppingToken).ConfigureAwait(false))
        {
            await using var directory = scopes.CreateAsyncScope();
            var products = directory.ServiceProvider.GetRequiredService<IProductAdmission>();
            foreach (var product in products.MaintenanceScopes())
            {
                if (!options.Maintains(product.TenantId, product.ProductCode))
                    continue;
                stoppingToken.ThrowIfCancellationRequested();
                using var timeout = CancellationTokenSource.CreateLinkedTokenSource(stoppingToken);
                timeout.CancelAfter(TimeSpan.FromSeconds(25));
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
                        if (tenant is null || !products.MaintenanceScopes().Any(x => x.TenantId == product.TenantId
                            && x.ProductCode == product.ProductCode && x.Version == product.Version))
                            continue;
                        current.SetTenant(tenant);
                        await services.GetRequiredService<PhysicalAddressRetention>().PruneAsync(product.ProductCode, timeout.Token)
                            .ConfigureAwait(false);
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
    }

    [LoggerMessage(1, LogLevel.Error, "清理商城收件快照失败，下轮重新查证终态。错误类别 {ErrorType}")]
    private static partial void Failed(ILogger logger, string errorType);
}
