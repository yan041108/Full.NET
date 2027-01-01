using Full.NET.Abstractions.Messaging;
using Full.NET.Data.Abstractions;
using Full.NET.Modules.Workflow.Contracts;
using Full.NET.Modules.Workflow.Domain;

namespace Full.NET.Modules.Workflow.Execution;

/// <summary>单一路由消费企业监听事件。订阅及投递由 Webhooks 模块持有，重复消息沿用原标识。</summary>
internal sealed class WorkflowActivityWebhookRequestedHandler(IIntegrationEventSerializer serializer,
    IEnumerable<IWorkflowActivityWebhookSink> sinks) : IIntegrationEventHandler
{
    public string EventType => WorkflowActivityWebhookRequestedIntegrationEvent.MessageType;
    public int SchemaVersion => 1;
    public IntegrationEventIdempotencyStrategy IdempotencyStrategy => IntegrationEventIdempotencyStrategy.MessageIdDeduplication;

    public Task HandleAsync(ReadOnlyMemory<byte> payload, CancellationToken token) =>
        throw new InvalidOperationException("workflow.webhook.invalid_envelope");

    public async Task HandleAsync(IntegrationEventContext context, ReadOnlyMemory<byte> payload, CancellationToken token)
    {
        if (context is null || context.MessageType != EventType || context.SchemaVersion != SchemaVersion ||
            context.MessageId == Guid.Empty || context.TenantId is null || context.TenantId == Guid.Empty || payload.Length is 0 or > 2048)
            throw new InvalidOperationException("workflow.webhook.invalid_envelope");
        var value = serializer.Deserialize<WorkflowActivityWebhookRequestedIntegrationEvent>(payload);
        if (value is null || value.TenantId != context.TenantId || value.InstanceId == Guid.Empty || value.StepId == Guid.Empty ||
            value.OccurredAtUtc == default || !WorkflowNodeKeyValidator.IsValid(value.NodeKey) ||
            !WorkflowActivityListenerPolicy.ValidWebhookKey(value.ListenerKey) ||
            value.EventKey is not ("created" or "assigned" or "completed" or "rejected") ||
            value.AssignmentId == Guid.Empty || (value.EventKey == "assigned") != value.AssignmentId.HasValue)
            throw new InvalidOperationException("workflow.webhook.invalid_activity");
        await sinks.Single().EnqueueAsync(context, value, token).ConfigureAwait(false);
    }
}
