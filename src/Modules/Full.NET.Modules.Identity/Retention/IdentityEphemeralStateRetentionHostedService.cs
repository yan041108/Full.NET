using Full.NET.Abstractions.Tenancy;
using Full.NET.Abstractions.Time;
using Full.NET.Data.Abstractions;
using Full.NET.Modules.Identity.Persistence;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace Full.NET.Modules.Identity.Retention;

/// <summary>过期 Nonce 与 OAuth 临时状态在后台分批回收，不让登录请求承担历史清理。</summary>
internal sealed class IdentityEphemeralStateRetentionHostedService(
    IServiceScopeFactory scopes,
    IClock clock,
    IOptions<DatabaseOptions> databaseOptions,
    ILogger<IdentityEphemeralStateRetentionHostedService> logger) : BackgroundService
{
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        using var timer = new PeriodicTimer(TimeSpan.FromSeconds(30));
        do
        {
            try
            {
                await RunCycleAsync(stoppingToken).ConfigureAwait(false);
            }
            catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested) { return; }
            catch (Exception exception) { logger.LogError(exception, "Identity ephemeral state cleanup failed."); }
        }
        while (await timer.WaitForNextTickAsync(stoppingToken).ConfigureAwait(false));
    }

    internal async Task RunCycleAsync(CancellationToken cancellationToken)
    {
        await using var scope = scopes.CreateAsyncScope();
        var tenant = scope.ServiceProvider.GetRequiredService<ICurrentTenantContextWriter>();
        tenant.SetHost();
        try
        {
            var commands = scope.ServiceProvider.GetRequiredService<ICommandExecutor>();
            var provider = databaseOptions.Value.Provider;
            var nonce = SqlStatementSelector.SelectReference(provider, SignatureNonceSql.DeleteExpiredSqlServer,
                SignatureNonceSql.DeleteExpiredMySql, distributedReference: SignatureNonceSql.DeleteExpiredMySql);
            var oauth = SqlStatementSelector.SelectReference(provider, OAuthAuthorizationStateSql.DeleteExpired,
                OAuthAuthorizationStateSql.DeleteExpiredMySql, distributedReference: OAuthAuthorizationStateSql.DeleteExpiredMySql);
            var parameters = IdentitySqlParameters.Create(("NowUtc", clock.UtcNow));
            foreach (var statement in new[] { nonce, oauth })
            {
                // 使用同一过期截止点，每表每轮至多执行十批。
                for (var batch = 0; batch < 10; batch++)
                    if (await commands.ExecuteAsync(statement, parameters, cancellationToken).ConfigureAwait(false) < 500)
                        break;
            }
        }
        finally { tenant.Clear(); }
    }
}
