namespace Full.NET.Messaging.Abstractions;

/// <summary>
/// 在回退准备 generation 已持久化后读取数据库 producer fence 位点。
/// 实现必须在活跃回退准备存在且 generation 匹配时才返回值。
/// </summary>
public interface IEventDeliveryProducerFencePositionReader
{
    /// <summary>
    /// 读取指定事件流的数据库 producer fence 位点快照。
    /// </summary>
    /// <param name="eventType">规范化事件类型（如 fullnet.organization.unit.changed）。</param>
    /// <param name="schemaVersion">结构版本正整数。</param>
    /// <param name="rollbackGeneration">回退准备代次；仅当活跃回退准备存在且代次匹配时才返回值。</param>
    /// <param name="cancellationToken">用于取消数据库操作的令牌。</param>
    /// <returns>匹配的 fence 快照；无活跃回退准备或代次不匹配时为 <see langword="null"/>。</returns>
    Task<EventDeliveryProducerFenceSnapshot?> TryReadAsync(
        string eventType,
        int schemaVersion,
        Guid rollbackGeneration,
        CancellationToken cancellationToken = default);

    /// <summary>在相同提交 LSN 下，仅以数据库实际 CDC 记录证明 Connector 已覆盖流内最后变更。</summary>
    /// <param name="eventType">待回退事件流的稳定类型。</param>
    /// <param name="schemaVersion">待回退事件流的结构版本。</param>
    /// <param name="rollbackGeneration">必须仍处于准备状态的回退代次。</param>
    /// <param name="producerFence">数据库侧的生产者冻结边界。</param>
    /// <param name="connector">Connector 已提交的事务内变更位置。</param>
    /// <param name="cancellationToken">用于取消读取 CDC 证据的令牌。</param>
    /// <returns>能用原始 CDC 行确认覆盖时返回 <see langword="true"/>；不支持此比较或证据不足时返回 <see langword="false"/>。</returns>
    Task<bool> IsSameTransactionCoveredAsync(string eventType, int schemaVersion, Guid rollbackGeneration,
        CdcDeliveryPosition producerFence, CdcDeliveryPosition connector, CancellationToken cancellationToken = default);
}

/// <summary>数据库侧 producer fence 快照；不含 Broker/Connector 控制面状态。</summary>
/// <remarks>字段顺序发布后不可调整；新增字段只能追加到末尾，以保持线格式兼容。</remarks>
/// <param name="RollbackGeneration">该 fence 对应的回退准备代次。</param>
/// <param name="ProducerFencePosition">fence 位点坐标；用于与 Connector 位点比较覆盖关系。</param>
/// <param name="LastPublishedEventId">fence 前最后发布的事件 ID；用于幂等表交叉校验，可空。</param>
/// <param name="ObservedAtUtc">快照观测时间（UTC）。</param>
public sealed record EventDeliveryProducerFenceSnapshot(
    Guid RollbackGeneration,
    CdcDeliveryPosition ProducerFencePosition,
    Guid? LastPublishedEventId,
    DateTimeOffset ObservedAtUtc);
