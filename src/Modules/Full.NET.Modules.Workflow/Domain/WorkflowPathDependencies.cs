namespace Full.NET.Modules.Workflow.Domain;

/// <summary>验证被引用的活动在所有到达路径上必经，动态跳转也参与判断，回边通过已访问集合收敛。</summary>
internal static class WorkflowPathDependencies
{
    internal static bool Validate(WorkflowDefinitionDraft draft, IReadOnlyDictionary<string, string[]> edges,
        IEnumerable<(string Producer, string Consumer)> dependencies, string? startKey = null)
    {
        var routes = new Dictionary<string, WorkflowDynamicRoutePolicy>(StringComparer.Ordinal);
        foreach (var node in draft.Nodes.Where(node => node.NodeTypeKey == WorkflowDynamicRoutePolicy.NodeType))
        {
            if (!WorkflowDynamicRoutePolicy.TryRead(node.Config, null, out var policy) ||
                policy!.Targets.Any(target => !edges.ContainsKey(target.NodeKey))) return false;
            routes.Add(node.NodeKey, policy);
        }

        var start = startKey ?? draft.Nodes.FirstOrDefault(node => node.NodeTypeKey == "start")?.NodeKey;
        if (start is null) return false;
        var consumersByProducer = dependencies.ToLookup(pair => pair.Producer, pair => pair.Consumer, StringComparer.Ordinal);

        foreach (var consumers in consumersByProducer)
        {
            var targets = consumers.ToHashSet(StringComparer.Ordinal);
            var visited = new HashSet<string>(StringComparer.Ordinal);
            var pending = new Stack<string>();
            pending.Push(start);
            while (pending.TryPop(out var key))
            {
                if (key == consumers.Key || !visited.Add(key)) continue;
                if (targets.Contains(key)) return false;
                foreach (var successor in edges[key]) pending.Push(successor);
                if (routes.TryGetValue(key, out var route))
                {
                    foreach (var target in route.Targets) pending.Push(target.NodeKey);
                }
            }
        }
        return true;
    }
}
