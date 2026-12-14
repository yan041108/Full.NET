using Full.NET.Abstractions.Time;
using Full.NET.Data.Abstractions;
using Full.NET.Modules.Tenancy.Contracts;
using Full.NET.Modules.Tenancy.Features.ManageTenantEntitlements.Persistence;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Options;

namespace Full.NET.Modules.Tenancy;

/// <summary>在宿主启动时按显式配置把现有兼容阶段推进到强制阶段，不创建缺失的设置。</summary>
/// <remarks>只在启动时执行一次；写入核对读取时的版本，避免覆盖并发更新。</remarks>
internal sealed class TenancySaasDefaultsBootstrapHostedService(
    IServiceScopeFactory scopeFactory,
    IOptions<TenancyCommercialOptions> commercialOptions) : IHostedService
{
    public async Task StartAsync(CancellationToken cancellationToken)
    {
        var targetPhase = commercialOptions.Value.BootstrapEntitlementEnforcementPhase?.Trim();
        if (string.IsNullOrEmpty(targetPhase)
            || !string.Equals(
                targetPhase,
                TenantEntitlementEnforcementPhases.Enforced,
                StringComparison.Ordinal))
        {
            return;
        }

        using var scope = scopeFactory.CreateScope();
        var queryExecutor = scope.ServiceProvider.GetRequiredService<IQueryExecutor>();
        var commandExecutor = scope.ServiceProvider.GetRequiredService<ICommandExecutor>();
        var clock = scope.ServiceProvider.GetRequiredService<IClock>();
        var row = await queryExecutor.QuerySingleOrDefaultAsync<TenantEntitlementEnforcementRecord>(
                TenantEntitlementSql.GetEnforcementPhase,
                Persistence.TenancySqlParameters.Create(
                    ("SettingsId", TenancySettingsConstants.SettingsId)),
                cancellationToken)
            .ConfigureAwait(false);
        if (row is null
            || !string.Equals(
                row.EntitlementEnforcementPhase,
                TenantEntitlementEnforcementPhases.Compatibility,
                StringComparison.Ordinal))
        {
            return;
        }

        await commandExecutor.ExecuteAsync(
                TenantEntitlementSql.UpdateEnforcementPhase,
                Persistence.TenancySqlParameters.Create(
                    ("SettingsId", TenancySettingsConstants.SettingsId),
                    ("Phase", targetPhase),
                    ("UpdatedAtUtc", clock.UtcNow),
                    ("Version", row.Version)),
                cancellationToken)
            .ConfigureAwait(false);
    }

    public Task StopAsync(CancellationToken cancellationToken) => Task.CompletedTask;
}
