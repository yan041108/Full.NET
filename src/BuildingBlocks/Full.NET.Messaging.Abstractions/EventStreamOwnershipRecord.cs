namespace Full.NET.Messaging.Abstractions;

/// <summary>
/// 事件流交付所有权的持久化记录；用于切流、回退边界与有效所有权解析。
/// </summary>
/// <param name="MessageType">稳定事件类型名，与版本共同标识事件流。</param>
/// <param name="SchemaVersion">事件流的结构版本，从 1 开始。</param>
/// <param name="TopicCode">订阅目录登记的逻辑 Topic 代码，不是物理 Kafka 主题名。</param>
/// <param name="CurrentOwner">当前生效的交付所有者，决定生产和消费路径。</param>
/// <param name="PreviousOwner">变更前的交付所有者，用于回退和审计。</param>
/// <param name="CutoffEventId">切流记录关联的边界事件标识，不单独证明日志位置已被覆盖。</param>
/// <param name="CutoffOccurredAtUtc">切流边界的 UTC 时间，不替代 CDC 源坐标。</param>
/// <param name="CdcSourcePositionJson">切流记录保存的 CDC 源位点；未记录时为空。</param>
/// <param name="OperatorUserId">记录的操作员标识；没有操作员时为空。</param>
/// <param name="Reason">供运维审计使用的变更原因。</param>
/// <param name="RollbackBoundaryEventId">记录的回退边界事件标识；没有回退边界时为空。</param>
/// <param name="RollbackOccurredAtUtc">最近一次回退时间，使用 UTC；未回退时为空。</param>
/// <param name="CreatedAtUtc">记录首次创建的 UTC 时间。</param>
/// <param name="UpdatedAtUtc">记录最近更新的 UTC 时间。</param>
public sealed record EventStreamOwnershipRecord(
    string MessageType,
    int SchemaVersion,
    string TopicCode,
    EventDeliveryOwner CurrentOwner,
    EventDeliveryOwner PreviousOwner,
    Guid CutoffEventId,
    DateTimeOffset CutoffOccurredAtUtc,
    string? CdcSourcePositionJson,
    Guid? OperatorUserId,
    string Reason,
    Guid? RollbackBoundaryEventId,
    DateTimeOffset? RollbackOccurredAtUtc,
    DateTimeOffset CreatedAtUtc,
    DateTimeOffset UpdatedAtUtc)
{
    /// <summary>进入 CDC 时冻结的 Kafka 资源身份；缺失时禁止自动回退，不与源日志坐标混存。</summary>
    public string? CdcKafkaBindingJson { get; init; }
}
