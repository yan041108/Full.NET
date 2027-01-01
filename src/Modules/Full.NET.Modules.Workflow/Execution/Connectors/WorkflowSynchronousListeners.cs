using System.Text.Json;
using Full.NET.Modules.Workflow.Domain;

namespace Full.NET.Modules.Workflow.Execution.Connectors;

/// <summary>发布和仿真共用展开过程。草稿保留嵌套监听，固定版本将其编译成按顺序执行的耐久同步调用。</summary>
internal static class WorkflowSynchronousListeners
{
    private const string Action = "connector.sync";

    public static bool TryExpand(WorkflowDefinitionDraft draft, WorkflowFormSchema schema, string scope,
        WorkflowConnectorCatalog catalog, out WorkflowDefinitionDraft expanded)
    {
        expanded = draft;
        if (!draft.Nodes.Any(node => ContainsListener(node.Config))) return true;
        if (!WorkflowFormCompiler.Compile(schema).IsSuccess) return false;
        var nodes = new List<WorkflowNodeDraft>(draft.Nodes.Count);
        var keys = draft.Nodes.Select(node => node.NodeKey).ToHashSet(StringComparer.Ordinal);
        foreach (var node in draft.Nodes)
        {
            if (!ContainsListener(node.Config)) { nodes.Add(node); continue; }
            if (node.NodeTypeKey != "notify.cc" && !WorkflowHumanActivityKinds.IsFormActivity(node.NodeTypeKey) ||
                !WorkflowNodeKeyValidator.IsValid(node.NodeKey) || !WorkflowVotePolicy.UniqueObject(node.Config) ||
                !node.Config.TryGetProperty("nextNodeKeys", out var next) || next.ValueKind != JsonValueKind.Array ||
                next.GetArrayLength() != 1 || next[0].ValueKind != JsonValueKind.String) return false;
            var listeners = node.Config.GetProperty("listeners");
            if (listeners.GetArrayLength() > 8) return false;
            var normal = new List<JsonElement>();
            var synchronous = new List<(string Key, string Name, JsonElement Config)>();
            var names = new HashSet<string>(StringComparer.Ordinal);
            foreach (var entry in listeners.EnumerateArray())
            {
                if (!WorkflowVotePolicy.UniqueObject(entry) ||
                    !entry.TryGetProperty("listenerKey", out var name) || name.ValueKind != JsonValueKind.String ||
                    !names.Add(name.GetString()!)) return false;
                if (!IsSynchronous(entry)) { normal.Add(entry); continue; }
                if (!TryRead(entry, node.Config, schema, out var binding, out var policy) ||
                    !catalog.CanBind(scope, policy!, out var connector)) return false;
                if (entry.TryGetProperty("enabled", out var enabled) && enabled.ValueKind == JsonValueKind.False) continue;
                if (!connector!.Definition.AllowNewBindings || keys.Count >= WorkflowDefinitionCompiler.MaximumNodes) return false;
                // 仅由父节点及监听键决定身份，修改参数或重排不破坏历史定位。
                var id = "sync." + WorkflowJsonCanonicalizer.Compile(writer =>
                {
                    writer.WriteStartArray(); writer.WriteStringValue(node.NodeKey); name.WriteTo(writer); writer.WriteEndArray();
                }).ContentHash;
                if (!keys.Add(id)) return false;
                synchronous.Add((id, name.GetString()!, binding));
            }

            var successor = next[0].GetString()!;
            foreach (var listener in synchronous.AsEnumerable().Reverse())
            {
                var config = Build(writer =>
                {
                    writer.WriteString("nodeName", listener.Name);
                    foreach (var item in listener.Config.EnumerateObject()) item.WriteTo(writer);
                }, successor);
                nodes.Add(new WorkflowNodeDraft(listener.Key, "integration.trigger", 1, config));
                successor = listener.Key;
            }
            nodes.Add(node with { Config = Build(writer =>
            {
                foreach (var item in node.Config.EnumerateObject())
                    if (item.Name is not ("nextNodeKeys" or "listeners")) item.WriteTo(writer);
                if (normal.Count == 0) return;
                writer.WriteStartArray("listeners");
                foreach (var entry in normal) entry.WriteTo(writer);
                writer.WriteEndArray();
            }, successor) });
        }
        expanded = draft with { Nodes = nodes };
        return true;
    }

    private static bool ContainsListener(JsonElement config) => config.ValueKind == JsonValueKind.Object &&
        config.TryGetProperty("listeners", out var listeners) && listeners.ValueKind == JsonValueKind.Array &&
        listeners.EnumerateArray().Any(IsSynchronous);

    private static bool IsSynchronous(JsonElement item) => item.ValueKind == JsonValueKind.Object &&
        item.TryGetProperty("actionKey", out var action) && action.ValueKind == JsonValueKind.String && action.GetString() == Action;

    private static bool TryRead(JsonElement row, JsonElement owner, WorkflowFormSchema schema,
        out JsonElement binding, out WorkflowConnectorPolicy? policy)
    {
        binding = default;
        policy = null;
        if (row.EnumerateObject().Any(item => item.Name is not ("listenerKey" or "eventKey" or "actionKey" or "actionVersion" or "enabled" or "connector")) ||
            row.GetProperty("listenerKey").GetString() is not { Length: <= 64 } name || !WorkflowNodeKeyValidator.IsValid(name) ||
            !row.TryGetProperty("eventKey", out var phase) || phase.ValueKind != JsonValueKind.String || phase.GetString() != "continued" ||
            !row.TryGetProperty("actionVersion", out var version) || version.ValueKind != JsonValueKind.Number || !version.TryGetInt32(out var n) || n != 1 ||
            row.TryGetProperty("enabled", out var enabled) && enabled.ValueKind is not (JsonValueKind.True or JsonValueKind.False) ||
            !row.TryGetProperty("connector", out binding) || binding.ValueKind != JsonValueKind.Object ||
            binding.EnumerateObject().Any(item => item.Name is not ("connectorPolicy" or "fieldPolicies")) ||
            !WorkflowConnectorPolicy.TryRead(binding, schema, out policy)) return false;

        // 监听器可声明自己的授权，但不能覆盖父节点显式设定的隐藏、只读限制。
        if (!owner.TryGetProperty("fieldPolicies", out var grants)) return true;
        if (!WorkflowVotePolicy.UniqueObject(grants)) return false;
        foreach (var field in policy!.InputFields.Values)
            if (grants.TryGetProperty(field, out var access) && (access.ValueKind != JsonValueKind.String || access.GetString() == "hidden")) return false;
        foreach (var field in policy.OutputFields.Keys)
            if (grants.TryGetProperty(field, out var mode) && (mode.ValueKind != JsonValueKind.String || mode.GetString() is not ("editable" or "required"))) return false;
        return true;
    }

    private static JsonElement Build(Action<Utf8JsonWriter> write, string next)
    {
        var json = WorkflowJsonCanonicalizer.Compile(writer =>
        {
            writer.WriteStartObject();
            write(writer);
            writer.WriteStartArray("nextNodeKeys"); writer.WriteStringValue(next); writer.WriteEndArray();
            writer.WriteEndObject();
        });
        using var document = JsonDocument.Parse(json.CanonicalJson);
        return document.RootElement.Clone();
    }
}
