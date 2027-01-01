using Full.NET.Abstractions.Messaging;
using Full.NET.Abstractions.Tenancy;
using Full.NET.Data.Abstractions;
using Full.NET.Modules.Webhooks.Contracts;
using Full.NET.Modules.Workflow.Contracts;

namespace Full.NET.Modules.Webhooks.Features.DeliverWebhooks;

/// <summary>工作流完成和节点监听共用受审查的企业队列边界。网络投递由独立 Worker 执行。</summary>
internal sealed class WorkflowInstanceCompletedWebhookSink(WebhookEventEnqueueService enqueueService,
    ICommandTransaction transaction, ICurrentTenantContextWriter tenantWriter) : IWorkflowInstanceCompletedSink, IWorkflowActivityWebhookSink
{
    /// <inheritdoc />
    public Task HandleAsync(IntegrationEventContext context, WorkflowInstanceCompletedIntegrationEvent integrationEvent, CancellationToken token)
    {
        if (context.TenantId is not { } tenantId) return Task.CompletedTask;
        var envelope = new WebhookEventEnvelope(WorkflowNotificationIntegrationEventTypes.InstanceCompleted, context.MessageId,
            tenantId, integrationEvent.OccurredAtUtc, new(integrationEvent.InstanceId, integrationEvent.RecipientUserId,
                integrationEvent.BusinessType, integrationEvent.BusinessId));
        return QueueAsync(context, tenantId, ct => enqueueService.EnqueueAsync(tenantId, envelope.EventType, context.MessageId, envelope, ct), token);
    }

    /// <inheritdoc />
    public Task EnqueueAsync(IntegrationEventContext context, WorkflowActivityWebhookRequestedIntegrationEvent value, CancellationToken token)
    {
        var envelope = new WebhookActivityEnvelope($"fullnet.workflow.activity.{value.EventKey}.{value.ListenerKey}",
            context.MessageId, value.TenantId, value.OccurredAtUtc,
            new(value.InstanceId, value.StepId, value.NodeKey, value.ListenerKey, value.EventKey, value.AssignmentId));
        return QueueAsync(context, value.TenantId, ct => enqueueService.EnqueueActivityAsync(envelope, ct), token);
    }

    private async Task QueueAsync(IntegrationEventContext context, Guid tenantId, Func<CancellationToken, Task> enqueue, CancellationToken token)
    {
        if (context.TenantId != tenantId || tenantId == Guid.Empty || context.MessageId == Guid.Empty ||
            tenantWriter.IsAvailable && !tenantWriter.IsHost && tenantWriter.Id != tenantId)
            throw new InvalidOperationException("webhooks.workflow_tenant_context_invalid");
        var wasHost = tenantWriter.IsHost;
        var previous = !wasHost && tenantWriter.IsAvailable && tenantWriter.Id is { } id
            ? new TenantContext(id, tenantWriter.Identifier ?? id.ToString("D"), tenantWriter.Name ?? id.ToString("D")) : null;
        try
        {
            // 仅从可信事件信封恢复企业，队列使用既有 Host SQL 且显式限定企业和事件类型。
            tenantWriter.SetHost();
            await transaction.ExecuteAsync(async ct =>
            {
                await enqueue(ct).ConfigureAwait(false);
                return 0;
            }, token).ConfigureAwait(false);
        }
        finally
        {
            if (wasHost) tenantWriter.SetHost();
            else if (previous is not null) tenantWriter.SetTenant(previous);
            else tenantWriter.Clear();
        }
    }
}

/// <summary>活动投递与完成投递保持相同信封格式，按事件类型使用独立数据契约。</summary>
internal sealed record WebhookActivityEnvelope(string EventType, Guid EventId, Guid TenantId, DateTimeOffset OccurredAtUtc,
    WebhookActivityData Data);

/// <summary>按真实活动分配标识区分同一步骤的多次指派，正文不传递人员资料。</summary>
internal sealed record WebhookActivityData(Guid InstanceId, Guid StepId, string NodeKey, string ListenerKey, string EventKey,
    Guid? AssignmentId);
