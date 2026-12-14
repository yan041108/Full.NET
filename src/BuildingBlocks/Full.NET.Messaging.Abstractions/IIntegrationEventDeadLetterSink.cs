using System.Text.Json;
using System.Text.Json.Serialization;

namespace Full.NET.Messaging.Abstractions;

/// <summary>接收从真实 Broker DLQ 读取的记录；返回前必须持久化，失败时不得确认来源 Offset。</summary>
public interface IIntegrationEventDeadLetterSink
{
    /// <summary>按 DLQ Topic、Partition、Offset 幂等保存失败消息。</summary>
    /// <param name="capture">来源坐标、失败信息和供受控重放使用的持久快照。</param>
    /// <param name="cancellationToken">用于取消持久化的令牌。</param>
    /// <remarks>只有成功返回后才可确认 DLQ 读取位点；重投同一坐标不能生成第二条死信记录。</remarks>
    Task CaptureAsync(IntegrationEventDeadLetterCapture capture, CancellationToken cancellationToken);
}

/// <summary>持久化 DLQ 元数据及受控信封；不向业务模块泄漏 Kafka SDK 类型。</summary>
/// <param name="Id">死信记录标识，不是原业务事件标识。</param>
/// <param name="ConsumerName">处理原消息的稳定消费者名称。</param>
/// <param name="DlqTopic">实际读取的死信主题。</param>
/// <param name="DlqPartition">该主题的分区。</param>
/// <param name="DlqOffset">死信在该分区的偏移；与主题和分区组成去重键。</param>
/// <param name="SourceTopic">原业务消息主题。</param>
/// <param name="SourcePartition">原业务消息分区。</param>
/// <param name="SourceOffset">原业务消息在其分区的偏移。</param>
/// <param name="MessageId">解析出的原事件标识；无法恢复时为空。</param>
/// <param name="MessageType">解析出的事件类型；无法恢复时为空。</param>
/// <param name="SchemaVersion">解析出的事件版本；无法恢复时为空。</param>
/// <param name="TenantId">原消息租户；宿主事件或无法解析时为空。</param>
/// <param name="Attempts">记录的投递尝试次数。</param>
/// <param name="ErrorCode">描述失败类别的稳定机器码。</param>
/// <param name="FirstFailedAtUtc">首次失败时间，使用 UTC。</param>
/// <param name="LastFailedAtUtc">最近失败时间，使用 UTC。</param>
/// <param name="CanReplay">记录是否含可用于重放的信封，不代替操作时的授权和状态校验。</param>
/// <param name="SnapshotJson">受控持久快照，不应返回到普通管理列表。</param>
public sealed record IntegrationEventDeadLetterCapture(Guid Id, string ConsumerName, string DlqTopic,
    int DlqPartition, long DlqOffset, string SourceTopic, int SourcePartition, long SourceOffset,
    Guid? MessageId, string? MessageType, int? SchemaVersion, Guid? TenantId, int Attempts,
    string ErrorCode, DateTimeOffset FirstFailedAtUtc, DateTimeOffset LastFailedAtUtc,
    bool CanReplay, string SnapshotJson);

/// <summary>保留完整合法信封供重放；损坏记录只保留原始位置和有界原始消息。</summary>
/// <param name="Key">原始消息键；没有键时为空。</param>
/// <param name="RawPayload">可保留的有界原始载荷；没有时为空。</param>
/// <param name="Headers">允许持久化的原始消息头。</param>
/// <param name="Envelope">可解码时保存的业务信封；是否允许重放仍以死信记录的状态为准。</param>
public sealed record DeadLetterMessageSnapshot(string? Key, byte[]? RawPayload,
    IReadOnlyList<DeadLetterMessageHeader> Headers, DeadLetterReplayEnvelope? Envelope)
{
    /// <summary>以静态 JSON 闭包保存快照，避免依赖生产 Outbox 保留期。</summary>
    public string ToJson() => JsonSerializer.Serialize(this, DeadLetterSnapshotJsonContext.Default.DeadLetterMessageSnapshot);

    /// <summary>只按已登记类型读取持久快照。</summary>
    /// <param name="json">已持久化的快照文本。</param>
    /// <returns>反序列化后的快照；不重新校验快照内的业务信封。</returns>
    /// <exception cref="JsonException">文本不是符合契约的 JSON。</exception>
    /// <exception cref="InvalidOperationException">快照反序列化为空。</exception>
    public static DeadLetterMessageSnapshot FromJson(string json) =>
        JsonSerializer.Deserialize(json, DeadLetterSnapshotJsonContext.Default.DeadLetterMessageSnapshot)
        ?? throw new InvalidOperationException("messaging.dead_letter.snapshot_invalid");
}

/// <summary>白名单事件头的原始值，用于损坏消息定位；不收集任意外来 Header。</summary>
/// <param name="Key">白名单内的消息头名称。</param>
/// <param name="Value">原始消息头字节；没有值时为空。</param>
public sealed record DeadLetterMessageHeader(string Key, byte[]? Value);

/// <summary>用于恢复原业务信封的快照，保留原消息标识和租户边界。</summary>
/// <param name="EventId">重放时必须保留的原事件标识。</param>
/// <param name="MessageType">原事件的稳定类型名。</param>
/// <param name="SchemaVersion">原载荷的结构版本。</param>
/// <param name="ContentType">原载荷的格式标识。</param>
/// <param name="TenantId">原事件租户；宿主级事件为空。</param>
/// <param name="PartitionKey">原事件的分区键。</param>
/// <param name="CorrelationId">原事件的关联标识。</param>
/// <param name="CausationId">原事件的直接因果标识。</param>
/// <param name="TraceParent">原事件的追踪上下文。</param>
/// <param name="Producer">原事件的稳定生产者标识。</param>
/// <param name="OccurredAtUtc">原事件发生时间，不使用重放时间替换。</param>
/// <param name="Payload">原始序列化数组；重建信封后不得修改。</param>
public sealed record DeadLetterReplayEnvelope(Guid EventId, string MessageType, int SchemaVersion,
    string ContentType, Guid? TenantId, string PartitionKey, string? CorrelationId, Guid? CausationId,
    string? TraceParent, string Producer, DateTimeOffset OccurredAtUtc, byte[] Payload)
{
    /// <summary>重建信封时重新执行契约校验。</summary>
    /// <returns>共享此快照载荷数组的已校验信封。</returns>
    /// <exception cref="ArgumentException">原载荷为空或格式元数据不符合当前信封契约。</exception>
    public IntegrationEventEnvelope ToEnvelope() => IntegrationEventEnvelope.Create(EventId, MessageType,
        SchemaVersion, ContentType, TenantId, PartitionKey, CorrelationId, CausationId, TraceParent,
        Producer, OccurredAtUtc, Payload);

    /// <summary>从已校验信封创建独立快照。</summary>
    /// <param name="value">待保存的原始信封。</param>
    /// <returns>拥有独立载荷副本的重放快照。</returns>
    public static DeadLetterReplayEnvelope FromEnvelope(IntegrationEventEnvelope value) => new(value.EventId,
        value.MessageType, value.SchemaVersion, value.ContentType, value.TenantId, value.PartitionKey,
        value.CorrelationId, value.CausationId, value.TraceParent, value.Producer, value.OccurredAtUtc,
        value.Payload.ToArray());
}

/// <summary>DLQ 快照源生成闭包，原始字节仅在持久化边界使用。</summary>
[JsonSourceGenerationOptions(DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull)]
[JsonSerializable(typeof(DeadLetterMessageSnapshot))]
internal partial class DeadLetterSnapshotJsonContext : JsonSerializerContext;
