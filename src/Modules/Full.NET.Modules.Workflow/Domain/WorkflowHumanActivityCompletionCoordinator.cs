using System.Text.Json;
using Full.NET.Abstractions.Results;
using Full.NET.Data.Abstractions;
using Full.NET.Messaging.Abstractions;
using Full.NET.Modules.Workflow.Contracts;
using Full.NET.Modules.Workflow.Persistence;

namespace Full.NET.Modules.Workflow.Domain;

/// <summary>真实活动最终收敛时在同一个实例锁事务内完成派生字段和静态业务通知；失败整体回滚。</summary>
internal sealed class WorkflowHumanActivityCompletionCoordinator(WorkflowResultCallbackWriter callbacks, IOutboxWriter outbox)
{
    public async Task<Result<WorkflowResultCallbackOutput>> ApplyAsync(WorkflowInstanceRecord instance, Guid stepId, string nodeKey,
        WorkflowRuntimePlan plan, IReadOnlyDictionary<string, JsonElement> expectedValues, bool accepted, Guid? attributionUserId,
        Guid? joinId, string? branchKey, DateTimeOffset now, CancellationToken token)
    {
        if (!plan.TryGetActivityListeners(nodeKey, out var listeners))
            return Result<WorkflowResultCallbackOutput>.Failure(new(WorkflowErrorCodes.SchemaInvalid, "The published activity listeners are invalid.", ErrorType.BusinessRule));
        var result = await callbacks.ApplyAsync(instance, stepId, nodeKey, plan, expectedValues, accepted,
            attributionUserId, joinId, branchKey, now, token).ConfigureAwait(false);
        if (!result.IsSuccess) return result;
        await PublishListenersAsync(outbox, instance, stepId, nodeKey, listeners, accepted ? "completed" : "rejected", now, token)
            .ConfigureAwait(false);
        return result;
    }

    /// <summary>真实活动创建一次，只有当前已实际生成的待办才产生指派事件。抢单候选人尚未领取。</summary>
    internal async Task PublishActivationAsync(WorkflowInstanceRecord instance, WorkflowRuntimePlan plan, Guid stepId,
        string nodeKey, IReadOnlyList<Guid> todoIds, DateTimeOffset now, CancellationToken token)
    {
        if (!plan.TryGetActivityListeners(nodeKey, out var listeners))
            throw new InvalidOperationException("workflow.listeners.invalid");
        if (listeners.Count == 0) return;
        await PublishListenersAsync(outbox, instance, stepId, nodeKey, listeners, "created", now, token).ConfigureAwait(false);
        foreach (var todoId in todoIds)
            await PublishListenersAsync(outbox, instance, stepId, nodeKey, listeners, "assigned", now, token, todoId).ConfigureAwait(false);
    }

    /// <summary>步骤按监听器去重，实际分配另带待办或抄送标识，转办和再领取不会被原待办吞掉。</summary>
    internal static async Task PublishListenersAsync(IOutboxWriter outbox, WorkflowInstanceRecord instance, Guid stepId,
        string nodeKey, IReadOnlyList<WorkflowActivityListenerPolicy> listeners, string phase, DateTimeOffset now,
        CancellationToken token, Guid? assignmentId = null)
    {
        if ((phase == "assigned") != assignmentId.HasValue || assignmentId == Guid.Empty)
            throw new InvalidOperationException("workflow.listeners.invalid_assignment");
        foreach (var listener in listeners.Where(item => item.EventKey == phase))
        {
            var metadata = IntegrationEventMetadata.Create(instance.Id.ToString("D"), "fullnet.workflow");
            if (listener.Action == WorkflowActivityListenerPolicy.WebhookAction)
            {
                if (instance.TenantId is not { } tenantId || tenantId == Guid.Empty ||
                    instance.TenantScopeKey != $"tenant:{tenantId:N}") throw new InvalidOperationException("workflow.listeners.tenant_required");
                await outbox.AddAsync(WorkflowActivityWebhookRequestedIntegrationEvent.MessageType, 1,
                    new WorkflowActivityWebhookRequestedIntegrationEvent(tenantId, instance.Id, stepId, assignmentId,
                        nodeKey, listener.ListenerKey, phase, now), metadata, token).ConfigureAwait(false);
                continue;
            }
            var value = new WorkflowActivityListenerRequestedIntegrationEvent(instance.Id, stepId, nodeKey, listener.ListenerKey,
                phase, listener.Action, 1, instance.StartedById, instance.BusinessType, instance.BusinessId, now);
            if (assignmentId is { } id)
                await outbox.AddAsync(WorkflowNotificationIntegrationEventTypes.AssignmentListenerRequested, 1,
                    new WorkflowAssignmentListenerRequestedIntegrationEvent(id, value), metadata, token).ConfigureAwait(false);
            else
                await outbox.AddAsync(WorkflowNotificationIntegrationEventTypes.ActivityListenerRequested, 1, value, metadata, token).ConfigureAwait(false);
        }
    }
}
