using System.Text.Json;
using System.Text.RegularExpressions;

namespace Full.NET.Abstractions.Auditing;

/// <summary>把模块域审计 JSON 摘要解析为脱敏字段差异。</summary>
/// <remarks>读取侧脱敏是展示兜底，不能替代写入侧对敏感字段和值的筛选。</remarks>
public static partial class DomainAuditChangeDiffParser
{
    private const int MaxFieldValueLength = 256;

    [GeneratedRegex(
        @"(?i)(password|secret|token|authorization|cookie|connectionstring|api[_-]?key)",
        RegexOptions.CultureInvariant)]
    private static partial Regex SensitiveFieldKeyPattern();

    [GeneratedRegex(
        @"(?i)(authorization\s*[:=]|bearer\s+|api[_-]?key\s*[:=]|password\s*[:=]|cookie\s*[:=]|secret\s*[:=]|token\s*[:=])",
        RegexOptions.CultureInvariant)]
    private static partial Regex SecretMarkerPattern();

    /// <summary>判断差异摘要的可读性状态。</summary>
    /// <param name="diffSummaryJson">持久化的模块域审计差异摘要。</param>
    /// <returns>存在可展示字段时返回可读状态，合法但无字段时返回无差异，JSON 无法解析时返回不可解析。</returns>
    public static DomainAuditChangeDiffAvailability ParseAvailability(string? diffSummaryJson)
    {
        if (string.IsNullOrWhiteSpace(diffSummaryJson))
        {
            return DomainAuditChangeDiffAvailability.NoDiffRecorded;
        }

        try
        {
            using var document = JsonDocument.Parse(diffSummaryJson);
            return ExtractFields(document.RootElement).Count > 0
                ? DomainAuditChangeDiffAvailability.Available
                : DomainAuditChangeDiffAvailability.NoDiffRecorded;
        }
        catch (JsonException)
        {
            return DomainAuditChangeDiffAvailability.Unparseable;
        }
    }

    /// <summary>解析并脱敏字段差异列表。</summary>
    /// <param name="diffSummaryJson">持久化的模块域审计差异摘要。</param>
    /// <returns>按 JSON 属性顺序物化的展示字段；摘要缺失、无法解析或没有可展示字段时返回空集合。</returns>
    public static IReadOnlyList<DomainAuditChangeDiffField> ParseFields(string? diffSummaryJson)
    {
        if (string.IsNullOrWhiteSpace(diffSummaryJson))
        {
            return [];
        }

        try
        {
            using var document = JsonDocument.Parse(diffSummaryJson);
            return ExtractFields(document.RootElement);
        }
        catch (JsonException)
        {
            return [];
        }
    }

    private static List<DomainAuditChangeDiffField> ExtractFields(JsonElement root)
    {
        var fields = new List<DomainAuditChangeDiffField>();
        if (root.ValueKind != JsonValueKind.Object)
        {
            return fields;
        }

        foreach (var property in root.EnumerateObject())
        {
            if (TryExtractField(property.Name, property.Value, out var field))
            {
                fields.Add(field);
            }
        }

        return fields;
    }

    private static bool TryExtractField(
        string fieldKey,
        JsonElement value,
        out DomainAuditChangeDiffField field)
    {
        var sanitizedKey = SanitizeFieldKey(fieldKey);
        if (value.ValueKind == JsonValueKind.Object)
        {
            if (value.TryGetProperty("before", out var beforeElement)
                || value.TryGetProperty("old", out beforeElement))
            {
                var hasAfter = value.TryGetProperty("after", out var afterElement)
                    || value.TryGetProperty("new", out afterElement);
                field = new DomainAuditChangeDiffField(
                    sanitizedKey,
                    SanitizeFieldValue(FormatJsonValue(beforeElement)),
                    hasAfter
                        ? SanitizeFieldValue(FormatJsonValue(afterElement))
                        : null);
                return true;
            }

            if (value.TryGetProperty("after", out var afterOnlyElement)
                || value.TryGetProperty("new", out afterOnlyElement))
            {
                field = new DomainAuditChangeDiffField(
                    sanitizedKey,
                    null,
                    SanitizeFieldValue(FormatJsonValue(afterOnlyElement)));
                return true;
            }
        }

        field = new DomainAuditChangeDiffField(
            sanitizedKey,
            null,
            SanitizeFieldValue(FormatJsonValue(value)));
        return true;
    }

    private static string SanitizeFieldKey(string fieldKey)
    {
        if (string.IsNullOrWhiteSpace(fieldKey))
        {
            return "field.unknown";
        }

        var normalized = fieldKey.Trim().ToLowerInvariant();
        if (normalized.Length > 64)
        {
            normalized = normalized[..64];
        }

        return SensitiveFieldKeyPattern().IsMatch(normalized)
            ? "field.redacted"
            : normalized;
    }

    private static string? SanitizeFieldValue(string? value)
    {
        if (string.IsNullOrWhiteSpace(value))
        {
            return null;
        }

        if (SecretMarkerPattern().IsMatch(value))
        {
            return "[redacted]";
        }

        var trimmed = value.Trim();
        return trimmed.Length > MaxFieldValueLength
            ? trimmed[..MaxFieldValueLength]
            : trimmed;
    }

    private static string? FormatJsonValue(JsonElement element) =>
        element.ValueKind switch
        {
            JsonValueKind.Null or JsonValueKind.Undefined => null,
            JsonValueKind.String => element.GetString(),
            JsonValueKind.True => "true",
            JsonValueKind.False => "false",
            JsonValueKind.Number => element.GetRawText(),
            _ => element.GetRawText(),
        };
}
