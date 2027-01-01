using System.Text.Json;
using Full.NET.Modules.Notifications.Contracts;
using Full.NET.Modules.Notifications.Features.CreateNotificationIntents;
using Full.NET.Abstractions.Tenancy;

namespace Full.NET.Modules.Notifications.Features.ProjectWorkflowNotifications;

/// <summary>在可信事件作用域内调用既有通知 Intent 管道。</summary>
/// <param name="templateProvisioner">工作流内建模板幂等补齐服务。</param>
/// <param name="producerSceneProvisioner">工作流内建 Producer/Scene 目录声明幂等补齐服务。</param>
/// <param name="intentService">通知意图受理服务。</param>
/// <param name="tenantWriter">后台可信事件的租户作用域写入器。</param>
internal sealed class WorkflowNotificationProjectionService(
    WorkflowNotificationTemplateProvisioner templateProvisioner,
    WorkflowNotificationProducerSceneProvisioner producerSceneProvisioner,
    NotificationIntentService intentService,
    ICurrentTenantContextWriter tenantWriter)
{
    /// <summary>投影 Workflow 提醒；业务失败转为消息处理失败以进入 Outbox 重试或死信。</summary>
    /// <param name="tenantId">Envelope 中的可信租户标识；为空表示 Host。</param>
    /// <param name="actorUserId">作为通知创建主体的受信 Workflow 用户。</param>
    /// <param name="request">已闭合映射的通知意图。</param>
    /// <param name="cancellationToken">消息租约取消令牌。</param>
    /// <param name="workflowChannel">节点显式选择的额外渠道，未指定时遵循场景策略。</param>
    public async Task ProjectAsync(
        Guid? tenantId,
        Guid actorUserId,
        CreateNotificationIntentRequest request,
        CancellationToken cancellationToken, string? workflowChannel = null)
    {
        // 旧轮询投递器从 Host 调用；目录 Port 必须在可信 Envelope 租户内执行，不能依赖 HTTP 上下文。
        using var tenantScope = new WorkflowNotificationTenantScope(tenantWriter, tenantId);
        var scope = NotificationInboxScope.FromTrustedTenantId(tenantId);
        // 首次受理先独立发布模板，再固定版本；历史重放只核对已受理快照。
        var result = await intentService.CreateForTrustedEventAsync(
            scope,
            actorUserId,
            request,
            cancellationToken,
            async token =>
            {
                await templateProvisioner.EnsurePublishedAsync(scope, request.TemplateKey, token).ConfigureAwait(false);
                await producerSceneProvisioner.EnsureAsync(scope, request.SceneKey, token).ConfigureAwait(false);
            }, expectedChannel: "inbox", workflowChannel: workflowChannel).ConfigureAwait(false);
        if (!result.IsSuccess)
        {
            throw new InvalidOperationException(result.Error!.Code);
        }

        // 每个渠道独立受理和去重。单个渠道失败不阻止其余渠道，失败交给既有可靠重试。
        if (result.Value!.Intent.StatusKey == "revoked") return;
        using var snapshot = JsonDocument.Parse(result.Value.Intent.RouteSnapshotJson);
        if (snapshot.RootElement.ValueKind != JsonValueKind.Object ||
            !snapshot.RootElement.TryGetProperty("workflowChannels", out var channels)) return;
        string? failure = null;
        foreach (var item in channels.EnumerateArray())
        {
            var channel = item.GetString();
            if (channel is not ("email" or "sms" or "dingtalk" or "wecom" or "wechat_miniprogram"))
                throw new InvalidOperationException(NotificationsErrorCodes.IntentChannelUnsupported);
            var delivery = await intentService.CreateForTrustedEventAsync(scope, actorUserId, request with
            {
                TemplateKey = $"{request.SceneKey}.{channel}",
                IdempotencyKey = $"{request.IdempotencyKey}-{channel}",
                DeepLink = null
            }, cancellationToken, expectedChannel: channel).ConfigureAwait(false);
            if (!delivery.IsSuccess) failure ??= delivery.Error!.Code;
        }
        if (failure is not null) throw new InvalidOperationException(failure);
    }
}
