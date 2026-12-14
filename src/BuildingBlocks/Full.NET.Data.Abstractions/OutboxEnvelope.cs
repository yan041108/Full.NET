namespace Full.NET.Data.Abstractions;

/// <summary>
/// Outbox 消息的不可变持久化信封：承载事件载荷、路由元数据与租约状态，
/// 是 <see cref="IOutboxStore"/> 与 Relay Worker 之间的传输契约。
/// </summary>
/// <remarks>
/// <para>
/// Legacy 路径在业务事务内写入消息，Relay 领取并发布后标记处理成功；
/// 成功终态记录由 <see cref="IOutboxRetentionStore"/> 在保留期后批量清理。
/// </para>
/// <para>
/// 并发安全：LockId 是单次领取的所有权凭证。任何 MarkProcessed / MarkFailed /
/// MarkDeadLetter 操作必须携带领取时返回的 LockId，实现层通过 WHERE LockId = @LockId
/// 条件原子更新；不匹配时抛出 <see cref="OutboxConcurrencyException"/>，
/// 表示调用方已不能再推进该记录的状态，不应继续使用原句柄。
/// </para>
/// </remarks>
/// <param name="Id">事件的稳定消息标识；沿用原标识发布，供消费端幂等判断。</param>
/// <param name="LockId">当前领取批次的所有权凭证，同批消息共享该值以便批量续租。</param>
/// <param name="MessageType">稳定事件类型名，与结构版本共同决定路由。</param>
/// <param name="SchemaVersion">事件结构版本，从 1 开始，与事件类型共同标识载荷契约。</param>
/// <param name="ContentType">序列化器写入的载荷格式标识，消费前必须匹配受支持的格式。</param>
/// <param name="TenantId">事件所属租户；没有租户时为 <see langword="null"/>。</param>
/// <param name="TraceId">写入时已有的追踪标识；没有活动追踪时为空。</param>
/// <param name="Payload">原始序列化字节；数组可变，消费方应按只读数据处理。</param>
/// <param name="Attempts">已记录的发布尝试次数，用于重试和死信决策。</param>
/// <param name="OccurredAtUtc">写入方记录的事件发生时间，不代表事务提交时间。</param>
public sealed record OutboxEnvelope(
    Guid Id,
    Guid LockId,
    string MessageType,
    int SchemaVersion,
    string ContentType,
    Guid? TenantId,
    string? TraceId,
    byte[] Payload,
    int Attempts,
    DateTimeOffset OccurredAtUtc);
