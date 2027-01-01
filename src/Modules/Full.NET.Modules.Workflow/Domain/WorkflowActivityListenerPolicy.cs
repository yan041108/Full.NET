using System.Text.Json;
using Full.NET.Data.Abstractions;
using Full.NET.Modules.Workflow.Persistence;
using Full.NET.Modules.Workflow.Serialization;

namespace Full.NET.Modules.Workflow.Domain;

/// <summary>监听器只绑定已实现的静态动作；创建按活动步骤，指派按实际待办或抄送，完成按整个活动收敛。</summary>
internal sealed record WorkflowActivityListenerPolicy(string ListenerKey, string EventKey, string Action = "notify.initiator")
{
    public const string WebhookAction = "webhook.activity";
    public const string ActionKey = "notify.initiator";
    /// <summary>转办和加签使用原实例的发布版本，不能改读当前草稿或其他租户的监听配置。</summary>
    public static async Task<WorkflowNodeDraft> ReadPublishedNodeAsync(IQueryExecutor query,
        WorkflowInstanceRecord instance, WorkflowTodoRuntimeRecord todo, CancellationToken token)
    {
        var asset = await query.QuerySingleOrDefaultAsync<WorkflowRuntimeAssetRecord>(WorkflowSql.FindRuntimeAsset,
            WorkflowSqlParameters.Create(("DefinitionVersionId", instance.DefinitionVersionId),
                ("TenantScopeKey", instance.TenantScopeKey)), token).ConfigureAwait(false);
        var draft = asset is null ? null : JsonSerializer.Deserialize(asset.CanonicalJson, WorkflowJsonSerializerContext.Default.WorkflowDefinitionDraft);
        var node = draft?.Nodes.SingleOrDefault(item => item.NodeKey == todo.NodeKey && item.NodeTypeKey == todo.NodeTypeKey);
        if (todo.InstanceId != instance.Id || asset?.DefinitionVersionId != instance.DefinitionVersionId ||
            node is null || !WorkflowHumanActivityKinds.IsFormActivity(node.NodeTypeKey))
            throw new InvalidOperationException("workflow.listeners.invalid");
        return node;
    }

    public static bool TryRead(string nodeType, JsonElement config, out IReadOnlyList<WorkflowActivityListenerPolicy> listeners)
    {
        listeners = [];
        if (config.ValueKind != JsonValueKind.Object) return false;
        var properties = config.EnumerateObject().Where(item => item.NameEquals("listeners")).ToArray();
        if (properties.Length == 0) return true;
        if (properties.Length != 1 || nodeType != "notify.cc" && !WorkflowHumanActivityKinds.IsFormActivity(nodeType)) return false;
        var array = properties[0].Value;
        if (array.ValueKind != JsonValueKind.Array || array.GetArrayLength() > 8) return false;
        var result = new List<WorkflowActivityListenerPolicy>();
        var keys = new HashSet<string>(StringComparer.Ordinal);
        foreach (var item in array.EnumerateArray())
        {
            if (item.ValueKind != JsonValueKind.Object) return false;
            var fields = item.EnumerateObject().ToArray();
            if (fields.Length is not (4 or 5) || fields.Select(field => field.Name).Distinct(StringComparer.Ordinal).Count() != fields.Length ||
                fields.Any(field => field.Name is not ("listenerKey" or "eventKey" or "actionKey" or "actionVersion" or "enabled"))) return false;
            if (!item.TryGetProperty("listenerKey", out var key) || key.ValueKind != JsonValueKind.String ||
                key.GetString()!.Length > 64 || !WorkflowNodeKeyValidator.IsValid(key.GetString()) || !keys.Add(key.GetString()!)) return false;
            if (!item.TryGetProperty("eventKey", out var phase) || phase.ValueKind != JsonValueKind.String || phase.GetString() is not ("created" or "assigned" or "completed" or "rejected") ||
                nodeType == "notify.cc" && phase.GetString() == "rejected" ||
                !item.TryGetProperty("actionKey", out var action) || action.ValueKind != JsonValueKind.String || action.GetString() is not
                    (WebhookAction or ActionKey or "notify.initiator.email" or "notify.initiator.sms" or "notify.initiator.dingtalk"
                    or "notify.initiator.wecom" or "notify.initiator.wechat_miniprogram") ||
                !item.TryGetProperty("actionVersion", out var version) || version.ValueKind != JsonValueKind.Number || !version.TryGetInt32(out var number) || number != 1) return false;
            // 订阅键会进入 HTTP 事件头，限制为大小写无歧义的可打印 ASCII。
            if (action.GetString() == WebhookAction && !ValidWebhookKey(key.GetString())) return false;
            // 停用仅影响执行。发布时仍校验完整配置并保留键的唯一性，避免重新启用时产生歧义。
            if (item.TryGetProperty("enabled", out var enabled))
            {
                if (enabled.ValueKind == JsonValueKind.False) continue;
                if (enabled.ValueKind != JsonValueKind.True) return false;
            }
            result.Add(new(key.GetString()!, phase.GetString()!, action.GetString()!));
        }
        listeners = result.AsReadOnly();
        return true;
    }

    internal static bool ValidWebhookKey(string? key) => key is { Length: > 0 and <= 64 } &&
        char.IsAsciiLetterLower(key[0]) && key.All(c => char.IsAsciiLetterLower(c) || char.IsAsciiDigit(c) || c is '.' or '-' or '_');
}
