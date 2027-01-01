using Full.NET.Abstractions.Messaging;
using Full.NET.Data.Abstractions;
using Full.NET.Messaging.Abstractions;
using Microsoft.Extensions.Options;

namespace Full.NET.Data.Dapper.Outbox;

/// <summary>
/// 按事件流的有效交付所有权（LegacyPolling / ShadowCdc / CdcKafka）
/// 选择写入 fn_outbox_message 或 fn_messaging_outbox_event。
/// </summary>
/// <remarks>
/// 为什么业务模块不直接决定写哪张表：
/// 切流决策由 Messaging 模块集中管理（Topic 目录 + 持久化切流记录），
/// 业务代码只认识 IOutboxWriter 接口；路由切换不会引起业务模块重编译或重部署。
/// Legacy 与 Append-only 表在同一事务内保持互斥：一次业务调用只能命中其中一张，
/// 避免重复投递、顺序错乱和在 rollback 下两表都产生脏行。
/// 
/// 为什么不按 MessagingOutboxOptions.Mode 全局切换：
/// 同一 Worker 需要同时承载已切流事件（CdcKafka）与未切流事件（LegacyPolling），
/// 混合模式下全局二选一会导致至少一侧永远写不出去。
/// 配置保留一版，标记 obsolete 供配置迁移脚本参考。
/// </remarks>
internal sealed class DapperRoutedOutboxWriter(
    DapperOutboxWriter legacyWriter,
    DapperAppendOnlyOutboxWriter appendOnlyWriter,
    IEffectiveEventDeliveryOwnerResolver ownerResolver,
    IEventStreamOwnershipGate ownershipGate,
    DapperShadowCaptureWriter shadowCapture,
    IOptions<DatabaseOptions> database) : IOutboxWriter
{
    // 持久化所有权和目录解析结果均须允许传统写入，禁止未登记流借助目录默认值或影子开关绕过限制。
    private EventDeliveryOwner ResolveOwner(string eventType, int schemaVersion, EventDeliveryOwner? lockedOwner)
    {
        var owner = ownerResolver.ResolveDeliveryOwner(eventType, schemaVersion, lockedOwner);
        if (database.Value.Provider is DatabaseProvider.TiDb or DatabaseProvider.OceanBase
            && (lockedOwner is not (null or EventDeliveryOwner.LegacyPolling)
                || owner != EventDeliveryOwner.LegacyPolling || shadowCapture.Matches(eventType, schemaVersion)))
            throw new NotSupportedException("TiDB 与 OceanBase 仅支持传统 Outbox 写入，禁止影子采集和 CDC 路由。");
        return owner;
    }

    /// <summary>
    /// 无 metadata overload：LegacyPolling/ShadowCdc 直接写 legacy 表；
    /// CdcKafka 失败关闭——已切流的流必须显式携带 PartitionKey 与 Producer。
    /// </summary>
    public async Task AddAsync<
        [System.Diagnostics.CodeAnalysis.DynamicallyAccessedMembers(
            System.Diagnostics.CodeAnalysis.DynamicallyAccessedMemberTypes.All)] TEvent>(
        string eventType,
        int schemaVersion,
        TEvent payload,
        CancellationToken cancellationToken = default)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(eventType);
        ArgumentNullException.ThrowIfNull(payload);

        var lockedOwner = await ownershipGate.AcquireProducerAsync(
            eventType,
            schemaVersion,
            cancellationToken).ConfigureAwait(false);
        // 锁持有至事务结束；直接解析锁内快照，仍保留目录的切流约束与未登记流默认值。
        var owner = ResolveOwner(eventType, schemaVersion, lockedOwner);

        switch (owner)
        {
            case EventDeliveryOwner.LegacyPolling:
            case EventDeliveryOwner.ShadowCdc:
                // 缺少真实 metadata 时不能构造影子信封；记录缺口阻断本代证明，Legacy 仍照常写入。
                await legacyWriter
                    .AddAsync(eventType, schemaVersion, payload, cancellationToken)
                    .ConfigureAwait(false);
                await shadowCapture.RecordMissingMetadataAsync(eventType, schemaVersion, cancellationToken).ConfigureAwait(false);
                return;
            case EventDeliveryOwner.CdcKafka:
                throw new InvalidOperationException(
                    $"Event stream ('{eventType}', schema {schemaVersion}) is owned " +
                    $"by {nameof(EventDeliveryOwner.CdcKafka)} but called with the " +
                    $"non-metadata overload. IntegrationEventMetadata (PartitionKey, " +
                    $"Producer, trace context) is required for append-only outbox " +
                    $"and CDC relay. Reason: " +
                    IntegrationEventFailureCodes.OutboxEventMetadataMissing);
            default:
                throw new InvalidOperationException(
                    $"Unknown event delivery owner '{owner}' for stream " +
                    $"('{eventType}', schema {schemaVersion}).");
        }
    }

    /// <summary>
    /// 带 metadata overload：LegacyPolling/ShadowCdc 写 Legacy，受控采集启用时复用真实信封写独立影子源；
    /// CdcKafka 写 append-only 表。业务模块始终只需调用本重载即可同时满足
    /// 切流前后两种模式，无需分支判断。
    /// </summary>
    public async Task AddAsync<
        [System.Diagnostics.CodeAnalysis.DynamicallyAccessedMembers(
            System.Diagnostics.CodeAnalysis.DynamicallyAccessedMemberTypes.All)] TEvent>(
        string eventType,
        int schemaVersion,
        TEvent payload,
        IntegrationEventMetadata metadata,
        CancellationToken cancellationToken = default)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(eventType);
        ArgumentNullException.ThrowIfNull(payload);
        ArgumentNullException.ThrowIfNull(metadata);

        var lockedOwner = await ownershipGate.AcquireProducerAsync(
            eventType,
            schemaVersion,
            cancellationToken).ConfigureAwait(false);
        var owner = ResolveOwner(eventType, schemaVersion, lockedOwner);

        switch (owner)
        {
            case EventDeliveryOwner.LegacyPolling:
            case EventDeliveryOwner.ShadowCdc:
                if (!shadowCapture.Matches(eventType, schemaVersion))
                {
                    await legacyWriter.AddAsync(eventType, schemaVersion, payload, cancellationToken).ConfigureAwait(false);
                    return;
                }
                var message = legacyWriter.CreateSnapshot(eventType, schemaVersion, payload);
                await legacyWriter.InsertSnapshotAsync(message, cancellationToken).ConfigureAwait(false);
                await shadowCapture.CaptureAsync(message, metadata, cancellationToken).ConfigureAwait(false);
                return;
            case EventDeliveryOwner.CdcKafka:
                await appendOnlyWriter
                    .AddAsync(
                        eventType,
                        schemaVersion,
                        payload,
                        metadata,
                        cancellationToken)
                    .ConfigureAwait(false);
                return;
            default:
                throw new InvalidOperationException(
                    $"Unknown event delivery owner '{owner}' for stream " +
                    $"('{eventType}', schema {schemaVersion}).");
        }
    }
}
