namespace Full.NET.Modules.Notifications.Contracts;

/// <summary>
/// Notifications 模块稳定错误码集合，作为机器契约不可本地化。
/// </summary>
/// <remarks>
/// 常量字符串发布后不可改名或删除；新增常量只能追加。
/// </remarks>
public static class NotificationsErrorCodes
{
    /// <summary>Notifications 错误码前缀。</summary>
    public const string Prefix = "notifications.";

    /// <summary>公告未找到。</summary>
    public const string AnnouncementNotFound = "notifications.announcement_not_found";

    /// <summary>公告乐观版本号或状态不符，CAS 并发控制失败。</summary>
    public const string AnnouncementConcurrencyConflict = "notifications.announcement_concurrency_conflict";

    /// <summary>公告状态不允许当前操作（仅草稿可更新或发布）。</summary>
    public const string AnnouncementInvalidStatus = "notifications.announcement_invalid_status";

    /// <summary>公告标题或正文长度校验失败。</summary>
    public const string AnnouncementValidationFailed = "notifications.announcement_validation_failed";

    /// <summary>公告受众类型或目标列表校验失败（如受众为空、类型无效或目标越界）。</summary>
    public const string AnnouncementAudienceInvalid = "notifications.announcement_audience_invalid";

    /// <summary>当前用户不在公告受众范围内。</summary>
    public const string AnnouncementNotRecipient = "notifications.announcement_not_recipient";

    /// <summary>站内信未找到。</summary>
    public const string InboxMessageNotFound = "notifications.inbox_message_not_found";

    /// <summary>站内信收件人不存在或非活动 Host 用户。</summary>
    public const string InboxRecipientNotFound = "notifications.inbox_recipient_not_found";

    /// <summary>站内信标题或正文长度校验失败。</summary>
    public const string InboxValidationFailed = "notifications.inbox_validation_failed";

    /// <summary>当前会话作用域不允许该站内信发送路径。</summary>
    public const string InboxScopeForbidden = "notifications.inbox_scope_forbidden";

    /// <summary>站内信标题 contains 查询缺少完整创建时间窗。</summary>
    public const string InboxContainsTimeRangeRequired = "notifications.inbox.contains_time_range_required";

    /// <summary>站内信查询时间窗起止顺序无效。</summary>
    public const string InboxTimeRangeInvalid = "notifications.inbox.time_range_invalid";

    /// <summary>站内信标题 contains 查询时间窗超过允许上限。</summary>
    public const string InboxContainsTimeRangeExceeded = "notifications.inbox.contains_time_range_exceeded";

    /// <summary>收件端点原值或类型校验失败。</summary>
    public const string RecipientEndpointValidationFailed = "notifications.recipient_endpoint_validation_failed";

    /// <summary>当前作用域和用户未找到指定收件端点。</summary>
    public const string RecipientEndpointNotFound = "notifications.recipient_endpoint_not_found";

    /// <summary>同一用户、渠道配置版本和端点类型已经登记。</summary>
    public const string RecipientEndpointConflict = "notifications.recipient_endpoint_conflict";

    /// <summary>当前没有可校验的验证码挑战。</summary>
    public const string RecipientEndpointVerificationChallengeMissing =
        "notifications.recipient_endpoint_verification_challenge_missing";

    /// <summary>验证码不正确。</summary>
    public const string RecipientEndpointVerificationCodeInvalid =
        "notifications.recipient_endpoint_verification_code_invalid";

    /// <summary>验证码尝试次数已耗尽。</summary>
    public const string RecipientEndpointVerificationAttemptsExhausted =
        "notifications.recipient_endpoint_verification_attempts_exhausted";

    /// <summary>验证码发送过于频繁。</summary>
    public const string RecipientEndpointVerificationSendCooldown =
        "notifications.recipient_endpoint_verification_send_cooldown";

    /// <summary>验证码邮件未能成功发送。</summary>
    public const string RecipientEndpointVerificationSendFailed =
        "notifications.recipient_endpoint_verification_send_failed";

    /// <summary>通知偏好请求校验失败。</summary>
    public const string PreferenceValidationFailed = "notifications.preference.validation_failed";

    /// <summary>政策求值后消息被抑制，不得创建外部 Delivery。</summary>
    public const string PolicySuppressed = "notifications.policy.suppressed";

    /// <summary>营销消息缺少明确同意，即使紧急覆盖也不得强行开启。</summary>
    public const string PolicyMarketingConsentRequired = "notifications.policy.marketing_consent_required";

    /// <summary>Single 路由没有恰好一个可用 Profile。</summary>
    public const string RouteProfileUnavailable = "notifications.route.profile_unavailable";

    /// <summary>FanOut 显式列表中没有启用的目标。</summary>
    public const string RouteFanOutEmpty = "notifications.route.fanout_empty";

    /// <summary>Failover 遇到永久错误，禁止换厂商重试。</summary>
    public const string RouteFailoverPermanent = "notifications.route.failover_permanent";

    /// <summary>Failover 已没有下一个可用 Profile。</summary>
    public const string RouteFailoverExhausted = "notifications.route.failover_exhausted";

    /// <summary>Match 没有命中任何 Profile。</summary>
    public const string RouteMatchNone = "notifications.route.match_none";

    /// <summary>Match 命中多个 Profile，必须失败关闭。</summary>
    public const string RouteMatchAmbiguous = "notifications.route.match_ambiguous";

    /// <summary>当前状态不允许该变迁，乱序回执不得回退终态。</summary>
    public const string DeliveryTransitionIllegal = "notifications.delivery.transition_illegal";

    /// <summary>非可信来源不得把投递标记为 Delivered。</summary>
    public const string DeliveryUntrustedDelivered = "notifications.delivery.untrusted_delivered";

    /// <summary>同一工作流实例已登记不同的钉钉审批内容。</summary>
    public const string ApprovalRegistrationConflict = "notifications.dingtalk_approval_sync.registration_conflict";

    /// <summary>钉钉审批对账输入不满足约束。</summary>
    public const string ApprovalReconciliationInvalid = "notifications.dingtalk_approval_sync.reconciliation_invalid";

    /// <summary>记录状态或钉钉关联证据不允许回填。</summary>
    public const string ApprovalReconciliationConflict = "notifications.dingtalk_approval_sync.reconciliation_conflict";

    /// <summary>当前无法查询钉钉审批实例详情。</summary>
    public const string ApprovalLookupUnavailable = "notifications.dingtalk_approval_sync.lookup_unavailable";

    /// <summary>当前作用域未找到该投递。</summary>
    public const string DeliveryNotFound = "notifications.delivery_not_found";

    /// <summary>人工重试 CAS 失败或状态不允许重试。</summary>
    public const string DeliveryRetryConflict = "notifications.delivery_retry_conflict";

    /// <summary>人工重试理由不是短稳定文本。</summary>
    public const string DeliveryRetryInvalid = "notifications.delivery_retry_invalid";

    /// <summary>回执验签失败或载荷不是闭合字段。</summary>
    public const string ReceiptInvalid = "notifications.receipt_invalid";

    /// <summary>回执路径上的 ProviderType 没有登记验签器。</summary>
    public const string ReceiptProviderUnknown = "notifications.receipt_provider_unknown";

    /// <summary>Provider 目录声明不支持可信回执（如 SMTP 协议）。</summary>
    public const string ReceiptNotSupported = "notifications.receipt_not_supported";

    /// <summary>回执原始 Body 超过允许大小。</summary>
    public const string ReceiptTooLarge = "notifications.receipt_too_large";

    /// <summary>当前作用域未找到该通知模板。</summary>
    public const string TemplateNotFound = "notifications.template_not_found";

    /// <summary>模板尚未发布不可变版本，不得创建 Intent。</summary>
    public const string TemplateNotPublished = "notifications.template_not_published";

    /// <summary>模板草稿、占位符或内容分级校验失败。</summary>
    public const string TemplateValidationFailed = "notifications.template_validation_failed";

    /// <summary>模板乐观版本号不符，CAS 并发控制失败。</summary>
    public const string TemplateConcurrencyConflict = "notifications.template_concurrency_conflict";

    /// <summary>同一作用域下 TemplateKey 已存在。</summary>
    public const string TemplateKeyConflict = "notifications.template_key_conflict";

    /// <summary>Intent 参数与已发布 Schema 不匹配。</summary>
    public const string TemplateParameterInvalid = "notifications.template_parameter_invalid";

    /// <summary>当前作用域未找到该通知意图。</summary>
    public const string IntentNotFound = "notifications.intent_not_found";

    /// <summary>同一幂等键已绑定不同载荷。</summary>
    public const string IntentIdempotencyConflict = "notifications.intent_idempotency_conflict";

    /// <summary>本切片只允许 inbox 渠道，其它渠道失败关闭。</summary>
    public const string IntentChannelUnsupported = "notifications.intent_channel_unsupported";

    /// <summary>收件人数量、去重或类型不满足闭合上限。</summary>
    public const string IntentRecipientLimit = "notifications.intent_recipient_limit";

    /// <summary>Intent 附件数量、类型、大小或上传人校验失败。</summary>
    public const string IntentAttachmentInvalid = "notifications.intent_attachment_invalid";

    /// <summary>Worker 装载 Intent 附件失败或超出有界上限。</summary>
    public const string IntentAttachmentLoadFailed = "notifications.intent_attachment_load_failed";

    /// <summary>ProviderType 不在闭合目录中。</summary>
    public const string ProviderTypeUnknown = "notifications.provider_type_unknown";

    /// <summary>当前作用域未找到该渠道配置。</summary>
    public const string ProviderProfileNotFound = "notifications.provider_profile_not_found";

    /// <summary>同一作用域下 ProfileKey 已存在。</summary>
    public const string ProviderProfileKeyConflict = "notifications.provider_profile_key_conflict";

    /// <summary>渠道配置乐观版本号不符。</summary>
    public const string ProviderProfileConcurrencyConflict = "notifications.provider_profile_concurrency_conflict";

    /// <summary>非密钥配置、Secret Reference 或 Schema 校验失败。</summary>
    public const string ProviderProfileValidationFailed = "notifications.provider_profile_validation_failed";

    /// <summary>渠道配置尚未发布不可变版本。</summary>
    public const string ProviderProfileNotPublished = "notifications.provider_profile_not_published";

    /// <summary>当前作用域未找到该场景绑定。</summary>
    public const string BindingNotFound = "notifications.binding_not_found";

    /// <summary>同一作用域下 BindingKey 已存在。</summary>
    public const string BindingKeyConflict = "notifications.binding_key_conflict";

    /// <summary>场景绑定乐观版本号不符。</summary>
    public const string BindingConcurrencyConflict = "notifications.binding_concurrency_conflict";

    /// <summary>绑定草稿、目标或作用域校验失败。</summary>
    public const string BindingValidationFailed = "notifications.binding_validation_failed";

    /// <summary>意图渠道没有已发布绑定。</summary>
    public const string BindingNotPublished = "notifications.binding_not_published";

    /// <summary>同一作用域下 Producer/Scene/Channel 已有已发布绑定。</summary>
    public const string BindingSceneConflict = "notifications.binding_scene_conflict";

    /// <summary>微信小程序绑定请求校验失败。</summary>
    public const string WeChatMiniProgramBindingValidationFailed = "notifications.wechat_miniprogram_binding_validation_failed";

    /// <summary>未找到微信小程序绑定记录。</summary>
    public const string WeChatMiniProgramBindingNotFound = "notifications.wechat_miniprogram_binding_not_found";

    /// <summary>当前作用域未找到该 Producer/Scene 目录项。</summary>
    public const string ProducerSceneNotFound = "notifications.producer_scene.not_found";

    /// <summary>同一作用域下 ProducerKey 与 SceneKey 已存在目录项。</summary>
    public const string ProducerSceneKeyConflict = "notifications.producer_scene.key_conflict";

    /// <summary>Producer/Scene 目录项乐观版本号不符。</summary>
    public const string ProducerSceneConcurrencyConflict = "notifications.producer_scene.concurrency_conflict";

    /// <summary>目录项政策类别或合法渠道声明校验失败。</summary>
    public const string ProducerSceneValidationFailed = "notifications.producer_scene.validation_failed";

    /// <summary>受理前未找到启用的受控目录项，必须失败关闭而不是回退到模板声明。</summary>
    public const string ProducerSceneMissing = "notifications.producer_scene.missing";

    /// <summary>意图渠道不在受控目录声明的合法渠道内。</summary>
    public const string ProducerSceneChannelNotAllowed = "notifications.producer_scene.channel_not_allowed";

    /// <summary>微信小程序缺少有效订阅授权，不能消耗厂商剩余发送次数。</summary>
    public const string SubscriptionNotAuthorized = "notifications.subscription.not_authorized";

    /// <summary>未找到该作用域下的发送配额政策。</summary>
    public const string QuotaPolicyNotFound = "notifications.quota_policy.not_found";

    /// <summary>同一作用域、维度与取值下已存在配额政策。</summary>
    public const string QuotaPolicyKeyConflict = "notifications.quota_policy.key_conflict";

    /// <summary>发送配额政策乐观版本号不符。</summary>
    public const string QuotaPolicyConcurrencyConflict = "notifications.quota_policy.concurrency_conflict";

    /// <summary>配额维度、取值、窗口或上限声明校验失败。</summary>
    public const string QuotaPolicyValidationFailed = "notifications.quota_policy.validation_failed";

    /// <summary>某个配额维度缺少启用声明，发送链路失败关闭而不是按无界处理。</summary>
    public const string QuotaPolicyMissing = "notifications.quota_policy.missing";

    /// <summary>配额窗口已满，本次发送进入可观察的延迟状态而非静默丢弃。</summary>
    public const string QuotaExceeded = "notifications.quota.exceeded";

    /// <summary>已登记的全部错误码，供治理与多语言资源完整性校验使用。</summary>
    public static IReadOnlyList<string> All { get; } = Array.AsReadOnly(
    [
        AnnouncementNotFound,
        AnnouncementConcurrencyConflict,
        AnnouncementInvalidStatus,
        AnnouncementValidationFailed,
        AnnouncementAudienceInvalid,
        AnnouncementNotRecipient,
        InboxMessageNotFound,
        InboxRecipientNotFound,
        InboxValidationFailed,
        InboxScopeForbidden,
        InboxContainsTimeRangeRequired,
        InboxTimeRangeInvalid,
        InboxContainsTimeRangeExceeded,
        RecipientEndpointValidationFailed,
        RecipientEndpointNotFound,
        RecipientEndpointConflict,
        RecipientEndpointVerificationChallengeMissing,
        RecipientEndpointVerificationCodeInvalid,
        RecipientEndpointVerificationAttemptsExhausted,
        RecipientEndpointVerificationSendCooldown,
        RecipientEndpointVerificationSendFailed,
        PreferenceValidationFailed,
        PolicySuppressed,
        PolicyMarketingConsentRequired,
        RouteProfileUnavailable,
        RouteFanOutEmpty,
        RouteFailoverPermanent,
        RouteFailoverExhausted,
        RouteMatchNone,
        RouteMatchAmbiguous,
        DeliveryTransitionIllegal,
        DeliveryUntrustedDelivered,
        DeliveryNotFound,
        DeliveryRetryConflict,
        DeliveryRetryInvalid,
        ReceiptInvalid,
        ReceiptProviderUnknown,
        ReceiptNotSupported,
        ReceiptTooLarge,
        TemplateNotFound,
        TemplateNotPublished,
        TemplateValidationFailed,
        TemplateConcurrencyConflict,
        TemplateKeyConflict,
        TemplateParameterInvalid,
        IntentNotFound,
        IntentIdempotencyConflict,
        IntentChannelUnsupported,
        IntentRecipientLimit,
        IntentAttachmentInvalid,
        IntentAttachmentLoadFailed,
        ProviderTypeUnknown,
        ProviderProfileNotFound,
        ProviderProfileKeyConflict,
        ProviderProfileConcurrencyConflict,
        ProviderProfileValidationFailed,
        ProviderProfileNotPublished,
        BindingNotFound,
        BindingKeyConflict,
        BindingConcurrencyConflict,
        BindingValidationFailed,
        BindingNotPublished,
        BindingSceneConflict,
        WeChatMiniProgramBindingValidationFailed,
        WeChatMiniProgramBindingNotFound,
        ProducerSceneNotFound,
        ProducerSceneKeyConflict,
        ProducerSceneConcurrencyConflict,
        ProducerSceneValidationFailed,
        ProducerSceneMissing,
        ProducerSceneChannelNotAllowed,
        SubscriptionNotAuthorized,
        QuotaPolicyNotFound,
        QuotaPolicyKeyConflict,
        QuotaPolicyConcurrencyConflict,
        QuotaPolicyValidationFailed,
        QuotaPolicyMissing,
        QuotaExceeded,
    ]);
}
