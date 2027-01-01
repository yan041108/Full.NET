using Full.NET.Abstractions.Ids;
using Full.NET.Messaging.Abstractions;
using Full.NET.Modules.Workflow.Contracts;
using Full.NET.Data.Abstractions;
using Full.NET.Modules.Workflow.Persistence;

namespace Full.NET.Modules.Workflow.Domain;

/// <summary>发起人和业务标识取自正在推进的实例，监听器取自其固定版本。</summary>
internal sealed record WorkflowCcExecutionContext(WorkflowInstanceRecord Instance, IReadOnlyList<WorkflowActivityListenerPolicy> Listeners, WorkflowCcView? View = null);

/// <summary>在调用方的 Workflow 本地事务内落库同步抄送步骤和实例级收件人。</summary>
/// <param name="queryExecutor">受控查询执行器。</param>
/// <param name="commandExecutor">显式 SQL 命令执行器。</param>
/// <param name="idGenerator">UUID v7 标识生成器。</param>
/// <param name="outbox">同一事务内按首次抄送的用户写入可靠通知。</param>
internal sealed class WorkflowCcTransitionWriter(
    IQueryExecutor queryExecutor,
    ICommandExecutor commandExecutor,
    IIdGenerator idGenerator, IOutboxWriter outbox)
{
    /// <summary>按计划顺序写入抄送步骤，并跳过当前实例已经知会的用户。</summary>
    /// <param name="instanceId">工作流实例标识。</param>
    /// <param name="tenantScopeKey">可信租户作用域键。</param>
    /// <param name="executionEpochId">当前执行轮次标识。</param>
    /// <param name="ccNodes">经过编译器验证的有序抄送节点。</param>
    /// <param name="nextExecutionSequence">首个抄送步骤可用的实例内单调执行序号。</param>
    /// <param name="occurredAtUtc">统一业务发生时间。</param>
    /// <param name="cancellationToken">调用方本地事务取消令牌。</param>
    /// <param name="trace">可选的当前路径因果游标；提供时随步骤写入推进。</param>
    /// <returns>写完后的下一执行序号；没有抄送节点时返回原序号。</returns>
    public async Task<long> WriteAsync(
        Guid instanceId,
        string tenantScopeKey,
        Guid executionEpochId,
        IReadOnlyList<WorkflowCcRuntimeNode> ccNodes,
        long nextExecutionSequence,
        DateTimeOffset occurredAtUtc,
        CancellationToken cancellationToken = default, WorkflowActivationTrace? trace=null)
    {
        if (ccNodes.Count == 0)
        {
            return nextExecutionSequence;
        }

        var knownRecipients = await LoadKnownRecipientsAsync(
            instanceId,
            tenantScopeKey,
            cancellationToken).ConfigureAwait(false);

        foreach (var node in ccNodes)
        {
            var executionSequence = nextExecutionSequence++;
            await WriteNodeAsync(
                instanceId,
                executionEpochId,
                node,
                knownRecipients,
                executionSequence,
                occurredAtUtc,
                tenantScopeKey,
                cancellationToken, trace).ConfigureAwait(false);
        }

        return nextExecutionSequence;
    }

    /// <summary>一次读取实例已知抄送人，供混合自动节点迁移复用。</summary>
    /// <param name="instanceId">工作流实例标识。</param>
    /// <param name="tenantScopeKey">可信租户作用域键。</param>
    /// <param name="cancellationToken">调用方本地事务取消令牌。</param>
    /// <returns>可在后续节点间共享的实例级抄送人集合。</returns>
    internal async Task<HashSet<Guid>> LoadKnownRecipientsAsync(
        Guid instanceId,
        string tenantScopeKey,
        CancellationToken cancellationToken)
    {
        var existing = await queryExecutor.QueryAsync<Guid>(
            WorkflowSql.ListCcRecipientIdsByInstance,
            WorkflowSqlParameters.Create(
                ("InstanceId", instanceId),
                ("TenantScopeKey", tenantScopeKey)),
            cancellationToken).ConfigureAwait(false);
        return existing.ToHashSet();
    }

    /// <summary>写入单个抄送步骤，并使用迁移级集合保持实例收件人去重。</summary>
    /// <param name="instanceId">工作流实例标识。</param>
    /// <param name="executionEpochId">当前执行轮次标识，用于步骤及绑定。</param>
    /// <param name="node">经过编译器验证的抄送节点。</param>
    /// <param name="knownRecipients">同一实例已经知会的用户集合；会加入本节点新收件人，供同一事务后续节点去重。</param>
    /// <param name="executionSequence">本次实例迁移的单调执行序号。</param>
    /// <param name="occurredAtUtc">统一业务发生时间。</param>
    /// <param name="tenantScopeKey">必须与实例一致的可信作用域键。</param>
    /// <param name="cancellationToken">调用方本地事务取消令牌。</param>
    /// <param name="trace">可选的当前路径因果游标；提供时记录步骤的前驱及分支。</param>
    /// <returns>步骤及本节点新增收件人写入完成的任务；已有收件人不重复写入，但仍保留节点步骤。</returns>
    /// <exception cref="InvalidOperationException">无法在可信作用域写入抄送步骤或建立活动绑定。</exception>
    internal async Task WriteNodeAsync(
        Guid instanceId,
        Guid executionEpochId,
        WorkflowCcRuntimeNode node,
        ISet<Guid> knownRecipients,
        long executionSequence,
        DateTimeOffset occurredAtUtc,
        string tenantScopeKey,
        CancellationToken cancellationToken, WorkflowActivationTrace? trace=null)
    {
        var stepId = idGenerator.NewId();
        var json = node.ResolutionJson;
        var hash = node.ResolutionHash;
        if (node.CcContext is { View: { } view } delivery && node.RecipientUserIds.Any(id => !knownRecipients.Contains(id)))
        {
            // 只在首次知会时绑定可见字段。后续重复知会不能放宽首次抄送的范围。
            var snapshot = new WorkflowCcDelivery(instanceId, stepId, delivery.Instance.DefinitionVersionId, node.NodeKey, view);
            (json, hash) = snapshot.Bind(json, hash);
        }
        if (await commandExecutor.ExecuteAsync(
            WorkflowSql.InsertCompletedCcStep,
            WorkflowSqlParameters.Create(
                ("Id", stepId),
                ("InstanceId", instanceId),
                ("ExecutionEpochId", executionEpochId),
                ("TenantScopeKey", tenantScopeKey),
                ("NodeKey", node.NodeKey),
                ("ExecutionSequence", executionSequence),
                ("StartedAtUtc", occurredAtUtc),
                ("CompletedAtUtc", occurredAtUtc),
                ("AssigneeSnapshotJson", json), ("AssigneeSnapshotHash", hash),("ParallelJoinId",trace?.ParallelJoinId),("ParallelBranchKey",trace?.BranchKey)),
            cancellationToken).ConfigureAwait(false) != 1)
            throw new InvalidOperationException("workflow.cc.instance_scope_missing");
        await WorkflowActivationBindingWriter.BindAsync(commandExecutor,instanceId,tenantScopeKey,executionEpochId,stepId,occurredAtUtc,cancellationToken,trace,idGenerator).ConfigureAwait(false);

        if (node.CcContext is { } creation)
        {
            if (creation.Instance.Id != instanceId || creation.Instance.TenantScopeKey != tenantScopeKey)
                throw new InvalidOperationException("workflow.cc.instance_scope_missing");
            await WorkflowHumanActivityCompletionCoordinator.PublishListenersAsync(outbox, creation.Instance, stepId,
                node.NodeKey, creation.Listeners, "created", occurredAtUtc, cancellationToken).ConfigureAwait(false);
        }

        var insertedCount = 0;
        foreach (var recipientUserId in node.RecipientUserIds)
        {
            // 表结构按实例和用户唯一；后续抄送节点只保留执行轨迹，不重复制造知识记录。
            if (!knownRecipients.Add(recipientUserId))
            {
                continue;
            }

            var ccId = idGenerator.NewId();
            if (await commandExecutor.ExecuteAsync(
                WorkflowSql.InsertCc,
                WorkflowSqlParameters.Create(
                    ("Id", ccId),
                    ("InstanceId", instanceId),
                    ("StepId", stepId),
                    ("RecipientUserId", recipientUserId),
                    ("CreatedAtUtc", occurredAtUtc)),
                cancellationToken).ConfigureAwait(false) != 1)
                throw new InvalidOperationException("workflow.cc.insert_failed");
            // 每条抄送事实独立去重。跨租户协作不把业务标题或表单内容带进消息中心。
            await outbox.AddAsync(WorkflowNotificationIntegrationEventTypes.ActivityListenerRequested, 1,
                new WorkflowActivityListenerRequestedIntegrationEvent(instanceId, stepId, node.NodeKey, ccId.ToString("N"),
                    "assigned", "notify.cc", 1, recipientUserId, "workflow", instanceId.ToString("D"), occurredAtUtc),
                IntegrationEventMetadata.Create(instanceId.ToString("D"), "fullnet.workflow"), cancellationToken).ConfigureAwait(false);
            if (node.CcContext is { } assignment)
                await WorkflowHumanActivityCompletionCoordinator.PublishListenersAsync(outbox, assignment.Instance, stepId,
                    node.NodeKey, assignment.Listeners, "assigned", occurredAtUtc, cancellationToken, ccId).ConfigureAwait(false);
            insertedCount++;
        }

        // 收件人按实例去重，完成监听器按实际执行的抄送步骤触发一次。
        if (node.CcContext is { } context)
        {
            await WorkflowHumanActivityCompletionCoordinator.PublishListenersAsync(outbox, context.Instance, stepId,
                node.NodeKey, context.Listeners, "completed", occurredAtUtc, cancellationToken).ConfigureAwait(false);
        }

        await commandExecutor.ExecuteAsync(
            WorkflowSql.InsertExecutionLog,
            WorkflowSqlParameters.Create(
                    ("CorrelationJson", Full.NET.Abstractions.Observability.LogCorrelationContext.Capture().ToJson()),
                ("Id", idGenerator.NewId()),
                ("InstanceId", instanceId),
                ("StepId", stepId),
                ("TransitionKey", "node.notify.cc"),
                ("FromStatusKey", null),
                ("ToStatusKey", "completed"),
                ("IdempotencyKey", null),
                ("Summary", $"recipients:{insertedCount}"),
                ("CreatedAtUtc", occurredAtUtc)),
            cancellationToken).ConfigureAwait(false);
    }
}
