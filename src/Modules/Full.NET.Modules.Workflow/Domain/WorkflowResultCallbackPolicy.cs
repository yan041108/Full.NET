using System.Text.Json;

namespace Full.NET.Modules.Workflow.Domain;

/// <summary>活动最终结果只回填显式授权的开关或已配置选项的审批字段；个人中间票和未收敛动作不产生结果。</summary>
internal sealed record WorkflowResultCallbackPolicy(string FieldKey)
{
    private JsonElement? AcceptedOption { get; init; }
    private JsonElement? RejectedOption { get; init; }

    public static bool TryRead(string nodeTypeKey, JsonElement config, WorkflowFormSchema? schema, out WorkflowResultCallbackPolicy? policy)
    {
        policy = null;
        if (config.ValueKind != JsonValueKind.Object) return false;
        var mapped = config.TryGetProperty("resultCallbackOptions", out var map);
        if (!config.TryGetProperty("resultCallbackFieldKey", out var target)) return !mapped;
        if (nodeTypeKey != WorkflowSubprocessPolicy.NodeType && !WorkflowHumanActivityKinds.IsFormActivity(nodeTypeKey) || target.ValueKind != JsonValueKind.String ||
            target.GetString() is not { Length: > 0 and <= 64 } key || !WorkflowNodeKeyValidator.IsValid(key) || key is "__proto__" or "prototype" or "constructor" ||
            config.EnumerateObject().Count(item => item.Name == "resultCallbackFieldKey") != 1 ||
            !config.TryGetProperty("fieldPolicies", out var grants) || grants.ValueKind != JsonValueKind.Object ||
            grants.EnumerateObject().Select(item => item.Name).Distinct(StringComparer.Ordinal).Count() != grants.EnumerateObject().Count() ||
            !grants.TryGetProperty(key, out var access) || access.ValueKind != JsonValueKind.String || access.GetString() is not ("editable" or "required")) return false;
        JsonElement accepted = default, rejected = default;
        if (mapped && (!WorkflowHumanActivityKinds.IsApproval(nodeTypeKey) ||
            config.EnumerateObject().Count(item => item.Name == "resultCallbackOptions") != 1 ||
            map.ValueKind != JsonValueKind.Object || map.EnumerateObject().Count() != 2 ||
            !map.TryGetProperty("accepted", out accepted) || !map.TryGetProperty("rejected", out rejected) ||
            accepted.ValueKind != JsonValueKind.String || rejected.ValueKind != JsonValueKind.String ||
            string.IsNullOrWhiteSpace(accepted.GetString()) || string.IsNullOrWhiteSpace(rejected.GetString()) ||
            accepted.GetString() == rejected.GetString())) return false;
        if (schema is not null)
        {
            if (!WorkflowFormCompiler.Compile(schema).IsSuccess) return false;
            var fields = schema.Sections.SelectMany(section => section.Fields).Where(field => field.FieldKey == key).ToArray();
            if (fields is not [var field]) return false;
            if (mapped)
            {
                if (field.FieldTypeKey is not ("radio" or "select") ||
                    !WorkflowFormChoiceOptions.TryRead(field, out var options) ||
                    !options.Contains(accepted.GetString(), StringComparer.Ordinal) ||
                    !options.Contains(rejected.GetString(), StringComparer.Ordinal)) return false;
            }
            else if (field.FieldTypeKey != "switch") return false;
        }
        policy = mapped ? new(key) { AcceptedOption = accepted.Clone(), RejectedOption = rejected.Clone() } : new(key);
        return true;
    }

    /// <summary>派生结果保存为独立副本，不能改写调用方个人提交或其他分支字段。</summary>
    public Dictionary<string, JsonElement> Apply(IReadOnlyDictionary<string, JsonElement> values, bool accepted)
    {
        var result = values.ToDictionary(pair => pair.Key, pair => pair.Value.Clone(), StringComparer.Ordinal);
        // 选项值来自固定表单版本，不依赖界面语言或选项顺序。
        if ((accepted ? AcceptedOption : RejectedOption) is { } option)
        {
            result[FieldKey] = option.Clone();
            return result;
        }
        using var document = JsonDocument.Parse(accepted ? "true" : "false");
        result[FieldKey] = document.RootElement.Clone(); return result;
    }
}
