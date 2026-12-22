using Full.NET.Modules.Tenancy.Contracts;

namespace Full.NET.Modules.Tenancy.Persistence;

/// <summary>同一 HTTP 请求内表示“权威库未找到租户”的哨兵，避免把 null 写入请求 Items。</summary>
internal static class TenantResolutionMemo
{
    internal static readonly TenantSummary Missing = new(
        Guid.Empty,
        string.Empty,
        string.Empty,
        string.Empty,
        false,
        0,
        "zh-CN",
        null,
        null,
        null,
        string.Empty,
        null,
        string.Empty,
        null);
}
