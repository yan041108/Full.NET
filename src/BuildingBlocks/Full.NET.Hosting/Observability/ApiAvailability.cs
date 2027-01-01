using System.Diagnostics;
using System.Diagnostics.Metrics;
using Microsoft.AspNetCore.Http;

namespace Full.NET.Hosting.Observability;

/// <summary>给业务端点声明正整数毫秒的完成预算。未声明时使用读请求的默认一秒预算。</summary>
/// <param name="milliseconds">业务请求允许的最大处理时间，单位毫秒。</param>
public sealed class ApiLatencyBudget(int milliseconds)
{
    /// <summary>获取用于计算可用性指标的时间上限。</summary>
    public TimeSpan Limit { get; } = milliseconds > 0
        ? TimeSpan.FromMilliseconds(milliseconds)
        : throw new ArgumentOutOfRangeException(nameof(milliseconds));
}

/// <summary>每个业务请求最多产生一个可用性结果，独立于操作日志采样和错误日志。</summary>
internal static class ApiAvailability
{
    internal const string MeterName = "Full.NET.Hosting.Availability";
    private static readonly Meter Meter = new(MeterName);
    private static readonly Counter<long> Requests = Meter.CreateCounter<long>("fullnet.api.slo.requests");
    private static readonly TimeSpan DefaultLimit = TimeSpan.FromSeconds(1);
    private static readonly object QuotaWindowKey = new();

    // 只有限流器能判定固定窗口拒绝。业务返回的 Retry-After 不能自行改变 SLO 归类。
    internal static void MarkQuotaWindow(HttpContext context) => context.Items[QuotaWindowKey] = true;

    internal static async Task InvokeAsync(HttpContext context, RequestDelegate next)
    {
        if (!Requests.Enabled || !context.Request.Path.StartsWithSegments("/api") || HttpMethods.IsOptions(context.Request.Method))
        {
            await next(context).ConfigureAwait(false);
            return;
        }

        var budget = context.GetEndpoint()?.Metadata.GetMetadata<ApiLatencyBudget>()?.Limit ?? DefaultLimit;
        var start = Stopwatch.GetTimestamp();
        var failed = true;
        try
        {
            await next(context).ConfigureAwait(false);
            failed = false;
        }
        finally
        {
            // 固定结果枚举避免请求路径、用户或租户变成指标标签。客户端主动取消不归因于服务器。
            var outcome = Classify(context.Response.StatusCode, Stopwatch.GetElapsedTime(start), budget,
                failed, context.RequestAborted.IsCancellationRequested,
                context.Response.StatusCode == 429 && context.Items.ContainsKey(QuotaWindowKey));
            if (outcome is not null) Requests.Add(1, new KeyValuePair<string, object?>("outcome", outcome));
        }
    }

    internal static string? Classify(int status, TimeSpan elapsed, TimeSpan budget, bool failed,
        bool clientAborted, bool quotaWindow)
    {
        if (status is 408 or 504) return "timeout";
        if (status >= 500) return "server_error";
        if (clientAborted) return null;
        if (failed) return "server_error";
        // 当前固定窗口限额附带 Retry-After，在途并发拒绝没有可预测的恢复时刻。
        if (status == 429) return quotaWindow ? null : "overload";
        if (status >= 400) return null;
        return elapsed > budget ? "slow" : "good";
    }
}
