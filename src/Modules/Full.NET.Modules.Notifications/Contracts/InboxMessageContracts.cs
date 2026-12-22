namespace Full.NET.Modules.Notifications.Contracts;

/// <summary>
/// 站内信相关操作的稳定权限码，不可本地化且作为服务端授权与客户端可见性的共同权威。
/// </summary>
public static class InboxPermissions
{
    /// <summary>允许读取自己的站内信列表、详情与未读计数。</summary>
    public const string Read = "notifications.inbox.read";

    /// <summary>允许向其他用户发送站内信；普通用户缺省通常无该权限。</summary>
    public const string Send = "notifications.inbox.send";

    /// <summary>允许将单条站内信标记为已读。</summary>
    public const string MarkRead = "notifications.inbox.mark_read";

    /// <summary>允许一键将全部未读站内信批量标记为已读。</summary>
    public const string MarkAllRead = "notifications.inbox.mark_all_read";

    /// <summary>允许归档自己的站内信；归档不改变已读状态。</summary>
    public const string Archive = "notifications.inbox.archive";

    /// <summary>允许批量归档本人站内信。</summary>
    public const string ArchiveBatch = "notifications.inbox.archive_batch";
}

/// <summary>
/// 站内信读取状态机值，持久化与协议字段共享同一稳定字符串。
/// </summary>
public static class InboxMessageStatuses
{
    /// <summary>未读状态；在未读计数与徽标中计入。</summary>
    public const string Unread = "unread";

    /// <summary>已读状态；用户已明确打开消息或通过批量标记为已读。</summary>
    public const string Read = "read";
}

/// <remarks>
/// 机器码稳定性：字段顺序与权限码/错误码字符串发布后不可改名或删除，新增只能追加。
/// </remarks>
/// <summary>站内信响应契约，面向收件箱列表与详情接口。</summary>
/// <param name="Id">站内信消息标识。</param>
/// <param name="Title">消息标题。</param>
/// <param name="Content">消息正文；支持富文本格式由发送端决定。</param>
/// <param name="Status">读取状态稳定机器码，取值自 InboxMessageStatuses。</param>
/// <param name="ReadAtUtc">首次阅读时间（UTC），未读时为 null。</param>
/// <param name="CreatedAtUtc">消息发送时间（UTC）。</param>
/// <param name="CreatedByUserId">发送者用户标识；系统消息时为 null。</param>
/// <param name="ArchivedAtUtc">归档时间（UTC）；未归档时为 null。</param>
/// <param name="RevokedAtUtc">撤回时间（UTC）；未撤回时为 null。</param>
/// <param name="RevocationReason">撤回原因；未撤回时为 null。</param>
/// <param name="DeepLink">登录后资源深链；无跳转目标时为 null。</param>
/// <param name="ProducerKey">创建该消息的稳定生产者键；无来源时为空。</param>
/// <param name="SceneKey">稳定场景键，用于按来源场景过滤；无场景时为空。</param>
public sealed record InboxMessageResponse(
    Guid Id,
    string Title,
    string Content,
    string Status,
    DateTimeOffset? ReadAtUtc,
    DateTimeOffset CreatedAtUtc,
    Guid? CreatedByUserId,
    DateTimeOffset? ArchivedAtUtc = null,
    DateTimeOffset? RevokedAtUtc = null,
    string? RevocationReason = null,
    NotificationDeepLink? DeepLink = null,
    string? ProducerKey = null,
    string? SceneKey = null);

/// <summary>有界个人批量归档；不改变阅读状态，也不撤回业务消息。</summary>
public sealed record ArchiveInboxMessagesRequest(IReadOnlyList<Guid> MessageIds);

/// <summary>当前用户未读站内信数量，用作实时徽标的权威值。</summary>
/// <param name="UnreadCount">当前状态为 Unread 的站内信条数，最小值为 0。</param>
public sealed record InboxUnreadCountResponse(int UnreadCount);

/// <summary>站内信列表查询过滤条件；空值表示不过滤。</summary>
/// <param name="Title">标题包含匹配，服务端做 LIKE 模糊查询。</param>
/// <param name="Status">读取状态稳定机器码，取值自 InboxMessageStatuses。</param>
/// <param name="Archived">是否筛选已归档消息；默认 false 表示仅未归档。</param>
/// <param name="ProducerKey">按生产者键精确过滤；null 表示不过滤。</param>
/// <param name="SceneKey">按场景键精确过滤；null 表示不过滤。</param>
/// <param name="FromUtc">可选创建起始时间（UTC）。标题 contains 未传时间时由服务端填入默认窗。</param>
/// <param name="ToUtc">可选创建结束时间（UTC）。标题 contains 未传时间时由服务端填入默认窗。</param>
public sealed record InboxMessageListFilter(
    string? Title = null,
    string? Status = null,
    bool Archived = false,
    string? ProducerKey = null,
    string? SceneKey = null,
    DateTimeOffset? FromUtc = null,
    DateTimeOffset? ToUtc = null);

/// <summary>当前用户发件箱列表项；包含收件人标识供管理端展示。</summary>
/// <param name="Id">站内信消息标识。</param>
/// <param name="RecipientUserId">接收者用户标识。</param>
/// <param name="Title">消息标题。</param>
/// <param name="Content">消息正文。</param>
/// <param name="Status">收件人侧的读取状态稳定机器码。</param>
/// <param name="ReadAtUtc">收件人首次阅读时间（UTC），未读时为 null。</param>
/// <param name="CreatedAtUtc">消息发送时间（UTC）。</param>
public sealed record SentInboxMessageResponse(
    Guid Id,
    Guid RecipientUserId,
    string Title,
    string Content,
    string Status,
    DateTimeOffset? ReadAtUtc,
    DateTimeOffset CreatedAtUtc);

/// <remarks>
/// 机器码稳定性：字段顺序与权限码/错误码字符串发布后不可改名或删除，新增只能追加。
/// </remarks>
/// <summary>Host 管理员发送站内信的请求契约，收件人由管理员指定。</summary>
/// <param name="RecipientUserId">接收者用户标识；必须属于当前租户或 Host 域。</param>
/// <param name="Title">消息标题，建议不超过 256 字符。</param>
/// <param name="Content">消息正文，支持富文本由前端渲染。</param>
public sealed record SendHostInboxMessageRequest(
    Guid RecipientUserId,
    string Title,
    string Content);

/// <remarks>
/// 机器码稳定性：字段顺序与权限码/错误码字符串发布后不可改名或删除，新增只能追加。
/// </remarks>
/// <summary>当前租户管理员发送站内信的请求契约；TenantId 只能来自受信会话。</summary>
/// <param name="RecipientUserId">接收者用户标识；必须属于当前租户。</param>
/// <param name="Title">消息标题，建议不超过 256 字符。</param>
/// <param name="Content">消息正文，支持富文本由前端渲染。</param>
public sealed record SendTenantInboxMessageRequest(
    Guid RecipientUserId,
    string Title,
    string Content);

/// <summary>当前用户登记收件端点的请求；服务端始终以待验证状态保存。</summary>
/// <param name="ProviderProfileVersionId">当前作用域内已发布并启用的渠道配置版本标识。</param>
/// <param name="EndpointKindKey">渠道 Adapter 声明的稳定端点类型键。</param>
/// <param name="RawValue">只允许在请求和受保护写入边界短暂存在的端点原值。</param>
public sealed record CreateMyRecipientEndpointRequest(
    Guid ProviderProfileVersionId,
    string EndpointKindKey,
    string RawValue);

/// <summary>收件端点对外响应，只返回掩码与验证状态。</summary>
/// <param name="Id">收件端点标识。</param>
/// <param name="UserId">端点所属用户标识。</param>
/// <param name="ProviderProfileVersionId">端点绑定的不可变渠道配置版本标识。</param>
/// <param name="EndpointKindKey">端点类型稳定键。</param>
/// <param name="MaskedValue">可供界面展示的脱敏值。</param>
/// <param name="VerificationStatusKey">服务端维护的验证状态稳定键。</param>
/// <param name="CreatedAtUtc">端点首次登记时间。</param>
public sealed record RecipientEndpointResponse(
    Guid Id,
    Guid UserId,
    Guid ProviderProfileVersionId,
    string EndpointKindKey,
    string MaskedValue,
    string VerificationStatusKey,
    DateTimeOffset CreatedAtUtc);

/// <summary>发送收件端点验证码后的响应；不包含验证码原文。</summary>
/// <param name="ExpiresAtUtc">当前挑战过期时间。</param>
/// <param name="ResendAvailableAtUtc">允许再次发送的最早时间。</param>
public sealed record SendRecipientEndpointVerificationResponse(
    DateTimeOffset ExpiresAtUtc,
    DateTimeOffset ResendAvailableAtUtc);

/// <summary>校验收件端点验证码的请求。</summary>
/// <param name="Code">六位数字验证码。</param>
public sealed record VerifyRecipientEndpointCodeRequest(string Code);
