using System.Buffers;
using System.Text.Json;
using Full.NET.Modules.Notifications.Contracts;
using Full.NET.Modules.Workflow.Contracts;

namespace Full.NET.Modules.Notifications.Features.ProjectWorkflowNotifications;

/// <summary>将闭合 Workflow 事件映射为 Notifications 的模板化意图请求。</summary>
internal static class WorkflowNotificationRequestFactory
{
    private const string ProducerKey = "workflow";

    /// <summary>监听器仅接受闭合动作与阶段，幂等键绑定实际步骤和监听器，重投新消息标识也不重复通知。</summary>
    public static CreateNotificationIntentRequest Create(Guid messageId, WorkflowActivityListenerRequestedIntegrationEvent value)
    {
        if (value is { ActionKey: "notify.cc", ActionVersion: 1, EventKey: "assigned" } &&
            value.InstanceId != Guid.Empty && value.StepId != Guid.Empty && value.RecipientUserId != Guid.Empty &&
            Guid.TryParseExact(value.ListenerKey, "N", out var ccId) && ccId != Guid.Empty)
            return CreateCore(messageId, "workflow.cc.assigned", value.RecipientUserId, value.InstanceId,
                "workflow", value.InstanceId.ToString("D"), todoId: null) with { IdempotencyKey = $"workflow-cc-{ccId:N}" };
        if (value.EventKey is not ("created" or "completed" or "rejected"))
            throw new InvalidOperationException("notifications.workflow_listener_invalid");
        return CreateListener(messageId, value, null);
    }

    /// <summary>相同步骤多次转办或领取各有独立待办，重复投递同一待办只通知一次。</summary>
    public static CreateNotificationIntentRequest Create(Guid messageId, WorkflowAssignmentListenerRequestedIntegrationEvent value)
    {
        if (value.AssignmentId == Guid.Empty || value.Listener is not { EventKey: "assigned" })
            throw new InvalidOperationException("notifications.workflow_listener_invalid");
        return CreateListener(messageId, value.Listener, value.AssignmentId);
    }

    private static CreateNotificationIntentRequest CreateListener(Guid messageId,
        WorkflowActivityListenerRequestedIntegrationEvent value, Guid? assignmentId)
    {
        if (value.InstanceId == Guid.Empty || value.StepId == Guid.Empty || value.RecipientUserId == Guid.Empty ||
            value.ActionKey is not ("notify.initiator" or "notify.initiator.email" or "notify.initiator.sms"
                or "notify.initiator.dingtalk" or "notify.initiator.wecom" or "notify.initiator.wechat_miniprogram") || value.ActionVersion != 1 ||
            string.IsNullOrWhiteSpace(value.NodeKey) || value.NodeKey.Length > 128 ||
            string.IsNullOrWhiteSpace(value.ListenerKey) || value.ListenerKey.Length > 64)
            throw new InvalidOperationException("notifications.workflow_listener_invalid");
        var identity = $"{value.StepId:N}|{value.ListenerKey}|{value.EventKey}";
        if (assignmentId.HasValue) identity += $"|{assignmentId:N}";
        return CreateCore(messageId, "workflow.activity." + value.EventKey, value.RecipientUserId, value.InstanceId,
            value.BusinessType, value.BusinessId, todoId: null) with {
                IdempotencyKey = "workflow-listener-" + Convert.ToHexStringLower(System.Security.Cryptography.SHA256.HashData(
                    System.Text.Encoding.UTF8.GetBytes(identity)))
            };
    }

    /// <summary>人工催办以真实请求和待办稳定去重，与逾期提醒序号独立。</summary>
    public static CreateNotificationIntentRequest Create(Guid messageId, WorkflowTodoManualReminderRequestedIntegrationEvent value) =>
        CreateCore(messageId, "workflow.todo.manual_reminder", value.RecipientUserId, value.InstanceId,
            value.BusinessType, value.BusinessId, value.TodoId, manualRequestId: value.RequestId, manualSequence: value.ManualSequence);

    /// <summary>把待办到达事件映射为站内信意图。</summary>
    /// <param name="messageId">稳定 Outbox 消息标识。</param>
    /// <param name="integrationEvent">待办到达事件。</param>
    /// <returns>只包含定位待办所需字段的通知意图请求。</returns>
    public static CreateNotificationIntentRequest Create(
        Guid messageId,
        WorkflowTodoAssignedIntegrationEvent integrationEvent) =>
        CreateCore(
            messageId,
            "workflow.todo.assigned",
            integrationEvent.RecipientUserId,
            integrationEvent.InstanceId,
            integrationEvent.BusinessType,
            integrationEvent.BusinessId,
            integrationEvent.TodoId);

    /// <summary>把待办催办事件映射为带序号的站内信意图。</summary>
    /// <param name="messageId">稳定 Outbox 消息标识。</param>
    /// <param name="integrationEvent">待办催办事件。</param>
    /// <returns>催办通知意图。</returns>
    public static CreateNotificationIntentRequest Create(
        Guid messageId,
        WorkflowTodoReminderRequestedIntegrationEvent integrationEvent) =>
        CreateCore(messageId, "workflow.todo.reminder", integrationEvent.RecipientUserId,
            integrationEvent.InstanceId, integrationEvent.BusinessType, integrationEvent.BusinessId,
            integrationEvent.TodoId, integrationEvent.ReminderSequence);

    /// <summary>把待办升级事件映射为站内信意图。</summary>
    /// <param name="messageId">稳定 Outbox 消息标识。</param>
    /// <param name="integrationEvent">待办升级事件。</param>
    /// <returns>升级通知意图。</returns>
    public static CreateNotificationIntentRequest Create(
        Guid messageId,
        WorkflowTodoEscalationRequestedIntegrationEvent integrationEvent) =>
        CreateCore(messageId, "workflow.todo.escalation", integrationEvent.RecipientUserId,
            integrationEvent.InstanceId, integrationEvent.BusinessType, integrationEvent.BusinessId,
            integrationEvent.TodoId);

    /// <summary>把实例完成事件映射为站内信意图。</summary>
    /// <param name="messageId">稳定 Outbox 消息标识。</param>
    /// <param name="integrationEvent">实例完成事件。</param>
    /// <returns>通知流程发起人的意图请求。</returns>
    public static CreateNotificationIntentRequest Create(
        Guid messageId,
        WorkflowInstanceCompletedIntegrationEvent integrationEvent) =>
        CreateCore(
            messageId,
            "workflow.instance.completed",
            integrationEvent.RecipientUserId,
            integrationEvent.InstanceId,
            integrationEvent.BusinessType,
            integrationEvent.BusinessId,
            todoId: null);

    /// <summary>把实例驳回事件映射为站内信意图。</summary>
    /// <param name="messageId">稳定 Outbox 消息标识。</param>
    /// <param name="integrationEvent">实例驳回事件。</param>
    /// <returns>通知流程发起人的意图请求。</returns>
    public static CreateNotificationIntentRequest Create(
        Guid messageId,
        WorkflowInstanceRejectedIntegrationEvent integrationEvent) =>
        CreateCore(
            messageId,
            "workflow.instance.rejected",
            integrationEvent.RecipientUserId,
            integrationEvent.InstanceId,
            integrationEvent.BusinessType,
            integrationEvent.BusinessId,
            todoId: null);

    /// <summary>把实例取消事件映射为站内信意图。</summary>
    /// <param name="messageId">稳定 Outbox 消息标识。</param>
    /// <param name="integrationEvent">实例取消事件。</param>
    /// <returns>通知流程发起人的意图请求。</returns>
    public static CreateNotificationIntentRequest Create(
        Guid messageId,
        WorkflowInstanceCancelledIntegrationEvent integrationEvent) =>
        CreateCore(
            messageId,
            "workflow.instance.cancelled",
            integrationEvent.RecipientUserId,
            integrationEvent.InstanceId,
            integrationEvent.BusinessType,
            integrationEvent.BusinessId,
            todoId: null);

    /// <summary>创建使用同名场景和模板的稳定通知请求。</summary>
    /// <param name="messageId">稳定 Outbox 消息标识。</param>
    /// <param name="sceneKey">通知场景与模板键。</param>
    /// <param name="recipientUserId">受信收件人标识。</param>
    /// <param name="instanceId">工作流实例标识。</param>
    /// <param name="businessType">稳定业务类型。</param>
    /// <param name="businessId">稳定业务标识。</param>
    /// <param name="todoId">可选待办标识。</param>
    /// <param name="reminderSequence">提醒序号；仅在提供时写入模板参数。</param>
    /// <param name="manualRequestId">人工通知请求标识；提供后与待办标识共同生成幂等键。</param>
    /// <param name="manualSequence">人工通知序号；提供人工请求标识时必须同时提供。</param>
    /// <returns>可交给既有 Intent 管道的请求。</returns>
    private static CreateNotificationIntentRequest CreateCore(
        Guid messageId,
        string sceneKey,
        Guid recipientUserId,
        Guid instanceId,
        string businessType,
        string businessId,
        Guid? todoId,
        int? reminderSequence = null,
        Guid? manualRequestId = null,
        int? manualSequence = null)
    {
        var buffer = new ArrayBufferWriter<byte>();
        using (var writer = new Utf8JsonWriter(buffer))
        {
            writer.WriteStartObject();
            writer.WriteString("instanceId", instanceId);
            if (todoId is { } value)
            {
                writer.WriteString("todoId", value);
            }

            if (reminderSequence is { } sequence)
            {
                writer.WriteNumber("reminderSequence", sequence);
            }

            writer.WriteString("businessType", businessType);
            if (manualRequestId is { } requestId)
            {
                writer.WriteString("manualRequestId", requestId);
                writer.WriteNumber("manualSequence", manualSequence!.Value);
            }
            writer.WriteString("businessId", businessId);
            writer.WriteEndObject();
        }

        using var document = JsonDocument.Parse(buffer.WrittenMemory);
        return new CreateNotificationIntentRequest(
            ProducerKey,
            sceneKey,
            sceneKey,
            [new NotificationRecipientInput("user", recipientUserId.ToString("N"))],
            document.RootElement.Clone(),
            manualRequestId is { } manualId ? $"workflow-manual-{manualId:N}-{todoId:N}" : $"workflow-{messageId:N}",
            DeepLink: new NotificationDeepLink(todoId.HasValue ? "workflow_todo" : "workflow_instance", todoId ?? instanceId));
    }
}
