using global::MemoryPack;

namespace Full.NET.Modules.Workflow.Contracts;

/// <summary>活动进入配置的监听阶段时请求执行固定版本通知动作；只携带定位信息，不携带表单、签名或来源脚本。</summary>
[MemoryPackable]
public partial record WorkflowActivityListenerRequestedIntegrationEvent(Guid InstanceId, Guid StepId, string NodeKey,
    string ListenerKey, string EventKey, string ActionKey, int ActionVersion, Guid RecipientUserId,
    string BusinessType, string BusinessId, DateTimeOffset OccurredAtUtc);

/// <summary>指派通知以真实待办或抄送标识区分同一步骤内的每次分配，不携带办理人资料。</summary>
[MemoryPackable]
public partial record WorkflowAssignmentListenerRequestedIntegrationEvent(
    Guid AssignmentId, WorkflowActivityListenerRequestedIntegrationEvent Listener);
