using Full.NET.Abstractions.Messaging;
using global::MemoryPack;

namespace Full.NET.Modules.Workflow.Contracts;

/// <summary>企业活动 Webhook 只传递步骤及可选分配标识，禁止携带人员、表单、地址和签名密钥。</summary>
[MemoryPackable]
public partial record WorkflowActivityWebhookRequestedIntegrationEvent(
    Guid TenantId, Guid InstanceId, Guid StepId, Guid? AssignmentId, string NodeKey, string ListenerKey,
    string EventKey, DateTimeOffset OccurredAtUtc)
{
    public const string MessageType = "fullnet.workflow.activity.webhook_requested";
}

/// <summary>由 Webhooks 模块在自己的事务内按可信企业及事件名匹配订阅，入队后异步投递。</summary>
public interface IWorkflowActivityWebhookSink
{
    /// <summary>重投沿用原消息标识，禁止在消费事务内发送 HTTP 请求。</summary>
    Task EnqueueAsync(IntegrationEventContext context, WorkflowActivityWebhookRequestedIntegrationEvent value, CancellationToken token);
}
