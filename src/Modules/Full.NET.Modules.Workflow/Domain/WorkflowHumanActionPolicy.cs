using System.Text.Json;
using Full.NET.Abstractions.Results;
using Full.NET.Modules.Workflow.Contracts;
using Full.NET.Modules.Workflow.Serialization;

namespace Full.NET.Modules.Workflow.Domain;

/// <summary>发布版本的动作策略只收紧平台授权，不给当前用户增加权限。</summary>
internal sealed record WorkflowHumanActionPolicy(IReadOnlySet<string> Actions, bool SignRequired, bool CommentRequired, string? ReturnTargetNodeKey = null)
{
    /// <summary>名称随定义版本固定，只用于展示。停用动作的名称留在定义中，不能据此获得权限。</summary>
    public IReadOnlyDictionary<string, string> ActionLabels { get; private init; } = new Dictionary<string, string>();

    private static readonly HashSet<string> KnownActions = new(StringComparer.Ordinal)
        { "approve", "reject", "return", "transfer", "delegate", "countersign", "remind" };
    private static readonly HashSet<string> TaskActions = new(StringComparer.Ordinal) { "complete", "return", "transfer", "delegate", "remind" };
    private static readonly HashSet<string> VoteActions = new(StringComparer.Ordinal) { "vote", "transfer", "delegate", "remind" };
    private static readonly HashSet<string> ClaimActions = new(StringComparer.Ordinal) { "complete", "release", "transfer", "delegate", "remind" };

    public static bool TryRead(JsonElement config, out WorkflowHumanActionPolicy? policy, string nodeTypeKey = WorkflowHumanActivityKinds.Approval)
    {
        policy = null;
        if (config.ValueKind != JsonValueKind.Object ||
            config.EnumerateObject().GroupBy(item => item.Name, StringComparer.Ordinal).Any(group => group.Count() > 1) ||
            !ReadFlag(config, "signRequired", out var sign) || !ReadFlag(config, "commentRequired", out var comment))
            return false;
        if (!WorkflowHumanActivityKinds.IsFormActivity(nodeTypeKey)) return false;
        IReadOnlySet<string> knownActions = nodeTypeKey switch
        {
            WorkflowHumanActivityKinds.Task => TaskActions,
            WorkflowHumanActivityKinds.Vote => VoteActions,
            WorkflowHumanActivityKinds.Claim => ClaimActions,
            _ => KnownActions,
        };
        var actions = new HashSet<string>(knownActions, StringComparer.Ordinal);
        if (config.TryGetProperty("operationPermissions", out var permissions))
        {
            if (permissions.ValueKind != JsonValueKind.Object) return false;
            actions.Clear();
            var seen = new HashSet<string>(StringComparer.Ordinal);
            foreach (var entry in permissions.EnumerateObject())
            {
                if (!knownActions.Contains(entry.Name) || !seen.Add(entry.Name) ||
                    entry.Value.ValueKind is not (JsonValueKind.True or JsonValueKind.False)) return false;
                if (entry.Value.GetBoolean()) actions.Add(entry.Name);
            }
        }
        var labels = new Dictionary<string, string>(StringComparer.Ordinal);
        if (config.TryGetProperty("actionLabels", out var names))
        {
            if (names.ValueKind != JsonValueKind.Object) return false;
            foreach (var entry in names.EnumerateObject())
            {
                // 弃权是投票选项，显示名称不向动作集合添加新权限。
                var abstain = nodeTypeKey == WorkflowHumanActivityKinds.Vote && entry.Name == "abstain";
                if ((!abstain && !knownActions.Contains(entry.Name)) || entry.Value.ValueKind != JsonValueKind.String ||
                    entry.Value.GetString() is not { Length: > 0 and <= 128 } label || label.Trim() != label ||
                    label.Any(c => char.IsControl(c) || c is '<' or '>' or '\u061c' or '\u200e' or '\u200f' or
                        >= '\u2028' and <= '\u202e' or >= '\u2066' and <= '\u2069') ||
                    !labels.TryAdd(entry.Name, label)) return false;
            }
        }
        string? target = null;
        if (config.TryGetProperty("returnTargetNodeKey", out var selected))
        {
            if (!actions.Contains("return") || selected.ValueKind != JsonValueKind.String ||
                selected.GetString() is not { } key || !WorkflowNodeKeyValidator.IsValid(key)) return false;
            target = key;
        }
        policy = new(actions, sign, comment, target) { ActionLabels = labels };
        return true;
    }

    /// <summary>固定退回必须指向每条到达路径上都存在且能重建办理快照的前序区域入口。</summary>
    public static bool ValidateReturnTargets(WorkflowDefinitionDraft draft, IReadOnlyDictionary<string, string[]> edges)
    {
        var dependencies = new List<(string Producer, string Consumer)>();
        foreach (var node in draft.Nodes)
        {
            if (node.Config.ValueKind != JsonValueKind.Object || !node.Config.TryGetProperty("returnTargetNodeKey", out _)) continue;
            if (!TryRead(node.Config, out var policy, node.NodeTypeKey) || policy!.ReturnTargetNodeKey is not { } target ||
                target == node.NodeKey || !draft.Nodes.Any(candidate => candidate.NodeKey == target &&
                    candidate.NodeTypeKey is WorkflowHumanActivityKinds.Approval or WorkflowHumanActivityKinds.GroupApproval or WorkflowHumanActivityKinds.Task)) return false;
            dependencies.Add((target, node.NodeKey));
        }
        return dependencies.Count == 0 || WorkflowPathDependencies.Validate(draft, edges, dependencies) &&
            WorkflowStructuredRegionPlan.TryCreate(draft, edges, out var structure) &&
            dependencies.All(pair => structure!.TryDescribeReturnRegion(pair.Producer, pair.Consumer, out _, out _));
    }

    public static bool TryResolve(string canonicalJson, string nodeKey, out WorkflowHumanActionPolicy? policy)
    {
        policy = null;
        var draft = JsonSerializer.Deserialize(canonicalJson, WorkflowJsonSerializerContext.Default.WorkflowDefinitionDraft);
        var node = draft?.Nodes.SingleOrDefault(item => item.NodeKey == nodeKey);
        return node is not null && WorkflowHumanActivityKinds.IsFormActivity(node.NodeTypeKey) && TryRead(node.Config, out policy, node.NodeTypeKey);
    }

    public Result<bool> Validate(string actionKey, string? comment, Guid? signatureFileId)
    {
        if (!Actions.Contains(actionKey)) return Failure(WorkflowErrorCodes.TodoActionForbidden, ErrorType.Forbidden);
        if (CommentRequired && string.IsNullOrWhiteSpace(comment)) return Failure(WorkflowErrorCodes.TodoCommentRequired, ErrorType.Validation);
        if (SignRequired && (signatureFileId is null || signatureFileId == Guid.Empty))
            return Failure(WorkflowErrorCodes.TodoSignatureRequired, ErrorType.Validation);
        return Result<bool>.Success(true);
    }

    private static bool ReadFlag(JsonElement config, string key, out bool value)
    {
        value = false;
        if (!config.TryGetProperty(key, out var item)) return true;
        if (item.ValueKind is not (JsonValueKind.True or JsonValueKind.False)) return false;
        value = item.GetBoolean();
        return true;
    }

    private static Result<bool> Failure(string code, ErrorType type) =>
        Result<bool>.Failure(new Error(code, "The workflow action does not satisfy the published node policy.", type));
}
