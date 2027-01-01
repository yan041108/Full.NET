using System.Text.Json;

namespace Full.NET.Modules.Workflow.Domain;

/// <summary>业务码跳转只允许指向同一串行路径上的后续节点。把真实出口加入拓扑后再检查人审和等待依赖。</summary>
internal static class WorkflowConnectorRoutes
{
    internal static bool TryAdd(IReadOnlyDictionary<string, WorkflowNodeDraft> nodes,
        Dictionary<string, string[]> edges)
    {
        foreach (var node in nodes.Values.Where(n => n.NodeTypeKey == "integration.trigger"))
        {
            if (!WorkflowConnectorPolicy.TryRead(node.Config, null, out var policy)) return false;
            if (!policy!.CanRoute) continue;
            if (edges[node.NodeKey] is not [var normal]) return false;

            // 只沿定义声明的普通后继找目标，不能沿另一个跳转、超时出口或者分支进入不同执行区域。
            var remaining = policy.RouteTargets.ToHashSet(StringComparer.Ordinal);
            var visited = new HashSet<string>(StringComparer.Ordinal) { node.NodeKey };
            var key = normal;
            while (remaining.Count > 0)
            {
                if (!visited.Add(key) || !nodes.TryGetValue(key, out var target) ||
                    target.NodeTypeKey is "start" or "gateway.parallel" or "gateway.inclusive") return false;
                if (key != normal) remaining.Remove(key);
                if (remaining.Count == 0) break;
                if (target.NodeTypeKey is "gateway.exclusive" or "business.command" or "control.route" or "end" ||
                    target.Config.ValueKind != JsonValueKind.Object ||
                    !target.Config.TryGetProperty("nextNodeKeys", out var next) || next.ValueKind != JsonValueKind.Array ||
                    next.GetArrayLength() != 1 || next[0].ValueKind != JsonValueKind.String) return false;
                key = next[0].GetString()!;
            }
            edges[node.NodeKey] = new[] { normal }.Concat(policy.RouteTargets).Distinct(StringComparer.Ordinal).ToArray();
        }
        return edges.Values.Sum(keys => keys.Length) <= WorkflowDefinitionCompiler.MaximumEdges;
    }
}
