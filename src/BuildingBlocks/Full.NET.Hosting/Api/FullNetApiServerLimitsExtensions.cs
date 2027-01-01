using System.Globalization;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Server.Kestrel.Transport.Sockets;
using Microsoft.Extensions.DependencyInjection;

namespace Full.NET.Hosting.Api;

/// <summary>
/// 为 API 宿主设置与 2000 在途设计目标匹配的 Kestrel 接入上限。
/// </summary>
public static class FullNetApiServerLimitsExtensions
{
    /// <summary>设计目标同时在途动态请求数。</summary>
    public const int DesignTargetInFlight = 2000;

    /// <summary>
    /// 套接字监听积压队列长度。Kestrel 默认 512，低于 2000 目标时突发连接会在进入管道前被拒绝。
    /// </summary>
    public const int ListenBacklog = 4096;

    /// <summary>单实例默认并发连接上限，给 2000 在途目标和健康检查留出余量。</summary>
    public const int MaxConcurrentConnections = 4096;

    /// <summary>升级连接（如 SignalR）上限，避免与普通 HTTP 争用同一默认无限值。</summary>
    public const int MaxConcurrentUpgradedConnections = 2048;

    /// <summary>
    /// 配置 Kestrel 监听积压与并发连接上限，使 2000 在途目标下的连接能进入应用管道。
    /// </summary>
    /// <param name="builder">API 宿主构建器。</param>
    /// <returns>当前宿主构建器。</returns>
    /// <exception cref="InvalidOperationException">显式配置的套接字连接上限不是正整数。</exception>
    public static WebApplicationBuilder AddFullNetApiServerLimits(this WebApplicationBuilder builder)
    {
        ArgumentNullException.ThrowIfNull(builder);

        const string connectionLimitKey = "ApiServerLimits:MaxConcurrentConnections";
        var configuredLimit = builder.Configuration[connectionLimitKey];
        var connectionLimit = MaxConcurrentConnections;
        if (configuredLimit is not null
            && (!int.TryParse(configuredLimit, NumberStyles.None, CultureInfo.InvariantCulture, out connectionLimit)
                || connectionLimit <= 0))
        {
            throw new InvalidOperationException($"{connectionLimitKey} must be a positive integer.");
        }

        // 空闲长连接也占用此额度，应用层动态请求仍由独立的在途限流保护。
        builder.WebHost.ConfigureKestrel(options =>
        {
            options.Limits.MaxConcurrentConnections = connectionLimit;
            options.Limits.MaxConcurrentUpgradedConnections = MaxConcurrentUpgradedConnections;
        });
        // 积压队列属于套接字传输，不在 ListenOptions 上；只改 Limits 不会扩大默认 512 的 accept 队列。
        builder.Services.Configure<SocketTransportOptions>(options => options.Backlog = ListenBacklog);

        return builder;
    }
}
