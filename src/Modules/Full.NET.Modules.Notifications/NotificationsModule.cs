using Full.NET.Abstractions.Ids;
using Full.NET.Abstractions.Messaging;
using Full.NET.Abstractions.Time;
using Full.NET.Hosting.Api;
using Full.NET.Hosting.RateLimiting;
using Full.NET.Modularity.Modules;
using Full.NET.Modules.Identity.Contracts;
using Full.NET.Modules.Notifications.Contracts;
using Full.NET.Modules.Notifications.Configuration;
using Full.NET.Modules.Notifications.Execution;
using Full.NET.Modules.Notifications.RateLimiting;
using Full.NET.Modules.Notifications.Resources;
using Full.NET.Modules.Notifications.Serialization;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.RateLimiting;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Http.Resilience;
using Microsoft.Extensions.Options;
using OpenTelemetry.Metrics;

namespace Full.NET.Modules.Notifications;

/// <summary>
/// 通知中心模块：负责 Host 公告、站内信收件箱、渠道投递 Worker 与基于 SignalR 的实时推送。
/// </summary>
/// <remarks>
/// 模块依赖 Identity 解析用户目录，并依赖 Organization 校验机构受众；Host 与 Tenant 站内信共用一张表，作用域只来自受信会话。
/// Workflow 只作为可选事件生产者；未启用 Workflow 时通知中心仍可独立提供公告、站内信和渠道投递。
/// Delivery HostedService 只在 Worker 的 <see cref="AddBackgroundServices"/> 注册，避免 API 进程启动领取循环。
/// </remarks>
public sealed class NotificationsModule : IFullNetModule
{
    /// <summary>匿名回执入口限流策略名；按连接 IP 分区。</summary>
    internal const string ProviderReceiptRateLimitPolicy = "notifications-provider-receipts";

    /// <summary>收件端点验证码发送限流策略名。</summary>
    internal const string RecipientEndpointVerificationSendRateLimitPolicy =
        "notifications-recipient-endpoint-verification-send";

    /// <summary>收件端点验证码校验限流策略名。</summary>
    internal const string RecipientEndpointVerificationVerifyRateLimitPolicy =
        "notifications-recipient-endpoint-verification-verify";

    /// <summary>获取通知中心模块名称。</summary>
    public string Name => "Notifications";

    /// <summary>获取通知中心运行所需的模块依赖。</summary>
    public IReadOnlyCollection<string> Dependencies => ["Identity", "Organization", "Files"];

    /// <summary>获取仅用于异步提醒投影的可选事件生产者模块。</summary>
    public IReadOnlyCollection<string> OptionalContractDependencies => ["Workflow"];

    /// <summary>
    /// 注册通知中心在 API 与 Worker 共用的查询、管理、Intent 投影、渠道适配与限流/授权目录服务；
    /// 渠道适配器（SMTP/AliyunSms/DingTalk/WeCom/WeChatMiniProgram）按配置开关条件注册，未启用渠道不向 DI 注入实现。
    /// </summary>
    public void AddServices(
        IServiceCollection services,
        IConfiguration configuration)
    {
        Persistence.NotificationsLogTimelineSources.Register(services);
        RegisterRealtimeHandlers(services);
        RegisterWorkflowNotificationProjection(services);
        RegisterJobAlerts(services, configuration);
        RegisterDeliveryCore(services, configuration);
        services.TryAddEnumerable(ServiceDescriptor.Singleton<
            IConfigureOptions<RateLimiterOptions>,
            NotificationsRateLimiterPolicyConfigurator>());
        services.TryAddEnumerable(ServiceDescriptor.Singleton<
            IConfigureOptions<RateLimitPolicyErrorCodes>,
            NotificationsRateLimiterPolicyConfigurator>());
        services.TryAddEnumerable(ServiceDescriptor.Singleton<
            IAuthorizationCatalogContributor,
            NotificationsAuthorizationContributor>());
        services.TryAddEnumerable(ServiceDescriptor.Singleton<
            IErrorResourceSource,
            NotificationsErrorResourceSource>());
        services.TryAddSingleton<IClock, SystemClock>();
        services.TryAddSingleton<IIdGenerator, GuidV7IdGenerator>();
        services.TryAddScoped<Features.ManageHostAnnouncements.HostAnnouncementQueryService>();
        services.TryAddScoped<Features.ManageHostAnnouncements.HostAnnouncementAudienceValidator>();
        services.TryAddScoped<Features.ManageHostAnnouncements.HostAnnouncementManagementService>();
        services.TryAddScoped<Features.ManageHostAnnouncements.HostAnnouncementReadStatsQueryService>();
        services.TryAddScoped<Features.ManageMyHostAnnouncements.HostAnnouncementRecipientGuard>();
        services.TryAddScoped<Features.ManageMyHostAnnouncements.MyHostAnnouncementQueryService>();
        services.TryAddScoped<Features.ManageMyHostAnnouncements.MyHostAnnouncementManagementService>();
        services.TryAddScoped<Features.ManageMyInboxMessages.MyInboxQueryService>();
        services.TryAddScoped<Features.ManageMyInboxMessages.MyInboxManagementService>();
        services.TryAddScoped<Features.SendHostInboxMessages.HostInboxMessageService>();
        services.TryAddScoped<Features.SendTenantInboxMessages.TenantInboxMessageService>();
        services.TryAddScoped<Features.ProjectInboxFromIntent.InboxIntentProjectionService>();
        services.TryAddScoped<Features.ManageTemplates.NotificationTemplateService>();
        services.TryAddScoped<Features.ManageTemplates.NotificationTemplateSelector>();
        services.TryAddScoped<Features.CreateNotificationIntents.NotificationIntentService>();
        services.TryAddScoped<Features.CreateNotificationIntents.NotificationLifecycleService>();
        services.TryAddScoped<INotificationIntentDeliveryDirectory, Features.ReadIntentDelivery.NotificationIntentDeliveryDirectory>();
        services.TryAddScoped<Features.IntentAttachments.NotificationIntentAttachmentCoordinator>();
        services.TryAddScoped<Execution.NotificationAttachmentLoader>();
        services.TryAddEnumerable(ServiceDescriptor.Scoped<
            Full.NET.Modules.Files.Contracts.IHostFileReferenceClaimProbe,
            Features.IntentAttachments.NotificationIntentAttachmentProbe>());
        services.TryAddScoped<Features.ManageProviderProfiles.NotificationProviderProfileService>();
        services.TryAddScoped<Features.ManageBindings.NotificationBindingService>();
        services.TryAddScoped<Features.ManageDeliveries.NotificationDeliveryService>();
        services.TryAddScoped<Features.ManagePreferences.NotificationPreferenceService>();
        services.TryAddScoped<Features.ManageProducerScenes.NotificationProducerSceneService>();
        services.TryAddScoped<Features.ManageQuotas.NotificationQuotaService>();
        services.TryAddScoped<Features.ReceiveProviderReceipts.NotificationReceiptProcessor>();
        services.TryAddSingleton<Providers.INotificationProviderTypeCatalog, Providers.NotificationProviderTypeCatalog>();
        services.TryAddScoped<Features.ManageRecipientEndpoints.RecipientEndpointStore>();
        services.TryAddScoped<Features.VerifyRecipientEndpoints.RecipientEndpointVerificationService>();
        services.TryAddScoped<Features.VerifyRecipientEndpoints.IRecipientEndpointVerificationMailSender,
            Features.VerifyRecipientEndpoints.SmtpRecipientEndpointVerificationMailSender>();
        services.TryAddScoped<Features.VerifyRecipientEndpoints.IRecipientEndpointVerificationSmsSender,
            Features.VerifyRecipientEndpoints.AliyunSmsRecipientEndpointVerificationSender>();
        services.AddScoped<IIdentityChallengeDeliveryPort,
            Features.SendIdentityChallenge.IdentityChallengeDeliveryPort>();
        services.ConfigureHttpJsonOptions(options =>
            options.SerializerOptions.TypeInfoResolverChain.Insert(
                0,
                NotificationsJsonSerializerContext.Default));
#if FULLNET_AOT_COMPILE
        new Persistence.NotificationsDapperAotMaterializerContributor()
            .RegisterMaterializers(new global::Full.NET.Data.Dapper.DapperAotMaterializerRegistrar());
#endif
    }

    /// <summary>
    /// 注册 Worker 修复 Notifications 实时投递与 Delivery 领取循环所需的最小后台能力。
    /// </summary>
    public void AddBackgroundServices(
        IServiceCollection services,
        IConfiguration configuration)
    {
#if FULLNET_AOT_COMPILE
        new Persistence.NotificationsDapperAotMaterializerContributor()
            .RegisterMaterializers(
                new global::Full.NET.Data.Dapper.DapperAotMaterializerRegistrar());
#endif
        RegisterRealtimeHandlers(services);
        RegisterWorkflowNotificationProjection(services);
        RegisterJobAlerts(services, configuration);
        RegisterDeliveryCore(services, configuration);
        services.AddOptions<NotificationDeliveryWorkerOptions>()
            .Bind(configuration.GetSection(NotificationDeliveryWorkerOptions.SectionName))
            .ValidateOnStart();
        services.AddHostedService<NotificationDeliveryHostedProcessor>();
        services
            .AddOpenTelemetry()
            .WithMetrics(metrics =>
                metrics.AddMeter(NotificationDeliveryTelemetry.MeterName));
        if (configuration.GetValue<bool>("Notifications:Providers:DingTalk:Enabled")
            && configuration.GetValue<bool>("Notifications:Providers:DingTalk:Workflow:Enabled"))
        {
            services.AddHostedService<Features.ManageDingTalkApprovalSync.DingTalkApprovalSyncHostedProcessor>();
        }
    }

    /// <summary>映射 Notifications 模块全部受保护和公开 HTTP 路由。</summary>
    /// <param name="endpoints">应用程序路由构建器。</param>
    public void MapEndpoints(IEndpointRouteBuilder endpoints)
    {
        Features.ManageHostAnnouncements.Endpoint.Map(endpoints);
        Features.ManageMyHostAnnouncements.Endpoint.Map(endpoints);
        Features.ManageMyInboxMessages.Endpoint.Map(endpoints);
        Features.SendHostInboxMessages.Endpoint.Map(endpoints);
        Features.SendTenantInboxMessages.Endpoint.Map(endpoints);
        Features.ManageTemplates.Endpoint.Map(endpoints);
        Features.CreateNotificationIntents.Endpoint.Map(endpoints);
        Features.ManageProviderProfiles.Endpoint.Map(endpoints);
        Features.ManageBindings.Endpoint.Map(endpoints);
        Features.ManageDeliveries.Endpoint.Map(endpoints);
        Features.ReceiveProviderReceipts.Endpoint.Map(endpoints);
        Features.ManagePreferences.Endpoint.Map(endpoints);
        Features.ManageProducerScenes.Endpoint.Map(endpoints);
        Features.ManageQuotas.Endpoint.Map(endpoints);
        Features.ManageRecipientEndpoints.Endpoint.Map(endpoints);
        Features.VerifyRecipientEndpoints.Endpoint.Map(endpoints);
        // 可选适配能力的路由、服务和轮询入口必须使用相同开关，避免禁用时仍推断不存在的 DI 参数。
        var configuration = endpoints.ServiceProvider.GetRequiredService<IConfiguration>();
        if (configuration.GetValue<bool>("Notifications:Providers:DingTalk:Enabled")
            && configuration.GetValue<bool>("Notifications:Providers:DingTalk:Workflow:Enabled"))
        {
            Features.ManageDingTalkApprovalSync.Endpoint.Map(endpoints);
        }
        if (configuration.GetValue<bool>("Notifications:Providers:WeChatMiniProgram:Enabled"))
        {
            Features.ManageWeChatMiniProgramBindings.Endpoint.Map(endpoints);
        }
    }

    private static void RegisterRealtimeHandlers(IServiceCollection services)
    {
#if FULLNET_AOT_COMPILE
        new Persistence.NotificationsDapperAotMaterializerContributor()
            .RegisterMaterializers(
                new global::Full.NET.Data.Dapper.DapperAotMaterializerRegistrar());
#endif
        services.TryAddScoped<NotificationRealtimeDelivery>();
        services.TryAddEnumerable(ServiceDescriptor.Scoped<
            IIntegrationEventHandler,
            AnnouncementPublishedRealtimeHandler>());
        services.TryAddEnumerable(ServiceDescriptor.Scoped<
            IIntegrationEventHandler,
            InboxMessageReceivedRealtimeHandler>());
        services.TryAddEnumerable(ServiceDescriptor.Scoped<
            IIntegrationEventHandler,
            InboxReadStateChangedRealtimeHandler>());
    }

    /// <summary>始终保留历史消息处理器，仅在显式配置安全路由时启用生产端。</summary>
    private static void RegisterJobAlerts(IServiceCollection services, IConfiguration configuration)
    {
        services.TryAddEnumerable(ServiceDescriptor.Scoped<IIntegrationEventHandler, Features.JobFailureHandler>());
        var section = configuration.GetSection("Jobs:FailureNotifications");
        if (!section.GetValue<bool>("Enabled")) return;
        var ids = section.GetSection("RecipientUserIds").GetChildren().Select(item =>
            Guid.TryParse(item.Value, out var id) ? id : Guid.Empty).Distinct().ToArray();
        var channels = new[] { "inbox", "email" }.Where(key => section.GetValue<bool>(key)).ToArray();
        if (ids.Length is 0 or > 10 || ids.Contains(Guid.Empty) || channels.Length == 0)
            throw new InvalidOperationException("Jobs:FailureNotifications requires 1-10 Host user IDs and an inbox or email channel.");
        services.TryAddSingleton(new Features.JobFailureRoute(ids, channels));
        services.TryAddScoped<IJobFailureNotificationPublisher, Features.JobFailurePublisher>();
    }

    /// <summary>注册 Workflow 可靠提醒事件的 Intent/Inbox 投影闭包。</summary>
    private static void RegisterWorkflowNotificationProjection(IServiceCollection services)
    {
        services.TryAddSingleton<Providers.INotificationProviderTypeCatalog, Providers.NotificationProviderTypeCatalog>();
        services.TryAddScoped<Features.ProjectInboxFromIntent.InboxIntentProjectionService>();
        services.TryAddScoped<Features.CreateNotificationIntents.NotificationRecipientDirectoryResolver>();
        services.TryAddScoped<Features.ManageTemplates.NotificationTemplateSelector>();
        services.TryAddScoped<Features.CreateNotificationIntents.NotificationIntentService>();
        services.TryAddScoped<INotificationIntentDeliveryDirectory, Features.ReadIntentDelivery.NotificationIntentDeliveryDirectory>();
        services.TryAddScoped<Features.IntentAttachments.NotificationIntentAttachmentCoordinator>();
        services.TryAddScoped<Execution.NotificationAttachmentLoader>();
        services.TryAddEnumerable(ServiceDescriptor.Scoped<
            Full.NET.Modules.Files.Contracts.IHostFileReferenceClaimProbe,
            Features.IntentAttachments.NotificationIntentAttachmentProbe>());
        services.TryAddScoped<Features.ProjectWorkflowNotifications.WorkflowNotificationTemplateProvisioner>();
        services.TryAddScoped<Features.ProjectWorkflowNotifications.WorkflowNotificationProducerSceneProvisioner>();
        services.TryAddScoped<Features.ProjectWorkflowNotifications.WorkflowNotificationProjectionService>();
        services.TryAddEnumerable(ServiceDescriptor.Scoped<IIntegrationEventHandler,
            Features.ProjectWorkflowNotifications.WorkflowActivityListenerIntegrationEventHandler>());
        services.TryAddEnumerable(ServiceDescriptor.Scoped<IIntegrationEventHandler,
            Features.ProjectWorkflowNotifications.WorkflowAssignmentListenerIntegrationEventHandler>());
        services.TryAddEnumerable(ServiceDescriptor.Scoped<IIntegrationEventHandler,
            Features.ProjectWorkflowNotifications.WorkflowManualReminderIntegrationEventHandler>());
        services.TryAddEnumerable(ServiceDescriptor.Scoped<
            IIntegrationEventHandler,
            Features.ProjectWorkflowNotifications.WorkflowTodoAssignedIntegrationEventHandler>());
        services.TryAddEnumerable(ServiceDescriptor.Scoped<
            IIntegrationEventHandler,
            Features.ProjectWorkflowNotifications.WorkflowTodoReminderRequestedIntegrationEventHandler>());
        services.TryAddEnumerable(ServiceDescriptor.Scoped<
            IIntegrationEventHandler,
            Features.ProjectWorkflowNotifications.WorkflowTodoEscalationRequestedIntegrationEventHandler>());
        services.TryAddEnumerable(ServiceDescriptor.Scoped<
            Full.NET.Modules.Workflow.Contracts.IWorkflowInstanceCompletedSink,
            Features.ProjectWorkflowNotifications.WorkflowInstanceCompletedNotificationSink>());
        services.TryAddEnumerable(ServiceDescriptor.Scoped<
            Full.NET.Modules.Workflow.Contracts.IWorkflowInstanceRejectedSink,
            Features.ProjectWorkflowNotifications.WorkflowInstanceRejectedNotificationSink>());
        services.TryAddEnumerable(ServiceDescriptor.Scoped<
            Full.NET.Modules.Workflow.Contracts.IWorkflowInstanceCancelledSink,
            Features.ProjectWorkflowNotifications.WorkflowInstanceCancelledNotificationSink>());
    }

    /// <summary>
    /// API 与 Worker 共用 BatchProcessor/Options 默认值；HostedService 与配置绑定只在 Worker 入口追加。
    /// </summary>
    private static void RegisterDeliveryCore(
        IServiceCollection services,
        IConfiguration configuration)
    {
        services.AddOptions<NotificationDeliveryWorkerOptions>();
        services.TryAddEnumerable(ServiceDescriptor.Singleton<
            IValidateOptions<NotificationDeliveryWorkerOptions>,
            NotificationDeliveryWorkerOptionsValidator>());
        services.TryAddScoped<NotificationDeliveryBatchProcessor>();
        services.TryAddScoped<Execution.NotificationQuotaGovernor>();
        services.TryAddScoped<Features.IntentAttachments.NotificationIntentAttachmentCoordinator>();
        services.TryAddScoped<Execution.NotificationAttachmentLoader>();
        services.TryAddScoped<Features.ReceiveProviderReceipts.NotificationReceiptProcessor>();
        services.TryAddScoped<Features.ManageDeliveries.NotificationDeliveryService>();
        services.TryAddSingleton<IClock, SystemClock>();
        services.TryAddSingleton<IIdGenerator, GuidV7IdGenerator>();
        services.TryAddSingleton<Domain.NotificationRecipientEndpointProtector>();
        if (configuration.GetValue<bool>("Notifications:Providers:Smtp:Enabled"))
        {
            services.TryAddSingleton<Providers.Smtp.INotificationSecretResolver,
                Providers.Smtp.EnvironmentNotificationSecretResolver>();
            services.TryAddSingleton<Providers.Smtp.ISmtpMailTransport,
                Providers.Smtp.MailKitSmtpTransport>();
            services.TryAddEnumerable(ServiceDescriptor.Singleton<
                Providers.INotificationProviderAdapter,
                Providers.Smtp.SmtpNotificationProviderAdapter>());
        }

        if (configuration.GetValue<bool>("Notifications:Providers:AliyunSms:Enabled"))
        {
            services.TryAddSingleton<Providers.Smtp.INotificationSecretResolver,
                Providers.Smtp.EnvironmentNotificationSecretResolver>();
            RegisterProviderHttpClients(services, Providers.AliyunSms.HttpAliyunSmsTransport.HttpClientName);
            services.TryAddSingleton<Providers.AliyunSms.IAliyunSmsTransport,
                Providers.AliyunSms.HttpAliyunSmsTransport>();
            services.TryAddEnumerable(ServiceDescriptor.Singleton<
                Providers.INotificationProviderAdapter,
                Providers.AliyunSms.AliyunSmsNotificationProviderAdapter>());
            services.TryAddEnumerable(ServiceDescriptor.Singleton<
                Providers.INotificationReceiptVerifier,
                Providers.AliyunSms.AliyunSmsReceiptVerifier>());
        }

        if (configuration.GetValue<bool>("Notifications:Providers:DingTalk:Enabled"))
        {
            services.TryAddSingleton<Providers.Smtp.INotificationSecretResolver,
                Providers.Smtp.EnvironmentNotificationSecretResolver>();
            RegisterProviderHttpClients(services,
                Providers.DingTalk.HttpDingTalkTransport.HttpClientName,
                Providers.DingTalk.HttpDingTalkTransport.LookupHttpClientName);
            services.TryAddSingleton<Providers.DingTalk.IDingTalkTransport,
                Providers.DingTalk.HttpDingTalkTransport>();
            services.TryAddSingleton<Providers.DingTalk.DingTalkAccessTokenCache>();
            services.TryAddEnumerable(ServiceDescriptor.Singleton<
                Providers.INotificationProviderAdapter,
                Providers.DingTalk.DingTalkNotificationProviderAdapter>());
            services.TryAddEnumerable(ServiceDescriptor.Singleton<
                Providers.INotificationReceiptVerifier,
                Providers.DingTalk.DingTalkReceiptVerifier>());
            if (configuration.GetValue<bool>("Notifications:Providers:DingTalk:Workflow:Enabled"))
            {
                services.AddOptions<DingTalkApprovalSyncOptions>()
                    .Bind(configuration.GetSection(DingTalkApprovalSyncOptions.SectionName))
                    .ValidateOnStart();
                services.TryAddEnumerable(ServiceDescriptor.Singleton<
                    IValidateOptions<DingTalkApprovalSyncOptions>,
                    DingTalkApprovalSyncOptionsValidator>());
                services.TryAddSingleton<Features.ManageDingTalkApprovalSync.DingTalkApprovalPollCursor>();
                services.TryAddScoped<Features.ManageDingTalkApprovalSync.DingTalkApprovalSyncService>();
                services.TryAddSingleton<Features.ManageDingTalkApprovalSync.DingTalkApprovalSyncCallbackVerifier>();
            }
        }

        if (configuration.GetValue<bool>("Notifications:Providers:WeCom:Enabled"))
        {
            services.TryAddSingleton<Providers.Smtp.INotificationSecretResolver,
                Providers.Smtp.EnvironmentNotificationSecretResolver>();
            RegisterProviderHttpClients(services,
                Providers.WeCom.HttpWeComTransport.HttpClientName,
                Providers.WeCom.HttpWeComTransport.LookupHttpClientName);
            services.TryAddSingleton<Providers.WeCom.IWeComTransport,
                Providers.WeCom.HttpWeComTransport>();
            services.TryAddSingleton<Providers.WeCom.WeComAccessTokenCache>();
            services.TryAddEnumerable(ServiceDescriptor.Singleton<
                Providers.INotificationProviderAdapter,
                Providers.WeCom.WeComNotificationProviderAdapter>());
        }

        if (configuration.GetValue<bool>("Notifications:Providers:WeChatMiniProgram:Enabled"))
        {
            services.TryAddSingleton<Providers.Smtp.INotificationSecretResolver,
                Providers.Smtp.EnvironmentNotificationSecretResolver>();
            RegisterProviderHttpClients(services,
                Providers.WeChatMiniProgram.HttpWeChatMiniProgramTransport.HttpClientName,
                Providers.WeChatMiniProgram.HttpWeChatMiniProgramTransport.LookupHttpClientName);
            services.TryAddSingleton<Providers.WeChatMiniProgram.IWeChatMiniProgramTransport,
                Providers.WeChatMiniProgram.HttpWeChatMiniProgramTransport>();
            services.TryAddSingleton<Providers.WeChatMiniProgram.WeChatMiniProgramAccessTokenCache>();
            services.TryAddEnumerable(ServiceDescriptor.Singleton<
                Providers.INotificationProviderAdapter,
                Providers.WeChatMiniProgram.WeChatMiniProgramNotificationProviderAdapter>());
            services.TryAddScoped<Features.ManageWeChatMiniProgramBindings.WeChatMiniProgramBindingService>();
        }
    }

    /// <summary>发送和一次性凭据交换不由宿主策略重发，令牌获取与状态查询保留原有韧性策略。</summary>
    private static void RegisterProviderHttpClients(IServiceCollection services, string singleAttemptClient, string? lookupClient = null)
    {
        if (lookupClient is not null)
            services.AddHttpClient(lookupClient, ConfigureTimeout);

        services.AddHttpClient(singleAttemptClient, ConfigureTimeout)
            .ConfigureAdditionalHttpMessageHandlers(static (handlers, _) =>
            {
                // 结果未知时由投递状态机决定后续动作，宿主策略不能先重放一次外部操作。
                for (var index = handlers.Count - 1; index >= 0; index--)
                {
                    if (handlers[index] is not ResilienceHandler handler) continue;
                    handlers.RemoveAt(index);
                    handler.Dispose();
                }
            });

        static void ConfigureTimeout(HttpClient client) => client.Timeout = TimeSpan.FromSeconds(30);
    }
}
