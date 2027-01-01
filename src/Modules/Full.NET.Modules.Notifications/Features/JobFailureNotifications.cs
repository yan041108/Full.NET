using System.Text.Json;
using Full.NET.Abstractions.Messaging;
using Full.NET.Abstractions.Tenancy;
using Full.NET.Data.Abstractions;
using Full.NET.Messaging.Abstractions;
using Full.NET.Modules.Notifications.Contracts;
using Full.NET.Modules.Notifications.Features.CreateNotificationIntents;
using MemoryPack;

namespace Full.NET.Modules.Notifications.Features;

/// <summary>一条请求只指向一个受信 Host 用户和渠道，避免单个地址失败阻断其他投递。</summary>
[MemoryPackable]
internal partial record JobFailureRequested(Guid ExecutionId, Guid RecipientUserId, string Channel);

/// <summary>在作业终态事务中冻结告警路由。部署配置决定收件人，任务表单不能指定外部地址。</summary>
internal sealed class JobFailurePublisher(IOutboxWriter writer, JobFailureRoute route) : IJobFailureNotificationPublisher
{
    internal const string EventType = "fullnet.notifications.job.failure_requested";

    public async Task EnqueueAsync(Guid executionId, CancellationToken cancellationToken)
    {
        foreach (var id in route.Recipients)
        foreach (var channel in route.Channels)
        {
            await writer.AddAsync(EventType, 1, new JobFailureRequested(executionId, id, channel),
                IntegrationEventMetadata.Create(executionId.ToString("D"), "fullnet.notifications"),
                cancellationToken).ConfigureAwait(false);
        }
    }
}

/// <summary>只接收显式配置的用户 ID。默认关闭，禁止使用隐式管理员或实际地址兜底。</summary>
internal sealed record JobFailureRoute(Guid[] Recipients, string[] Channels);

/// <summary>复用通知平台的模板、偏好、配额及投递队列，拒绝租户消息和未知渠道。</summary>
internal sealed class JobFailureHandler(IIntegrationEventSerializer serializer, NotificationIntentService intents,
    ICurrentTenant currentTenant) : IIntegrationEventHandler
{
    public string EventType => JobFailurePublisher.EventType;
    public int SchemaVersion => 1;
    public IntegrationEventIdempotencyStrategy IdempotencyStrategy => IntegrationEventIdempotencyStrategy.MessageIdDeduplication;

    public Task HandleAsync(ReadOnlyMemory<byte> payload, CancellationToken cancellationToken) =>
        throw new InvalidOperationException("notifications.job_failure_context_required");

    public async Task HandleAsync(IntegrationEventContext context, ReadOnlyMemory<byte> payload, CancellationToken cancellationToken)
    {
        // 两种分发器均按可信信封恢复 Host。消费者只校验当前作用域，不能自行从企业提升为 Host。
        if (!currentTenant.IsHost || currentTenant.Id is not null || context is null || context.TenantId is not null ||
            context.MessageId == Guid.Empty || context.MessageType != EventType || context.SchemaVersion != SchemaVersion)
            throw new InvalidOperationException("notifications.job_failure_context_required");
        var message = serializer.Deserialize<JobFailureRequested>(payload);
        if (message is null || message.ExecutionId == Guid.Empty || message.RecipientUserId == Guid.Empty ||
            message.Channel is not ("inbox" or "email"))
            throw new InvalidOperationException("notifications.job_failure_invalid");

        using var parameters = JsonDocument.Parse($$"""{"executionId":"{{message.ExecutionId:D}}"}""");
        var request = new CreateNotificationIntentRequest("jobs", "jobs.execution_failed",
            $"jobs.execution_failed.{message.Channel}",
            [new NotificationRecipientInput("user", message.RecipientUserId.ToString("N"))], parameters.RootElement,
            $"jobs-{context.MessageId:N}",
            DeepLink: message.Channel == "inbox" ? new NotificationDeepLink("job_execution", message.ExecutionId) : null);
        var result = await intents.CreateForTrustedEventAsync(NotificationInboxScope.FromTrustedTenantId(null),
            message.RecipientUserId, request, cancellationToken, expectedChannel: message.Channel).ConfigureAwait(false);
        if (!result.IsSuccess) throw new InvalidOperationException(result.Error!.Code);
    }
}
