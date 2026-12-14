using Full.NET.Messaging.Abstractions;
using System.Diagnostics.CodeAnalysis;

namespace Full.NET.Data.Abstractions;

/// <summary>
/// Outbox 事务原子写入接口：将集成事件追加到与业务命令相同的本地事务中，
/// 保证业务状态与待发布事件一起提交；向 Broker 投递不属于该数据库事务。
/// </summary>
/// <remarks>
/// <para>
/// 核心安全不变量：
/// <list type="number">
/// <item>
/// AddAsync 必须在调用方已打开的 IDbTransaction 内执行；如果事务不存在或已提交，
/// 实现必须抛出 InvalidOperationException，杜绝事件脱离业务事务独立落库。
/// </item>
/// <item>
/// 调用方不得把写入顺序或事件时间作为全局交付顺序；重复投递时由消费者按消息标识幂等处理。
/// </item>
/// <item>
/// TenantId、TraceId、OccurredAtUtc 由实现从当前 Ambient 上下文自动提取，
/// 不允许调用方覆盖，防止伪造租户边界或时间回溯。
/// </item>
/// </list>
/// </para>
/// <para>
/// 典型调用时序：BeginTransaction → 业务写 SQL (ICommandExecutor) →
/// IOutboxWriter.AddAsync → CommitTransaction。事务提交后，Outbox Relay
/// （后台 Worker）通过 <see cref="IOutboxStore"/> 领租约并发布到 Broker。
/// </para>
/// </remarks>
public interface IOutboxWriter
{
    /// <summary>
    /// 追加集成事件到当前事务的 Outbox 行，使用默认元数据（由实现从 Ambient 上下文提取）。
    /// </summary>
    /// <typeparam name="TEvent">事件载荷类型，必须为可序列化的 POCO。</typeparam>
    /// <param name="eventType">规范化事件类型名，如 "fullnet.organization.unit.changed"。</param>
    /// <param name="schemaVersion">事件结构版本正整数，用于 Inbox 端路由到对应 Handler。</param>
    /// <param name="payload">事件载荷对象，由 <see cref="IIntegrationEventSerializer"/> 序列化。</param>
    /// <param name="cancellationToken">用于取消当前事务内插入的令牌。</param>
    /// <exception cref="InvalidOperationException">当前调用链上没有已打开的本地命令事务。</exception>
    Task AddAsync<
        [DynamicallyAccessedMembers(DynamicallyAccessedMemberTypes.All)] TEvent>(
        string eventType,
        int schemaVersion,
        TEvent payload,
        CancellationToken cancellationToken = default);

    /// <summary>
    /// 追加集成事件到当前事务的 Outbox 行，并提供 CDC 路径所需的路由与关联元数据。
    /// </summary>
    /// <remarks>
    /// Legacy 轮询不依赖这些元数据；受控影子采集和 CDC 发布路径可读取它们。
    /// 元数据不用于覆盖可信租户上下文或写入方记录的事件时间。
    /// </remarks>
    /// <typeparam name="TEvent">事件载荷类型，必须为可序列化的 POCO。</typeparam>
    /// <param name="eventType">规范化事件类型名。</param>
    /// <param name="schemaVersion">事件结构版本正整数。</param>
    /// <param name="payload">事件载荷对象。</param>
    /// <param name="metadata">分区键、关联标识和生产者等事件路由元数据。</param>
    /// <param name="cancellationToken">用于取消当前事务内插入的令牌。</param>
    /// <exception cref="InvalidOperationException">当前调用链上没有已打开的本地命令事务。</exception>
    Task AddAsync<
        [DynamicallyAccessedMembers(DynamicallyAccessedMemberTypes.All)] TEvent>(
        string eventType,
        int schemaVersion,
        TEvent payload,
        IntegrationEventMetadata metadata,
        CancellationToken cancellationToken = default);
}
