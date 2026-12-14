namespace Full.NET.Messaging.Abstractions;

/// <summary>回退控制面日志；资源快照和动作意图必须先于外部调用持久化。</summary>
public interface IEventDeliveryRollbackJournal
{
    /// <summary>读取不可跨代次复用的控制面记录。</summary>
    /// <param name="generation">回退代次的唯一标识。</param>
    /// <param name="cancellationToken">用于取消查询的令牌。</param>
    /// <returns>指定代次的记录；不存在时返回 <see langword="null"/>。</returns>
    Task<EventDeliveryRollbackOperation?> FindAsync(Guid generation, CancellationToken cancellationToken = default);

    /// <summary>仅返回所有权行直接关联且生产者 fence 已清除的当前终态；不依赖时钟排序。</summary>
    /// <param name="eventType">待查询的稳定事件类型。</param>
    /// <param name="schemaVersion">待查询的事件结构版本。</param>
    /// <param name="cancellationToken">用于取消查询的令牌。</param>
    /// <returns>当前所有权关联的终态记录；条件不足时返回 <see langword="null"/>。</returns>
    Task<EventDeliveryRollbackOperation?> FindCurrentTerminalAsync(string eventType, int schemaVersion, CancellationToken cancellationToken = default);

    /// <summary>仅在准备态绑定一次资源快照；已有快照不可覆盖。</summary>
    /// <param name="generation">准备中的回退代次。</param>
    /// <param name="resourcesJson">已确定的外部资源快照，供恢复时重新核对同一批资源。</param>
    /// <param name="cancellationToken">用于取消条件写入的令牌。</param>
    /// <returns>首次绑定成功时返回 <see langword="true"/>；条件不再成立时返回 <see langword="false"/>。</returns>
    /// <exception cref="ArgumentException">快照为空或仅含空白。</exception>
    Task<bool> BindResourcesAsync(Guid generation, string resourcesJson, CancellationToken cancellationToken = default);

    /// <summary>按预期状态迁移，调用方必须持有控制面会话锁。</summary>
    /// <param name="generation">要推进的回退代次。</param>
    /// <param name="expected">调用方已验证的原状态。</param>
    /// <param name="next">按控制面状态机允许进入的下一状态。</param>
    /// <param name="cancellationToken">用于取消条件更新的令牌。</param>
    /// <returns>预期状态匹配且更新一行时返回 <see langword="true"/>。</returns>
    /// <remarks>此操作只比较原状态，不替调用方验证迁移是否合法。暂停意图一旦记录，后续更新不能清除。</remarks>
    Task<bool> TransitionAsync(Guid generation, EventDeliveryRollbackPhase expected,
        EventDeliveryRollbackPhase next, CancellationToken cancellationToken = default);
}

/// <summary>回退动作的持久状态，数值写入回退日志；未知外部结果保留原意图，恢复时重新观察。</summary>
public enum EventDeliveryRollbackPhase
{
    /// <summary>生产者已冻结，尚未调用外部暂停。</summary>
    Prepared = 0,
    /// <summary>已持久化暂停意图，外部结果可能未知。</summary>
    PauseRequested = 1,
    /// <summary>已确认停止，可进行排空和最终回退。</summary>
    Paused = 2,
    /// <summary>正在恢复原 CDC 链路，禁止最终切换所有者。</summary>
    Recovering = 3,
    /// <summary>已确认原链路运行并解除生产者保护。</summary>
    Recovered = 4,
    /// <summary>已原子提交 Legacy 所有者，禁止恢复原 Connector。</summary>
    Completed = 5,
}

/// <summary>Host 级回退记录，资源快照仅供控制面使用，不向普通查询泄露。</summary>
/// <param name="Id">回退代次标识。</param>
/// <param name="EventType">稳定事件类型。</param>
/// <param name="SchemaVersion">回退所针对的事件结构版本。</param>
/// <param name="Phase">持久化的当前状态。</param>
/// <param name="ResourcesJson">已绑定的控制面资源快照；未绑定时为空。</param>
/// <param name="CreatedAtUtc">记录创建时间，使用 UTC。</param>
/// <param name="UpdatedAtUtc">最近一次更新的 UTC 时间，不用于确定当前所有权。</param>
/// <param name="HasPauseIntent">是否曾持久化暂停意图，不表示外部已经暂停。</param>
/// <param name="OperatorUserId">发起回退的操作员标识；未记录时为空。</param>
/// <param name="Reason">记录的回退原因；未记录时为空。</param>
public sealed record EventDeliveryRollbackOperation(Guid Id, string EventType, int SchemaVersion,
    EventDeliveryRollbackPhase Phase, string? ResourcesJson, DateTimeOffset CreatedAtUtc, DateTimeOffset UpdatedAtUtc,
    bool HasPauseIntent = false, Guid? OperatorUserId = null, string? Reason = null);

/// <summary>API 各实例共用的控制面互斥资源；锁不承载数据库事务。</summary>
public static class EventDeliveryControlResources
{
    /// <summary>串行化切流、回退与故障恢复，避免外部动作互相覆盖。</summary>
    public const string SessionLock = "messaging.delivery_control";
}
