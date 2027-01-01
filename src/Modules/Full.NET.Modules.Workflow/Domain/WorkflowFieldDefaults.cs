using System.Text.Json;

namespace Full.NET.Modules.Workflow.Domain;

/// <summary>草稿在发起节点保存分开的人工、抄送默认值。发布和仿真先展开节点覆盖，再校验监听与回填。</summary>
internal static class WorkflowFieldDefaults
{
    public static bool TryApply(WorkflowDefinitionDraft draft, WorkflowFormSchema? schema, out WorkflowDefinitionDraft result)
    {
        result = draft;
        if (draft?.Nodes is null || draft.Nodes.Count > WorkflowDefinitionCompiler.MaximumNodes ||
            draft.Nodes.Any(node => node is null)) return true; // 拓扑错误由编译器报告。
        var start = draft.Nodes.FirstOrDefault(node => node.NodeTypeKey == "start");
        if (start is null || start.Config.ValueKind != JsonValueKind.Object) return true;
        var hasHuman = start.Config.TryGetProperty("humanFieldDefaults", out var human);
        var hasCc = start.Config.TryGetProperty("ccFieldDefaults", out var cc);
        if (!hasHuman && !hasCc) return true;
        if (!WorkflowVotePolicy.UniqueObject(start.Config) ||
            schema is not null && !WorkflowFormCompiler.Compile(schema).IsSuccess ||
            hasHuman && !Valid(human, schema) || hasCc && !WorkflowCcVisibility.ValidateGrants(cc, schema)) return false;

        var nodes = new List<WorkflowNodeDraft>(draft.Nodes.Count);
        foreach (var node in draft.Nodes)
        {
            var defaults = node.NodeTypeKey == "notify.cc" ? cc :
                WorkflowHumanActivityKinds.IsFormActivity(node.NodeTypeKey) ? human : default;
            if (node != start && defaults.ValueKind == JsonValueKind.Undefined)
            {
                nodes.Add(node);
                continue;
            }
            if (!WorkflowVotePolicy.UniqueObject(node.Config)) return false;
            var local = default(JsonElement);
            if (node != start && node.Config.TryGetProperty("fieldPolicies", out local) &&
                !(node.NodeTypeKey == "notify.cc" ? WorkflowCcVisibility.ValidateGrants(local, schema) : Valid(local, schema))) return false;

            // 仅固化生效权限。不能将发起节点的默认值带到运行时再次叠加，也不覆盖本节点显式隐藏。
            var merged = WorkflowJsonCanonicalizer.Compile(writer =>
            {
                writer.WriteStartObject();
                foreach (var property in node.Config.EnumerateObject())
                {
                    if (node == start ? property.Name is "humanFieldDefaults" or "ccFieldDefaults" : property.Name == "fieldPolicies") continue;
                    property.WriteTo(writer);
                }
                if (node != start)
                {
                    writer.WriteStartObject("fieldPolicies");
                    foreach (var property in defaults.EnumerateObject())
                        if (local.ValueKind != JsonValueKind.Object || !local.TryGetProperty(property.Name, out _)) property.WriteTo(writer);
                    if (local.ValueKind == JsonValueKind.Object)
                        foreach (var property in local.EnumerateObject()) property.WriteTo(writer);
                    writer.WriteEndObject();
                }
                writer.WriteEndObject();
            });
            using var document = JsonDocument.Parse(merged.CanonicalJson);
            nodes.Add(node with { Config = document.RootElement.Clone() });
        }
        result = draft with { Nodes = nodes };
        return true;
    }

    private static bool Valid(JsonElement grants, WorkflowFormSchema? schema)
    {
        if (!WorkflowVotePolicy.UniqueObject(grants) || grants.EnumerateObject().Count() > 256) return false;
        foreach (var entry in grants.EnumerateObject())
        {
            if (entry.Name.Length > 64 || !WorkflowNodeKeyValidator.IsValid(entry.Name) ||
                entry.Name is "constructor" or "prototype" or "__proto__" ||
                entry.Value.ValueKind != JsonValueKind.String ||
                entry.Value.GetString() is not ("hidden" or "readOnly" or "editable" or "required") ||
                schema is not null && !schema.Sections.Any(section => section.Fields.Any(field => field.FieldKey == entry.Name))) return false;
        }
        return true;
    }
}
