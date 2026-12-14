using Full.NET.Abstractions.Results;

namespace Full.NET.Data.Abstractions;

/// <summary>Legacy 死信的 Host 运维端口；写操作必须由调用方放在所有权门和审计事务内。</summary>
public interface IOutboxDeadLetterStore
{
    /// <summary>有界分页读取死信，不返回载荷。</summary>
    /// <param name="filter">页码、页大小及精确过滤条件；Legacy 死信不按消费者筛选。</param>
    /// <param name="cancellationToken">用于取消分页查询的令牌。</param>
    /// <returns>按死信时间倒序、同时间按消息 ID 排序的当前页及匹配总数。</returns>
    Task<PagedResult<OutboxDeadLetter>> ListAsync(DeadLetterFilter filter, CancellationToken cancellationToken);

    /// <summary>按精确标识读取状态；已处理或已回队时返回空。</summary>
    /// <param name="id">Outbox 消息标识。</param>
    /// <param name="cancellationToken">用于取消单条查询的令牌。</param>
    /// <returns>仍处于死信状态的元数据；记录不存在或状态已改变时返回 <see langword="null"/>。</returns>
    Task<OutboxDeadLetter?> FindAsync(Guid id, CancellationToken cancellationToken);

    /// <summary>条件回队，只重置死信与调度字段，保留载荷和历史尝试次数。</summary>
    /// <param name="id">待回队的 Outbox 消息标识。</param>
    /// <param name="now">设为下次可尝试发布时间的 UTC 时间。</param>
    /// <param name="cancellationToken">用于取消回队命令的令牌。</param>
    /// <returns>成功更新死信记录时返回 <see langword="true"/>；未找到仍处于死信状态的记录时返回 <see langword="false"/>。</returns>
    Task<bool> TryRequeueAsync(Guid id, DateTimeOffset now, CancellationToken cancellationToken);
}

/// <summary>死信分页与精确筛选条件，未指定的可选条件不限制结果。</summary>
/// <param name="Page">从 1 开始的页码。</param>
/// <param name="PageSize">请求的每页最大记录数。</param>
/// <param name="MessageType">精确匹配的稳定事件类型。</param>
/// <param name="SchemaVersion">精确匹配的事件结构版本。</param>
/// <param name="ErrorCode">精确匹配的稳定错误码。</param>
/// <param name="FromUtc">死信失败时间的包含下界，使用 UTC。</param>
/// <param name="ToUtc">死信失败时间的包含上界，使用 UTC。</param>
/// <param name="ConsumerName">仅用于 Kafka 死信的消费者名称；Legacy 查询不使用此条件。</param>
public sealed record DeadLetterFilter(int Page = 1, int PageSize = 20, string? MessageType = null,
    int? SchemaVersion = null, string? ErrorCode = null, DateTimeOffset? FromUtc = null,
    DateTimeOffset? ToUtc = null, string? ConsumerName = null);

/// <summary>Legacy 死信元数据；不把业务载荷暴露给管理列表。</summary>
/// <param name="Id">原 Outbox 消息标识。</param>
/// <param name="MessageType">稳定事件类型。</param>
/// <param name="SchemaVersion">事件结构版本。</param>
/// <param name="TenantId">事件所属租户；Host 级事件为空。</param>
/// <param name="Attempts">持久化的历史尝试次数，回队时保留。</param>
/// <param name="ErrorCode">死信原因码，可以为空。</param>
/// <param name="OccurredAtUtc">原事件发生的 UTC 时间。</param>
/// <param name="FailedAtUtc">记录进入死信状态的 UTC 时间。</param>
public sealed record OutboxDeadLetter(Guid Id, string MessageType, int SchemaVersion, Guid? TenantId,
    int Attempts, string? ErrorCode, DateTimeOffset OccurredAtUtc, DateTimeOffset FailedAtUtc);
