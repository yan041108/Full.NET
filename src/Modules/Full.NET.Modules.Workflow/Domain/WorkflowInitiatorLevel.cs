using System.Text.Json;

namespace Full.NET.Modules.Workflow.Domain;

/// <summary>职级代码没有天然的数值顺序，由流程作者指定从低到高的序列，编译为包含首尾的索引范围。</summary>
internal sealed record WorkflowInitiatorLevel(Guid[] LevelIds, int First, int Last)
{
    public bool Matches(Guid? actual)
    {
        if (actual is not { } id) return false;
        var index = Array.IndexOf(LevelIds, id);
        return index >= First && index <= Last;
    }

    public static bool TryRead(JsonElement config, string? comparison, out WorkflowInitiatorLevel? level)
    {
        level = null;
        if (config.ValueKind != JsonValueKind.Object ||
            !config.TryGetProperty("levelIds", out var items) || items.ValueKind != JsonValueKind.Array ||
            items.GetArrayLength() is < 1 or > 32 || !config.TryGetProperty("boundaryId", out var boundary) ||
            boundary.ValueKind != JsonValueKind.String || !boundary.TryGetGuid(out var boundaryId)) return false;
        var ids = new List<Guid>();
        foreach (var item in items.EnumerateArray())
        {
            if (item.ValueKind != JsonValueKind.String || !item.TryGetGuid(out var id) || id == Guid.Empty || ids.Contains(id)) return false;
            ids.Add(id);
        }
        var upperIndex = config.TryGetProperty("upperId", out var upper) && upper.ValueKind == JsonValueKind.String &&
            upper.TryGetGuid(out var upperId) ? ids.IndexOf(upperId) : -1;
        if (!WorkflowInitiatorRange.TryRead(config, comparison, ids.Count, ids.IndexOf(boundaryId), upperIndex, out var first, out var last)) return false;
        level = new(ids.ToArray(), first, last);
        return true;
    }
}

/// <summary>职称与职级都按定义给出的顺序比较。开区间移去边界元素后至少保留一个可匹配项。</summary>
internal static class WorkflowInitiatorRange
{
    internal static bool TryRead(JsonElement config, string? comparison, int count, int index, int upperIndex,
        out int first, out int last)
    {
        first = 0;
        last = count - 1;
        if (index < 0) return false;
        if (comparison == "between")
        {
            if (config.EnumerateObject().Count() != 5 || upperIndex < 0 ||
                !config.TryGetProperty("includeLower", out var includeLower) || includeLower.ValueKind is not (JsonValueKind.True or JsonValueKind.False) ||
                !config.TryGetProperty("includeUpper", out var includeUpper) || includeUpper.ValueKind is not (JsonValueKind.True or JsonValueKind.False)) return false;
            first = index + (includeLower.GetBoolean() ? 0 : 1);
            last = upperIndex - (includeUpper.GetBoolean() ? 0 : 1);
        }
        else
        {
            if (config.EnumerateObject().Count() != 2) return false;
            switch (comparison)
            {
                case "equals": first = last = index; break;
                case "greaterThan": first = index + 1; break;
                case "greaterThanOrEqual": first = index; break;
                case "lessThan": last = index - 1; break;
                case "lessThanOrEqual": last = index; break;
                default: return false;
            }
        }
        return first <= last;
    }
}
