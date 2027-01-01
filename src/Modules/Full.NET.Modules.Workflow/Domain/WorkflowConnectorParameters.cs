using System.Text.Json;

namespace Full.NET.Modules.Workflow.Domain;

/// <summary>连接器参数名由部署目录声明。只处理业务请求头和对象属性，不解释表达式或数组下标。</summary>
internal static class WorkflowConnectorParameters
{
    private const string HeaderPrefix = "header.";
    private const string BusinessPrefix = "header.X-Workflow-";

    public static bool IsHeader(string key) => key.StartsWith(HeaderPrefix, StringComparison.OrdinalIgnoreCase);
    public static bool ValidHeader(string key) =>
        key.StartsWith(BusinessPrefix, StringComparison.Ordinal) && key.Length > BusinessPrefix.Length &&
        char.IsAsciiLetterOrDigit(key[BusinessPrefix.Length]) &&
        key[BusinessPrefix.Length..].All(c => char.IsAsciiLetterOrDigit(c) || c == '-');

    public static bool ValidHeaderValue(JsonElement value) =>
        value.ValueKind == JsonValueKind.String && value.GetString() is { Length: > 0 and <= 256 } text &&
        text[0] != ' ' && text[^1] != ' ' && text.All(c => c is >= ' ' and <= '~');

    public static bool ValidPath(string key)
    {
        var segments = key.Split('.');
        return key.Length <= 64 && segments.Length <= 8 && segments.All(segment =>
            segment.Length > 0 && char.IsAsciiLetter(segment[0]) && segment.All(c => char.IsAsciiLetterOrDigit(c) || c is '_' or '-') &&
            segment is not ("prototype" or "constructor"));
    }

    /// <summary>拒绝重复属性、路径与同名字面量并存，以及非对象中间值。仅真正缺失的可选参数返回 Undefined。</summary>
    public static bool TryReadPath(JsonElement root, string path, out JsonElement value)
    {
        value = root;
        foreach (var segment in path.Split('.'))
        {
            if (value.ValueKind != JsonValueKind.Object) return false;
            var next = default(JsonElement);
            foreach (var item in value.EnumerateObject())
            {
                if (item.NameEquals(segment))
                {
                    if (next.ValueKind != JsonValueKind.Undefined) return false;
                    next = item.Value;
                }
                else if (item.Name.StartsWith(segment + ".", StringComparison.Ordinal)) return false;
            }
            value = next;
            if (value.ValueKind == JsonValueKind.Undefined) break;
        }
        return true;
    }

}
