using System.Text.Json;
using Full.NET.Modules.Organization.Contracts;

namespace Full.NET.Modules.Workflow.Domain;

/// <summary>职称来自租户任职档案。比较时只使用发布版本声明的顺序，不依赖语言、数据库排序规则或岗位名称。</summary>
internal sealed record WorkflowInitiatorTitle(string[] Titles, int First, int Last)
{
    public bool Matches(string? actual)
    {
        if (actual is null) return false;
        var index = Array.IndexOf(Titles, actual);
        return index >= First && index <= Last;
    }

    public static bool TryRead(JsonElement config, string? comparison, out WorkflowInitiatorTitle? title)
    {
        title = null;
        if (config.ValueKind != JsonValueKind.Object ||
            !config.TryGetProperty("titles", out var items) || items.ValueKind != JsonValueKind.Array ||
            items.GetArrayLength() is < 1 or > 32 || !config.TryGetProperty("boundary", out var boundary) ||
            boundary.ValueKind != JsonValueKind.String) return false;
        var titles = new List<string>();
        foreach (var item in items.EnumerateArray())
        {
            if (item.ValueKind != JsonValueKind.String || item.GetString() is not { } name ||
                !OrganizationProfessionalTitle.IsValid(name) || titles.Contains(name)) return false;
            titles.Add(name);
        }
        var upperIndex = config.TryGetProperty("upper", out var upper) && upper.ValueKind == JsonValueKind.String
            ? titles.IndexOf(upper.GetString()!) : -1;
        if (!WorkflowInitiatorRange.TryRead(config, comparison, titles.Count, titles.IndexOf(boundary.GetString()!),
                upperIndex, out var first, out var last)) return false;
        title = new(titles.ToArray(), first, last);
        return true;
    }
}
