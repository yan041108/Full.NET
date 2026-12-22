using System.Security.Claims;
using System.Threading.RateLimiting;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.RateLimiting;
using Microsoft.Extensions.Options;

namespace Full.NET.Hosting.RateLimiting;

/// <summary>
/// 组合按认证主体划分的全局限流与单实例在途并发上限。
/// 未启用对应策略时跳过该层；两层都关闭时不注册 GlobalLimiter。
/// </summary>
internal sealed class GlobalApiRateLimiterConfigurator(
    IOptions<RateLimitingOptions> options) : IConfigureOptions<RateLimiterOptions>
{
    /// <summary>在途并发分区键；全实例共用一个并发计数器。</summary>
    internal const string InFlightPartitionKey = "api-inflight";

    public void Configure(RateLimiterOptions rateLimiter)
    {
        var settings = options.Value;
        PartitionedRateLimiter<HttpContext>? perPrincipal = null;
        if (settings.EnableGlobalApiLimit && settings.GlobalApiPermitLimitPerMinute > 0)
        {
            perPrincipal = PartitionedRateLimiter.Create<HttpContext, string>(ResolvePrincipalPartition);
        }

        PartitionedRateLimiter<HttpContext>? inFlight = null;
        if (settings.MaxConcurrentInFlightRequests > 0)
        {
            inFlight = PartitionedRateLimiter.Create<HttpContext, string>(ResolveInFlightPartition);
        }

        rateLimiter.GlobalLimiter = (perPrincipal, inFlight) switch
        {
            (not null, not null) => PartitionedRateLimiter.CreateChained(perPrincipal, inFlight),
            (not null, null) => perPrincipal,
            (null, not null) => inFlight,
            _ => null,
        };
    }

    private RateLimitPartition<string> ResolvePrincipalPartition(HttpContext httpContext)
    {
        var settings = options.Value;
        var partitionKey = httpContext.User?.Identity?.IsAuthenticated == true
            ? httpContext.User.FindFirstValue(ClaimTypes.NameIdentifier)
                ?? httpContext.User.FindFirstValue("sub")
            : httpContext.Connection.RemoteIpAddress?.ToString();
        return RateLimitPartition.GetFixedWindowLimiter(
            partitionKey ?? "unknown",
            _ => new FixedWindowRateLimiterOptions
            {
                PermitLimit = settings.GlobalApiPermitLimitPerMinute,
                Window = TimeSpan.FromMinutes(1),
                QueueLimit = 0,
                AutoReplenishment = true,
            });
    }

    private RateLimitPartition<string> ResolveInFlightPartition(HttpContext httpContext)
    {
        // 探针必须在过载时仍可到达，否则编排器会把仍在处理业务的实例判死。
        if (httpContext.Request.Path.StartsWithSegments("/health"))
        {
            return RateLimitPartition.GetNoLimiter("health");
        }

        var permitLimit = options.Value.MaxConcurrentInFlightRequests;
        return RateLimitPartition.GetConcurrencyLimiter(
            InFlightPartitionKey,
            _ => new ConcurrencyLimiterOptions
            {
                PermitLimit = permitLimit,
                QueueLimit = 0,
            });
    }
}
