using Full.NET.Modules.Identity.Contracts;
using Full.NET.Modules.Notifications.Contracts;

namespace Full.NET.Modules.Notifications;

/// <summary>
/// 向授权目录贡献 Notifications 模块的权限、导航与操作定义。
/// </summary>
/// <remarks>
/// 公告操作仍归属 Host 作用域；站内信读写在 Host 与 Tenant 会话中共用权限码，发送路径由服务按受信作用域关闭。
/// 模板、Profile、Binding、投递与偏好同时支持 Host 与 Tenant。
/// 每个受保护操作绑定独立稳定权限码，客户端可见性仅负责体验，服务端 Endpoint 仍按精确权限重新校验。
/// </remarks>
internal sealed class NotificationsAuthorizationContributor
    : IAuthorizationCatalogContributor
{
    private const AuthorizationScope PlatformScopes =
        AuthorizationScope.Host | AuthorizationScope.Tenant;

    public AuthorizationModuleDefinition Module { get; } =
        new("notifications", "通知中心", 60);

    public IReadOnlyCollection<PermissionDefinition> Permissions { get; } =
    [
        new PermissionDefinition(
            HostAnnouncementPermissions.Read,
            "查询公告",
            AuthorizationScope.Host),
        new PermissionDefinition(
            HostAnnouncementPermissions.Create,
            "创建公告",
            AuthorizationScope.Host),
        new PermissionDefinition(
            HostAnnouncementPermissions.Update,
            "更新公告",
            AuthorizationScope.Host),
        new PermissionDefinition(
            HostAnnouncementPermissions.Publish,
            "发布公告",
            AuthorizationScope.Host),
        new PermissionDefinition(
            HostAnnouncementPermissions.Retract,
            "撤回公告",
            AuthorizationScope.Host),
        new PermissionDefinition(HostAnnouncementPermissions.Archive, "归档公告", AuthorizationScope.Host),
        new PermissionDefinition(HostAnnouncementPermissions.Restore, "恢复归档公告", AuthorizationScope.Host),
        new PermissionDefinition(
            HostAnnouncementPermissions.ReceivedRead,
            "查看我收到的公告",
            AuthorizationScope.Host),
        new PermissionDefinition(
            HostAnnouncementPermissions.ReceivedMarkRead,
            "标记公告已读",
            AuthorizationScope.Host),
        new PermissionDefinition(
            HostAnnouncementPermissions.ReceivedMarkAllRead,
            "全部标记公告已读",
            AuthorizationScope.Host),
        new PermissionDefinition(
            HostAnnouncementPermissions.ReadStats,
            "查看公告阅读统计",
            AuthorizationScope.Host),
        new PermissionDefinition(
            InboxPermissions.Read,
            "查询站内信",
            PlatformScopes),
        new PermissionDefinition(
            InboxPermissions.Send,
            "发送站内信",
            PlatformScopes),
        new PermissionDefinition(
            InboxPermissions.MarkRead,
            "标记站内信已读",
            PlatformScopes),
        new PermissionDefinition(
            InboxPermissions.MarkAllRead,
            "全部标记站内信已读",
            PlatformScopes),
        PlatformPermission(NotificationPlatformPermissions.TemplatesRead, "查询通知模板"),
        PlatformPermission(NotificationPlatformPermissions.TemplatesCreate, "新建通知模板"),
        PlatformPermission(NotificationPlatformPermissions.TemplatesUpdate, "编辑通知模板草稿"),
        PlatformPermission(NotificationPlatformPermissions.TemplatesPublish, "发布通知模板版本"),
        PlatformPermission(NotificationPlatformPermissions.IntentsRead, "查询通知意图"),
        PlatformPermission(NotificationPlatformPermissions.IntentsRevoke, "撤回业务通知"),
        PlatformPermission(InboxPermissions.Archive, "归档个人站内信"),
        PlatformPermission(InboxPermissions.ArchiveBatch, "批量归档个人站内信"),
        PlatformPermission(NotificationPlatformPermissions.IntentsCreate, "创建通知意图"),
        PlatformPermission(NotificationPlatformPermissions.ProviderProfilesRead, "查询渠道配置"),
        PlatformPermission(NotificationPlatformPermissions.ProviderProfilesCreate, "新建渠道配置"),
        PlatformPermission(NotificationPlatformPermissions.ProviderProfilesUpdate, "编辑渠道非密钥配置"),
        PlatformPermission(NotificationPlatformPermissions.ProviderProfilesPublish, "发布渠道配置版本"),
        PlatformPermission(NotificationPlatformPermissions.ProviderProfilesEnable, "启用渠道配置"),
        PlatformPermission(NotificationPlatformPermissions.ProviderProfilesDisable, "停用渠道配置"),
        PlatformPermission(NotificationPlatformPermissions.BindingsRead, "查询场景绑定"),
        PlatformPermission(NotificationPlatformPermissions.BindingsCreate, "新建场景绑定"),
        PlatformPermission(NotificationPlatformPermissions.BindingsUpdate, "编辑场景绑定草稿"),
        PlatformPermission(NotificationPlatformPermissions.BindingsPublish, "发布场景绑定版本"),
        PlatformPermission(NotificationPlatformPermissions.DeliveriesRead, "查询投递与尝试"),
        PlatformPermission(NotificationPlatformPermissions.DeliveriesRetry, "人工重试投递"),
        PlatformPermission(NotificationPlatformPermissions.DeliveriesDeadLetter, "处置投递死信"),
        PlatformPermission(NotificationPlatformPermissions.DeliveriesReconcile, "对账未知调用"),
        PlatformPermission(NotificationPlatformPermissions.PreferencesRead, "查询本人通知偏好"),
        PlatformPermission(NotificationPlatformPermissions.PreferencesUpdate, "更新本人通知偏好"),
        PlatformPermission(NotificationPlatformPermissions.PreferencesManage, "代管用户通知偏好"),
        PlatformPermission(NotificationPlatformPermissions.DingTalkApprovalSyncRead, "查询钉钉审批镜像同步"),
        PlatformPermission(NotificationPlatformPermissions.DingTalkApprovalSyncCreate, "登记钉钉审批镜像同步"),
        PlatformPermission(NotificationPlatformPermissions.DingTalkApprovalSyncRetry, "补偿钉钉审批镜像出站"),
        PlatformPermission(NotificationPlatformPermissions.DingTalkApprovalSyncReconcile, "对账钉钉审批镜像"),
        PlatformPermission(NotificationPlatformPermissions.WeChatMiniProgramBindingsRead, "查询微信小程序绑定"),
        PlatformPermission(NotificationPlatformPermissions.WeChatMiniProgramBindingsBind, "交换微信小程序 OpenId"),
        PlatformPermission(NotificationPlatformPermissions.WeChatMiniProgramBindingsRecordSubscription, "登记订阅消息授权"),
        PlatformPermission(NotificationPlatformPermissions.ProducerScenesRead, "查询通知场景目录"),
        PlatformPermission(NotificationPlatformPermissions.ProducerScenesCreate, "创建通知场景目录"),
        PlatformPermission(NotificationPlatformPermissions.ProducerScenesUpdate, "编辑通知场景目录"),
        PlatformPermission(NotificationPlatformPermissions.ProducerScenesSetEnabled, "启停通知场景目录"),
        PlatformPermission(NotificationPlatformPermissions.QuotasRead, "查询发送配额"),
        PlatformPermission(NotificationPlatformPermissions.QuotasCreate, "创建发送配额"),
        PlatformPermission(NotificationPlatformPermissions.QuotasUpdate, "编辑发送配额"),
        PlatformPermission(NotificationPlatformPermissions.QuotasSetEnabled, "启停发送配额"),
    ];

    public IReadOnlyCollection<NavigationDefinition> Navigation { get; } =
    [
        new NavigationDefinition(
            "host-announcements",
            null,
            "host-announcements",
            "/notifications/host-announcements",
            "host-announcements",
            "公告管理",
            "Announcements",
            "bell",
            55,
            HostAnnouncementPermissions.Read),
        new NavigationDefinition(
            "my-host-announcements",
            null,
            "my-host-announcements",
            "/notifications/my-host-announcements",
            "my-host-announcements",
            "我收到的公告",
            "MyAnnouncements",
            "message",
            54,
            HostAnnouncementPermissions.ReceivedRead),
        new NavigationDefinition(
            "inbox-messages",
            null,
            "inbox-messages",
            "/notifications/inbox-messages",
            "inbox-messages",
            "消息中心",
            "Inbox",
            "message",
            56,
            InboxPermissions.Read),
        PlatformNavigation("notification-templates", "/notifications/templates", "通知模板", "Templates", 57, NotificationPlatformPermissions.TemplatesRead),
        PlatformNavigation("notification-provider-profiles", "/notifications/provider-profiles", "渠道配置", "ProviderProfiles", 58, NotificationPlatformPermissions.ProviderProfilesRead),
        PlatformNavigation("notification-bindings", "/notifications/bindings", "场景绑定", "Bindings", 59, NotificationPlatformPermissions.BindingsRead),
        PlatformNavigation("notification-deliveries", "/notifications/deliveries", "投递运维", "Deliveries", 60, NotificationPlatformPermissions.DeliveriesRead),
        PlatformNavigation("notification-preferences", "/notifications/preferences", "通知偏好", "Preferences", 61, NotificationPlatformPermissions.PreferencesRead),
        PlatformNavigation("notification-recipient-endpoints", "/notifications/recipient-endpoints", "收件端点", "RecipientEndpoints", 66, NotificationPlatformPermissions.PreferencesRead),
        PlatformNavigation("notification-dingtalk-approval-sync", "/notifications/dingtalk-approval-sync", "钉钉审批同步", "DingTalkApprovalSync", 62, NotificationPlatformPermissions.DingTalkApprovalSyncRead),
        PlatformNavigation("notification-wechat-miniprogram-bindings", "/notifications/wechat-miniprogram-bindings", "微信小程序绑定", "WeChatMiniProgramBindings", 63, NotificationPlatformPermissions.WeChatMiniProgramBindingsRead),
        PlatformNavigation("notification-producer-scenes", "/notifications/producer-scenes", "通知场景目录", "ProducerScenes", 64, NotificationPlatformPermissions.ProducerScenesRead),
        PlatformNavigation("notification-quotas", "/notifications/quotas", "发送配额", "Quotas", 65, NotificationPlatformPermissions.QuotasRead),
    ];

    public IReadOnlyCollection<AuthorizationActionDefinition> Actions { get; } =
    [
        new AuthorizationActionDefinition(
            "notifications.announcements.create",
            "host-announcements",
            HostAnnouncementPermissions.Create,
            "创建公告",
            "create",
            10),
        new AuthorizationActionDefinition(
            "notifications.announcements.update",
            "host-announcements",
            HostAnnouncementPermissions.Update,
            "编辑公告",
            "update",
            20),
        new AuthorizationActionDefinition(
            "notifications.announcements.publish",
            "host-announcements",
            HostAnnouncementPermissions.Publish,
            "发布公告",
            "publish",
            30),
        new AuthorizationActionDefinition(
            "notifications.announcements.retract",
            "host-announcements",
            HostAnnouncementPermissions.Retract,
            "撤回公告",
            "retract",
            40),
        new AuthorizationActionDefinition(
            HostAnnouncementPermissions.Archive, "host-announcements", HostAnnouncementPermissions.Archive,
            "归档公告", "archive", 60),
        new AuthorizationActionDefinition(
            HostAnnouncementPermissions.Restore, "host-announcements", HostAnnouncementPermissions.Restore,
            "恢复归档公告", "restore", 70),
        new AuthorizationActionDefinition(
            "notifications.announcements.read_stats",
            "host-announcements",
            HostAnnouncementPermissions.ReadStats,
            "阅读统计",
            "read_stats",
            50),
        new AuthorizationActionDefinition(
            "notifications.announcements.received.mark_read",
            "my-host-announcements",
            HostAnnouncementPermissions.ReceivedMarkRead,
            "标记已读",
            "mark_read",
            10),
        new AuthorizationActionDefinition(
            "notifications.announcements.received.mark_all_read",
            "my-host-announcements",
            HostAnnouncementPermissions.ReceivedMarkAllRead,
            "全部标记已读",
            "mark_all_read",
            20),
        new AuthorizationActionDefinition(
            "notifications.inbox.send",
            "inbox-messages",
            InboxPermissions.Send,
            "发送站内信",
            "send",
            10),
        new AuthorizationActionDefinition(
            "notifications.inbox.mark_read",
            "inbox-messages",
            InboxPermissions.MarkRead,
            "标记已读",
            "mark_read",
            20),
        new AuthorizationActionDefinition(
            "notifications.inbox.mark_all_read",
            "inbox-messages",
            InboxPermissions.MarkAllRead,
            "全部标记已读",
            "mark_all_read",
            30),
        PlatformAction("notifications.templates.create", "notification-templates", NotificationPlatformPermissions.TemplatesCreate, "新建模板", "create", 10),
        PlatformAction("notifications.templates.update", "notification-templates", NotificationPlatformPermissions.TemplatesUpdate, "编辑草稿", "update", 20),
        PlatformAction("notifications.templates.publish", "notification-templates", NotificationPlatformPermissions.TemplatesPublish, "发布版本", "publish", 30),
        PlatformAction("notifications.intents.create", "notification-templates", NotificationPlatformPermissions.IntentsCreate, "创建通知意图", "create_intent", 40),
        PlatformAction("notifications.intents.revoke", "notification-templates", NotificationPlatformPermissions.IntentsRevoke, "撤回业务通知", "revoke_intent", 50),
        PlatformAction("notifications.inbox.archive", "inbox-messages", InboxPermissions.Archive, "归档", "archive", 40),
        PlatformAction("notifications.inbox.archive_batch", "inbox-messages", InboxPermissions.ArchiveBatch, "批量归档", "archive_batch", 50),
        PlatformAction("notifications.provider_profiles.create", "notification-provider-profiles", NotificationPlatformPermissions.ProviderProfilesCreate, "新建配置", "create", 10),
        PlatformAction("notifications.provider_profiles.update", "notification-provider-profiles", NotificationPlatformPermissions.ProviderProfilesUpdate, "编辑配置", "update", 20),
        PlatformAction("notifications.provider_profiles.publish", "notification-provider-profiles", NotificationPlatformPermissions.ProviderProfilesPublish, "发布配置", "publish", 30),
        PlatformAction("notifications.provider_profiles.enable", "notification-provider-profiles", NotificationPlatformPermissions.ProviderProfilesEnable, "启用配置", "enable", 40),
        PlatformAction("notifications.provider_profiles.disable", "notification-provider-profiles", NotificationPlatformPermissions.ProviderProfilesDisable, "停用配置", "disable", 50),
        PlatformAction("notifications.bindings.create", "notification-bindings", NotificationPlatformPermissions.BindingsCreate, "新建绑定", "create", 10),
        PlatformAction("notifications.bindings.update", "notification-bindings", NotificationPlatformPermissions.BindingsUpdate, "编辑草稿", "update", 20),
        PlatformAction("notifications.bindings.publish", "notification-bindings", NotificationPlatformPermissions.BindingsPublish, "发布绑定", "publish", 30),
        PlatformAction("notifications.deliveries.retry", "notification-deliveries", NotificationPlatformPermissions.DeliveriesRetry, "人工重试", "retry", 10),
        PlatformAction("notifications.deliveries.dead_letter", "notification-deliveries", NotificationPlatformPermissions.DeliveriesDeadLetter, "死信处置", "dead_letter", 20),
        PlatformAction("notifications.deliveries.reconcile", "notification-deliveries", NotificationPlatformPermissions.DeliveriesReconcile, "调用对账", "reconcile", 30),
        PlatformAction("notifications.preferences.update", "notification-preferences", NotificationPlatformPermissions.PreferencesUpdate, "更新偏好", "update", 10),
        PlatformAction("notifications.preferences.manage", "notification-preferences", NotificationPlatformPermissions.PreferencesManage, "代管偏好", "manage", 20),
        PlatformAction("notifications.dingtalk_approval_sync.create", "notification-dingtalk-approval-sync", NotificationPlatformPermissions.DingTalkApprovalSyncCreate, "登记同步", "create", 10),
        PlatformAction("notifications.dingtalk_approval_sync.retry", "notification-dingtalk-approval-sync", NotificationPlatformPermissions.DingTalkApprovalSyncRetry, "补偿重试", "retry", 20),
        PlatformAction("notifications.dingtalk_approval_sync.reconcile", "notification-dingtalk-approval-sync", NotificationPlatformPermissions.DingTalkApprovalSyncReconcile, "核验回填", "reconcile", 30),
        PlatformAction("notifications.producer_scenes.create", "notification-producer-scenes", NotificationPlatformPermissions.ProducerScenesCreate, "创建场景目录", "create", 10),
        PlatformAction("notifications.producer_scenes.update", "notification-producer-scenes", NotificationPlatformPermissions.ProducerScenesUpdate, "编辑场景目录", "update", 20),
        PlatformAction("notifications.producer_scenes.set_enabled", "notification-producer-scenes", NotificationPlatformPermissions.ProducerScenesSetEnabled, "启停场景目录", "set_enabled", 30),
        PlatformAction("notifications.quotas.create", "notification-quotas", NotificationPlatformPermissions.QuotasCreate, "创建发送配额", "create", 10),
        PlatformAction("notifications.quotas.update", "notification-quotas", NotificationPlatformPermissions.QuotasUpdate, "编辑发送配额", "update", 20),
        PlatformAction("notifications.quotas.set_enabled", "notification-quotas", NotificationPlatformPermissions.QuotasSetEnabled, "启停发送配额", "set_enabled", 30),
    ];

    private static PermissionDefinition PlatformPermission(string code, string name) =>
        new(code, name, PlatformScopes);

    private static NavigationDefinition PlatformNavigation(
        string id,
        string path,
        string title,
        string titleEn,
        int order,
        string permission) =>
        new(id, null, id, path, id, title, titleEn, "bell", order, permission);

    private static AuthorizationActionDefinition PlatformAction(
        string id,
        string navigationId,
        string permission,
        string name,
        string actionKey,
        int order) =>
        new(id, navigationId, permission, name, actionKey, order);
}
