using Full.NET.Messaging.Abstractions;

namespace Full.NET.Data.Abstractions;

/// <summary>
/// 消费侧 Inbox 幂等存储；所有写入必须在调用方已打开的本地命令事务内执行。
/// </summary>
public interface IIntegrationEventInbox
{
    /// <summary>
    /// 一次只读查询预检最多 100 条消息；该结果不是锁、租约或事务 Claim。
    /// </summary>
    /// <param name="consumerName">当前消费者的稳定名称（通常是服务名 + 订阅组）。</param>
    /// <param name="messages">待预检的消息指纹集合，数量不超过 100，消息标识不能重复。</param>
    /// <param name="cancellationToken">用于取消只读查询的令牌。</param>
    /// <returns>与输入顺序一一对应的预检结果列表。</returns>
    Task<IReadOnlyList<InboxPrecheckResult>> PrecheckBatchAsync(
        string consumerName,
        IReadOnlyList<InboxMessageFingerprint> messages,
        CancellationToken cancellationToken);

    /// <summary>
    /// 在当前事务内声明 <paramref name="consumerName"/> 对 Envelope 的处理权。
    /// </summary>
    /// <remarks>取得处理权后，业务写入和处理完成标记必须在同一事务提交；预检不能替代此步骤。</remarks>
    /// <param name="consumerName">当前消费者的稳定名称。</param>
    /// <param name="envelope">用于确定消息标识并对载荷计算指纹的事件信封。</param>
    /// <param name="cancellationToken">用于取消声明操作的令牌。</param>
    /// <returns>
    /// 获得处理权时返回 <see cref="InboxClaimStatus.Claimed"/>；
    /// 已处理且指纹一致时返回 <see cref="InboxClaimStatus.AlreadyProcessed"/>；
    /// 同一消息标识对应不同指纹时返回 <see cref="InboxClaimStatus.PayloadMismatch"/>。
    /// </returns>
    Task<InboxClaimResult> ClaimAsync(
        string consumerName,
        IntegrationEventEnvelope envelope,
        CancellationToken cancellationToken);

    /// <summary>
    /// 将已声明的处理行标记为 processed；要求当前状态为 processing。
    /// </summary>
    /// <param name="consumerName">当前消费者的稳定名称。</param>
    /// <param name="messageId">需要闭环的事件标识。</param>
    /// <param name="cancellationToken">用于取消更新操作的令牌。</param>
    /// <exception cref="InvalidOperationException">更新行数不是一行，不能确认已声明的处理状态完成。</exception>
    Task MarkProcessedAsync(
        string consumerName,
        Guid messageId,
        CancellationToken cancellationToken);
}
