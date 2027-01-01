using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Full.NET.Modules.Workflow.Serialization;

namespace Full.NET.Modules.Workflow.Domain;

/// <summary>抄送没有办理权限。只接受显式只读的普通字段，不把文件引用作为授权传递。</summary>
internal static class WorkflowCcVisibility
{
    public static bool Validate(JsonElement config, WorkflowFormSchema? schema = null)
    {
        if (config.ValueKind != JsonValueKind.Object) return false;
        if (!config.TryGetProperty("fieldPolicies", out var grants)) return true;
        return config.EnumerateObject().Count(item => item.NameEquals("fieldPolicies")) == 1 && ValidateGrants(grants, schema);
    }

    internal static bool ValidateGrants(JsonElement grants, WorkflowFormSchema? schema)
    {
        if (grants.ValueKind != JsonValueKind.Object || grants.EnumerateObject().Count() > 256) return false;
        var keys = new HashSet<string>(StringComparer.Ordinal);
        foreach (var grant in grants.EnumerateObject())
        {
            if (!keys.Add(grant.Name) || !WorkflowNodeKeyValidator.IsValid(grant.Name) || grant.Name.Length > 64 ||
                grant.Name is "constructor" or "prototype" or "__proto__" ||
                grant.Value.ValueKind != JsonValueKind.String || grant.Value.GetString() is not ("hidden" or "readOnly")) return false;
            if (schema is null) continue;
            var field = schema.Sections.SelectMany(section => section.Fields).FirstOrDefault(item => item.FieldKey == grant.Name);
            if (field is null || grant.Value.GetString() == "readOnly" && !Supports(field.FieldTypeKey)) return false;
        }
        return true;
    }

    private static bool Supports(string kind) => kind is "text" or "textarea" or "integer" or "decimal" or "money"
        or "date" or "time" or "datetime" or "radio" or "select" or "checkbox" or "switch" or "subtable";

    public static IEnumerable<string> ReadableFields(JsonElement config) =>
        config.TryGetProperty("fieldPolicies", out var access) && access.ValueKind == JsonValueKind.Object
            ? access.EnumerateObject().Where(item => item.Value.ValueKind == JsonValueKind.String && item.Value.GetString() == "readOnly")
                .Select(item => item.Name) : [];

    public static bool TryCapture(JsonElement config, WorkflowFormSchema? schema,
        IReadOnlyDictionary<string, JsonElement> values, out WorkflowCcView? view)
    {
        view = null;
        if (!Validate(config, schema)) return false;
        var keys = ReadableFields(config).ToHashSet(StringComparer.Ordinal);
        if (keys.Count == 0) return true;
        if (schema is null) return false;
        var fields = new Dictionary<string, JsonElement>(StringComparer.Ordinal);
        foreach (var field in schema.Sections.SelectMany(section => section.Fields))
        {
            if (!keys.Contains(field.FieldKey) || !values.TryGetValue(field.FieldKey, out var value)) continue;
            if (value.ValueKind != JsonValueKind.Null && !WorkflowFormValueValidator.IsFieldValueValid(field, value)) return false;
            fields.Add(field.FieldKey, value.Clone());
        }
        view = new(fields);
        return true;
    }
}

internal sealed record WorkflowCcView(IReadOnlyDictionary<string, JsonElement> Values);

/// <summary>将接收人范围与当时的只读投影绑定为同一份步骤快照。摘要覆盖全部字段和步骤身份。</summary>
internal sealed record WorkflowCcDelivery(Guid InstanceId, Guid StepId, Guid DefinitionVersionId, string NodeKey, WorkflowCcView View)
{
    public (string Json, string Hash) Bind(string? json, string? hash)
    {
        var resolution = Read(json, hash);
        if (resolution is null || resolution.CcDelivery is not null) throw new InvalidOperationException("workflow.cc.invalid_snapshot");
        var text = JsonSerializer.Serialize(resolution with { CcDelivery = this }, WorkflowJsonSerializerContext.Default.WorkflowAssigneeResolutionSnapshot);
        return (text, Digest(text));
    }

    public static WorkflowAssigneeResolutionSnapshot? Read(string? json, string? hash)
    {
        if (string.IsNullOrEmpty(json) || hash != Digest(json)) return null;
        try { return JsonSerializer.Deserialize(json, WorkflowJsonSerializerContext.Default.WorkflowAssigneeResolutionSnapshot); }
        catch (JsonException) { return null; }
    }

    private static string Digest(string json) => Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(json)));
}
