namespace Full.NET.Hosting.RateLimiting;

/// <summary>
/// Host API 全局限流配置；Identity 等模块仍可注册更严格的端点级策略。
/// </summary>
public sealed class RateLimitingOptions
{
    /// <summary>配置节名称。</summary>
    public const string SectionName = "RateLimiting";

    /// <summary>
    /// 是否启用按用户或来源 IP 划分的全局限流。
    /// </summary>
    public bool EnableGlobalApiLimit { get; set; } = true;

    /// <summary>
    /// 全局限流每分钟允许的请求数；设为 0 表示仅依赖端点级策略。
    /// </summary>
    public int GlobalApiPermitLimitPerMinute { get; set; } = 1200;

    /// <summary>
    /// 单实例同时处理的动态请求上限，对应 2000 在途设计目标；设为 0 表示关闭该过载保护。
    /// 健康检查不占用该额度，避免过载时探针被一并拒绝。
    /// </summary>
    public int MaxConcurrentInFlightRequests { get; set; } = 2000;
}
