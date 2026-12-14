namespace Full.NET.Modules.Notifications.Contracts;

/// <summary>用户通知发送偏好；不包含收件端点原值或验证状态。</summary>
/// <remarks>字段顺序发布后不可调整；新增字段只能追加到末尾，以保持线格式兼容。</remarks>
/// <param name="Id">偏好记录标识。</param>
/// <param name="UserId">偏好所属用户。</param>
/// <param name="ChannelKey">偏好对应的稳定渠道键。</param>
/// <param name="ChannelOptedOut">用户是否退出此渠道的发送。</param>
/// <param name="MarketingConsentGranted">用户是否同意通过此渠道接收营销通知；不代表端点已验证。</param>
/// <param name="QuietHoursJson">规范化后的静默时段；未配置时为空。</param>
/// <param name="UpdatedAtUtc">最近一次写入的 UTC 时间。</param>
/// <param name="Version">服务端维护的记录修订号。</param>
public sealed record NotificationPreferenceResponse(
    Guid Id,
    Guid UserId,
    string ChannelKey,
    bool ChannelOptedOut,
    bool MarketingConsentGranted,
    string? QuietHoursJson,
    DateTimeOffset UpdatedAtUtc,
    long Version);

/// <summary>更新本人指定渠道发送偏好；端点管理走独立 API。</summary>
/// <remarks>字段顺序发布后不可调整；新增字段只能追加到末尾，以保持线格式兼容。</remarks>
/// <param name="ChannelKey">当前宿主支持的通知渠道键。</param>
/// <param name="ChannelOptedOut">是否退出此渠道的发送。</param>
/// <param name="MarketingConsentGranted">是否同意通过此渠道接收营销通知。</param>
/// <param name="QuietHoursJson">包含 <c>start</c>、<c>end</c> 和 <c>timeZone</c> 的 JSON；起止使用不同的 <c>HH:mm</c> 值，空值或空白清除设置。</param>
public sealed record UpdateMyNotificationPreferenceRequest(
    string ChannelKey,
    bool ChannelOptedOut,
    bool MarketingConsentGranted,
    string? QuietHoursJson);
