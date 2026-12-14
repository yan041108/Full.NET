using global::MemoryPack;

namespace Full.NET.Modules.Notifications.Contracts;

/// <summary>定义 Notifications 实时修复事件的稳定消息类型。</summary>
/// <remarks>消息类型字符串是订阅路由键；发布后不得改名或复用于不同语义。</remarks>
public static class NotificationRealtimeEventTypes
{
    /// <summary>Host 公告已经发布。</summary>
    public const string AnnouncementPublished =
        "fullnet.notifications.announcement.published";

    /// <summary>Host 站内信已经送达。</summary>
    public const string InboxMessageReceived =
        "fullnet.notifications.inbox.received";

    /// <summary>Host 站内信已读状态已经变更。</summary>
    public const string InboxReadStateChanged =
        "fullnet.notifications.inbox.read_state_changed";
}

/// <summary>表示 Host 公告发布事实已经与业务状态原子提交。</summary>
/// <remarks>此事件用于实时刷新，不证明客户端已收到通知。保持 MemoryPack 已发布字段的顺序。</remarks>
/// <param name="AnnouncementId">已发布公告的稳定标识。</param>
/// <param name="Title">供实时客户端刷新前展示的公告标题。</param>
[MemoryPackable]
public partial record AnnouncementPublishedIntegrationEvent(
    Guid AnnouncementId,
    string Title);

/// <summary>表示一条站内信已经与业务状态原子提交。</summary>
/// <remarks>实时通知仅用于触发刷新；未读数由权威存储重建。保持 MemoryPack 已发布字段的顺序。</remarks>
/// <param name="RecipientUserId">接收站内信的用户标识。</param>
/// <param name="MessageId">已送达站内信的稳定标识。</param>
/// <param name="Title">供实时客户端刷新前展示的站内信标题。</param>
/// <param name="TenantScopeKey">未读数重建必须使用的受信作用域键。</param>
[MemoryPackable]
public partial record InboxMessageReceivedIntegrationEvent(
    Guid RecipientUserId,
    Guid MessageId,
    string Title,
    string TenantScopeKey);

/// <summary>表示指定用户在某一作用域的站内信已读状态已经提交变更。</summary>
/// <remarks>不携带未读数增减量；重复投递时可按原作用域重新读取当前值。保持 MemoryPack 已发布字段的顺序。</remarks>
/// <param name="RecipientUserId">需要重新读取未读数的用户标识。</param>
/// <param name="TenantScopeKey">未读数重建必须使用的受信作用域键。</param>
[MemoryPackable]
public partial record InboxReadStateChangedIntegrationEvent(
    Guid RecipientUserId,
    string TenantScopeKey);
