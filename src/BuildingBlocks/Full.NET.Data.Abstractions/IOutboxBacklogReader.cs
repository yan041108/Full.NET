namespace Full.NET.Data.Abstractions;

/// <summary>
/// 提供不改变租约和消息状态的 Outbox 积压只读快照。
/// </summary>
public interface IOutboxBacklogReader
{
    /// <summary>以一次分组查询读取活动 Legacy 流；最多返回上限加一行，调用方必须显式处理截断。</summary>
    /// <param name="maximumStreams">允许展示的流数，范围 1～1000；多出的一行用于识别不完整结果。</param>
    /// <param name="cancellationToken">取消令牌。</param>
    /// <returns>按事件类型与版本稳定排序的只读聚合；不修改租约或消息状态。</returns>
    Task<IReadOnlyList<OutboxStreamBacklogSnapshot>> ReadStreamBacklogsAsync(int maximumStreams, CancellationToken cancellationToken);
    /// <summary>
    /// 读取当前全部未处理且未死信消息的积压快照。
    /// </summary>
    /// <param name="cancellationToken">用于取消数据库操作的令牌。</param>
    /// <returns>待处理、到期重试、活动租约和死信分类快照；空分类的时间为空。</returns>
    Task<OutboxBacklogSnapshot> ReadBacklogAsync(
        CancellationToken cancellationToken);

    /// <summary>
    /// 读取指定事件流 (MessageType, SchemaVersion) 的积压快照，用于切流门禁等精确场景。
    /// 仅统计该事件流范围内 ProcessedAtUtc 为空的消息。
    /// </summary>
    /// <param name="eventType">规范化事件类型（如 fullnet.organization.unit.changed）。</param>
    /// <param name="schemaVersion">结构版本正整数。</param>
    /// <param name="cancellationToken">用于取消数据库操作的令牌。</param>
    /// <returns>目标流范围内的待处理、到期重试、活动租约和死信分类快照。</returns>
    Task<OutboxBacklogSnapshot> ReadStreamBacklogAsync(
        string eventType,
        int schemaVersion,
        CancellationToken cancellationToken);

    /// <summary>
    /// 按发生时间和事件 ID 读取旧 Outbox 中指定流的末尾边界，用于所有权切换，不把它视为数据库提交顺序。
    /// </summary>
    /// <param name="eventType">规范化事件类型（如 fullnet.organization.unit.changed）。</param>
    /// <param name="schemaVersion">结构版本正整数。</param>
    /// <param name="cancellationToken">用于取消数据库操作的令牌。</param>
    /// <returns>按发生时间倒序、同时间按 ID 倒序取首条的事件边界；空流时返回 <see langword="null"/>。</returns>
    Task<OutboxStreamCutoffSnapshot?> ReadLastStreamEventAsync(
        string eventType,
        int schemaVersion,
        CancellationToken cancellationToken);

    /// <summary>
    /// 按消息类型集合和结构版本读取仍会阻断旧 Handler 退役的消息快照。
    /// </summary>
    /// <param name="messageTypes">同一 Handler 当前声明的 canonical 与 legacy 消息类型。</param>
    /// <param name="schemaVersion">准备退役的正整数结构版本。</param>
    /// <param name="cancellationToken">用于取消数据库操作的令牌。</param>
    /// <returns>未处理的待消费、死信数量与其中最老消息的发生时间。</returns>
    Task<OutboxVersionRetirementSnapshot> ReadVersionRetirementAsync(
        IReadOnlyCollection<string> messageTypes,
        int schemaVersion,
        CancellationToken cancellationToken);
}

/// <summary>同一事件类型和版本的 Legacy 聚合，不把未登记目录的流混同为没有积压。</summary>
/// <param name="EventType">Legacy 消息的事件类型。</param>
/// <param name="SchemaVersion">消息版本。</param>
/// <param name="Backlog">该流的实际聚合快照。</param>
public sealed record OutboxStreamBacklogSnapshot(string EventType, int SchemaVersion, OutboxBacklogSnapshot Backlog);

/// <summary>
/// 表示某一采样时刻的 Outbox 未处理消息积压。
/// </summary>
/// <param name="PendingCount">尚未处理且未进入死信终态的消息总数。</param>
/// <param name="OldestOccurredAtUtc">最老待处理消息的 UTC 发生时间；空队列时为空。</param>
public sealed record OutboxBacklogSnapshot(
    long PendingCount,
    DateTimeOffset? OldestOccurredAtUtc)
{
    /// <summary>已到重试时间且当前没有活动租约的消息数量。</summary>
    public long DueRetryCount { get; init; }

    /// <summary>租约仍未到期的未处理消息数量。</summary>
    public long ActiveLeaseCount { get; init; }

    /// <summary>尚未处理且已进入死信终态的消息数量。</summary>
    public long DeadLetterCount { get; init; }

    /// <summary>最早死信终态时间；没有死信时为空。</summary>
    public DateTimeOffset? OldestDeadLetteredAtUtc { get; init; }
}

/// <summary>
/// 表示某个 Handler 版本仍未排空的只读证据。
/// </summary>
/// <param name="PendingCount">尚未处理且未进入死信终态的目标消息数量。</param>
/// <param name="DeadLetterCount">尚未处理且已进入死信终态的目标消息数量。</param>
/// <param name="OldestUnprocessedOccurredAtUtc">全部未处理目标消息中最老的 UTC 发生时间。</param>
public sealed record OutboxVersionRetirementSnapshot(
    long PendingCount,
    long DeadLetterCount,
    DateTimeOffset? OldestUnprocessedOccurredAtUtc);

/// <summary>旧 Outbox 中某一事件流按发生时间和 ID 选出的末尾边界。</summary>
/// <param name="EventId">边界事件的标识，用于区分发生时间相同的消息。</param>
/// <param name="OccurredAtUtc">边界事件的 UTC 发生时间，不代表 CDC 日志位点。</param>
public sealed record OutboxStreamCutoffSnapshot(
    Guid EventId,
    DateTimeOffset OccurredAtUtc);
