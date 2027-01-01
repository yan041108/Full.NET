using System.Text.Json;

namespace Full.NET.Modules.Workflow.Domain;

/// <summary>开始节点未指定范围时沿用入口授权。指定后仅允许来自可信目录的正向成员范围，多个来源取并集。</summary>
internal static class WorkflowStartAccess
{
    internal static bool TryRead(JsonElement config, out IReadOnlyList<WorkflowAssigneeSource> sources)
    {
        sources = [];
        if (config.ValueKind != JsonValueKind.Object) return false;
        if (!config.TryGetProperty("startAccess", out var value)) return true;
        return TryReadScope(value, out sources);
    }

    internal static bool TryReadScope(JsonElement value, out IReadOnlyList<WorkflowAssigneeSource> sources, bool allowPrimaryLeader = false)
    {
        sources = [];
        if (!WorkflowAssigneePolicy.TryReadPolicy(value, out var policy) || policy.Handling is not null ||
            policy.Sources.Any(source => !(allowPrimaryLeader && source.ResolverKindKey == WorkflowAssigneePolicy.InitiatorPrimaryUnitLeader) &&
                source.ResolverKindKey is not (WorkflowAssigneePolicy.SpecifiedUsers
                or WorkflowAssigneePolicy.RoleMembers or WorkflowAssigneePolicy.PositionMembers or WorkflowAssigneePolicy.OrganizationUnitMembers)) ||
            policy.Sources.SelectMany(source => source.UserIds).Distinct().Count() > 20) return false;
        sources = policy.Sources;
        return true;
    }
}
