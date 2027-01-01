using System.Text.Json;

namespace Full.NET.Modules.Workflow.Features.ManageMyCc;

/// <summary>本人收到抄送时获准查看的字段，缺失值不从当前表单补取。</summary>
internal sealed record WorkflowCcFieldResponse(string FieldKey, string FieldTypeKey, JsonElement? Value);

/// <summary>在只读响应边界把超出 JavaScript 精确整数范围的值转为十进制文本。原始表单和快照保持数值类型。</summary>
internal static class WorkflowCcDisplayValue
{
    public static JsonElement Format(JsonElement value)
    {
        if (value.ValueKind is not (JsonValueKind.Number or JsonValueKind.Array)) return value;
        var buffer = new System.Buffers.ArrayBufferWriter<byte>();
        using (var writer = new Utf8JsonWriter(buffer)) Write(writer, value);
        using var document = JsonDocument.Parse(buffer.WrittenMemory);
        return document.RootElement.Clone();
    }

    private static void Write(Utf8JsonWriter writer, JsonElement value)
    {
        switch (value.ValueKind)
        {
            case JsonValueKind.Number when value.TryGetInt64(out var number) && number is < -9007199254740991 or > 9007199254740991:
                writer.WriteStringValue(number.ToString(System.Globalization.CultureInfo.InvariantCulture));
                break;
            case JsonValueKind.Array:
                writer.WriteStartArray();
                foreach (var item in value.EnumerateArray()) Write(writer, item);
                writer.WriteEndArray();
                break;
            case JsonValueKind.Object:
                writer.WriteStartObject();
                foreach (var item in value.EnumerateObject())
                {
                    writer.WritePropertyName(item.Name);
                    Write(writer, item.Value);
                }
                writer.WriteEndObject();
                break;
            default:
                value.WriteTo(writer);
                break;
        }
    }
}

/// <summary>详情绑定原始收件记录，不返回人员解析依据、即时报表或表单编辑权限。</summary>
internal sealed record WorkflowCcDetailResponse(Guid Id, Guid InstanceId, Guid? StepId, string NodeKey, IReadOnlyList<WorkflowCcFieldResponse> Fields);

/// <summary>返回给当前用户的工作流抄送知识记录。</summary>
internal sealed record WorkflowCcResponse(
    Guid Id,
    Guid InstanceId,
    Guid? StepId,
    string NodeKey,
    string BusinessType,
    string BusinessId,
    string? BusinessTitle,
    DateTimeOffset CreatedAtUtc,
    DateTimeOffset? ReadAtUtc);

/// <summary>抄送首次已读动作的幂等结果。</summary>
internal sealed record WorkflowCcReadResponse(
    Guid Id,
    DateTimeOffset ReadAtUtc);
