using Full.NET.Abstractions.Messaging;
using Full.NET.Data.Abstractions;
using Full.NET.Modules.Workflow.Contracts;

namespace Full.NET.Modules.Notifications.Features.ProjectWorkflowNotifications;

/// <summary>每个实际指派只投递到配置的渠道，保持发起人收件范围。</summary>
internal sealed class WorkflowAssignmentListenerIntegrationEventHandler(IIntegrationEventSerializer serializer,
    WorkflowNotificationProjectionService projection) : IIntegrationEventHandler
{
    public string EventType => WorkflowNotificationIntegrationEventTypes.AssignmentListenerRequested;
    public int SchemaVersion => 1;
    public IntegrationEventIdempotencyStrategy IdempotencyStrategy => IntegrationEventIdempotencyStrategy.MessageIdDeduplication;
    public Task HandleAsync(IntegrationEventContext context, ReadOnlyMemory<byte> payload, CancellationToken token)
    {
        var value = serializer.Deserialize<WorkflowAssignmentListenerRequestedIntegrationEvent>(payload);
        var request = WorkflowNotificationRequestFactory.Create(context.MessageId, value);
        var listener = value.Listener;
        return projection.ProjectAsync(context.TenantId, listener.RecipientUserId, request, token,
            listener.ActionKey == "notify.initiator" ? "inbox" : listener.ActionKey["notify.initiator.".Length..]);
    }
    public Task HandleAsync(ReadOnlyMemory<byte> payload, CancellationToken token) =>
        throw new InvalidOperationException("notifications.workflow_message_context_required");
}
