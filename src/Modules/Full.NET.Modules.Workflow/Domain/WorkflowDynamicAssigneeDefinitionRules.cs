namespace Full.NET.Modules.Workflow.Domain;

/// <summary>动态来源在发布时绑定字段和先行活动，不把未选中的分支或任意文本当成办理身份。</summary>
internal static class WorkflowDynamicAssigneeDefinitionRules
{
    public static IEnumerable<WorkflowAssigneeSource> Sources(WorkflowNodeDraft node)
    {
        if (node.NodeTypeKey == "notify.cc") return WorkflowCcNodeConfiguration.TryReadPolicy(node.Config, out var recipients) ? recipients.Sources : [];
        if (!WorkflowHumanActivityKinds.IsFormActivity(node.NodeTypeKey)) return [];
        if (node.NodeTypeKey == WorkflowHumanActivityKinds.GroupApproval)
            return WorkflowGroupApprovalConfiguration.TryRead(node.Config, out var groups)
                ? groups!.Groups.SelectMany(group => group.AssigneePolicy.Sources) : [];
        return WorkflowAssigneePolicy.TryRead(node.Config, out var policy) ? policy.Sources : [];
    }

    public static bool ValidateGraph(WorkflowDefinitionDraft draft, IReadOnlyDictionary<string, string[]> edges, string start)
    {
        var nodes = draft.Nodes.ToDictionary(node => node.NodeKey, StringComparer.Ordinal);
        var selections = draft.Nodes.SelectMany(Sources).Where(source => source.ResolverKindKey == WorkflowAssigneePolicy.StarterSelectedUsers).ToArray();
        if (selections.Length > WorkflowStarterSelectionPolicy.MaximumSelections || selections.Any(source => source.StarterSelection is null) ||
            selections.Select(source => source.StarterSelection!.SelectionKey).Distinct(StringComparer.Ordinal).Count() != selections.Length) return false;
        // 远程人员只允许直接消费唯一同步触发器的指定输出，禁止绕过连接器的其他入口。
        foreach (var node in draft.Nodes)
        {
            var remote = Sources(node).Where(source => source.ResolverKindKey == WorkflowAssigneePolicy.ConnectorUsers).ToArray();
            if (remote.Length == 0) continue;
            foreach (var route in draft.Nodes.Where(item => item.NodeTypeKey == WorkflowDynamicRoutePolicy.NodeType))
            {
                if (!WorkflowDynamicRoutePolicy.TryRead(route.Config, null, out var routing) ||
                    routing!.Targets.Any(target => target.NodeKey == node.NodeKey)) return false;
            }
            var producers = edges.Where(edge => edge.Value.Contains(node.NodeKey)).Select(edge => edge.Key).Take(2).ToArray();
            if (producers.Length != 1 || !nodes.TryGetValue(producers[0], out var producer) ||
                producer.NodeTypeKey != "integration.trigger" || !WorkflowConnectorPolicy.TryRead(producer.Config, null, out var policy) ||
                policy!.IgnoredCodes is not null || policy.DefaultCodeAction == WorkflowResponseAction.Ignore || policy.CanRoute || remote.Any(source => source.FieldKey is not { } field || !policy.OutputFields.ContainsKey(field))) return false;
        }
        var dependencies = new List<(string Producer, string Consumer)>();
        foreach (var node in draft.Nodes)
        foreach (var source in Sources(node).Where(source => source.ResolverKindKey is WorkflowAssigneePolicy.PreviousActors or WorkflowAssigneePolicy.PreviousParticipants))
        {
            if (source.PreviousNodeKey is not { } previous || previous == node.NodeKey || !nodes.TryGetValue(previous, out var ancestor) ||
                !WorkflowHumanActivityKinds.IsFormActivity(ancestor.NodeTypeKey)) return false;
            dependencies.Add((previous, node.NodeKey));
        }
        return dependencies.Count == 0 || WorkflowPathDependencies.Validate(draft, edges, dependencies, start);
    }

    public static bool ValidateFields(WorkflowDefinitionDraft draft, WorkflowFormSchema schema)
    {
        if (schema.Sections is null || schema.Sections.Any(section => section?.Fields is null)) return false;
        var fields = new Dictionary<string, WorkflowFormField>(StringComparer.Ordinal);
        foreach (var field in schema.Sections.SelectMany(section => section.Fields))
            if (field is null || !fields.TryAdd(field.FieldKey, field)) return false;
        return draft.Nodes.SelectMany(Sources).Where(source => source.ResolverKindKey is WorkflowAssigneePolicy.ConnectorUsers or WorkflowAssigneePolicy.FormUsers or WorkflowAssigneePolicy.FormUnits)
            .All(source => source.FieldKey is { } key && fields.TryGetValue(key, out var field) && WorkflowAssigneeFieldValues.Supports(field));
    }
}
