// Identity 模块宿主入口；注册认证、OIDC、账户、导航、会话与数据保留。
using Full.NET.Abstractions.Ids;
using Full.NET.Abstractions.Messaging;
using Full.NET.Abstractions.Time;
using Full.NET.Data.Dapper;
using Full.NET.Messaging.Abstractions;
using Full.NET.Hosting.Security;
using Full.NET.Modularity.Modules;
using Full.NET.Modules.Identity.Authorization;
using Full.NET.Modules.Identity.Configuration;
using Full.NET.Modules.Identity.Contracts;
using Full.NET.Modules.Files.Contracts;
using Full.NET.Modules.Identity.DependencyInjection;
using Full.NET.Modules.Identity.Domain;
using Full.NET.Modules.Identity.Features.Bootstrap;
using Full.NET.Modules.Identity.Features.AccountChallenges;
using Full.NET.Modules.Identity.Features.ManageHostMenus;
using Full.NET.Modules.Identity.Features.OrganizationUnitProjection;
using Full.NET.Modules.Identity.Middleware;
using Full.NET.Modules.Identity.Retention;
using Full.NET.Modules.Identity.Security;
using Full.NET.Modules.Identity.Seeding;
using Full.NET.Seeding.Abstractions;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Options;
using IdentityUser = Full.NET.Modules.Identity.Domain.IdentityUser;

namespace Full.NET.Modules.Identity;

/// <summary>
/// Identity 业务模块入口。负责宿主侧与租户侧的认证/授权体系、会话管理、
/// 导航菜单、用户与角色管理、API Key 凭据、签名认证以及 TOTP 强认证等核心身份能力。
/// </summary>
public sealed class IdentityModule : IFullNetModule
{
    /// <summary>
    /// 匿名会话轮换与退出共享的限流策略，避免攻击者绕过登录限流持续消耗密码学与数据库资源。
    /// </summary>
    internal const string SessionMutationRateLimitPolicy = "identity-session-mutation";

    /// <summary>开放接口签名认证限流策略。</summary>
    internal const string SignatureAuthenticationRateLimitPolicy = "identity-signature-auth";

    /// <summary>
    /// 浏览器管理端使用的精确来源 CORS 策略名称。
    /// </summary>
    public const string BrowserCorsPolicy = IdentityBrowserCorsPolicy.Name;

    /// <summary>模块名称，固定为 Identity，用于模块目录与依赖解析。</summary>
    public string Name => "Identity";

    /// <summary>Identity 是依赖图根模块，不声明硬依赖以免与 Files 头像引用形成环。</summary>
    public IReadOnlyCollection<string> Dependencies => [];

    /// <summary>用户头像与签名通过 Files 合同读写；Files 未启用时自助资料媒体能力不可用。</summary>
    public IReadOnlyCollection<string> OptionalContractDependencies => ["Files"];

    /// <summary>
    /// 注册 Identity 模块的 HTTP 宿主服务：迁移/选项校验、认证/OIDC、认证事件保留、
    /// 授权、领域服务、HTTP 策略与机构单元投影；AOT 编译时注册 Dapper 物化器。
    /// </summary>
    public void AddServices(
        IServiceCollection services,
        IConfiguration configuration)
    {
        Persistence.IdentityLogTimelineSources.Register(services);
        AddMigrationServices(services, configuration);
        services.AddIdentityAuthentication(configuration);
        services.AddIdentityOidc(configuration);
        services.AddIdentityBrowser(configuration);
        services.AddAuthenticationEventRetention(configuration);
        services.AddIdentityAuthorization(configuration);
        services.AddIdentityDomainServices(configuration);
        services.AddIdentityHttpPolicies(configuration);
        AddOrganizationUnitProjection(services);
        AddBackgroundServicesCore(services, configuration, workerHost: false);
#if FULLNET_AOT_COMPILE
        new Persistence.IdentityDapperAotMaterializerContributor()
            .RegisterMaterializers(new DapperAotMaterializerRegistrar());
#endif
    }

    /// <summary>
    /// 注册 Migrator 最小闭包：Identity 与签名认证选项校验、时钟/ID 生成器、密码哈希、
    /// 引导服务与宿主管理员/导航目录种子贡献者。
    /// </summary>
    public void AddMigrationServices(
        IServiceCollection services,
        IConfiguration configuration)
    {
#if FULLNET_AOT_COMPILE
        Persistence.IdentityDapperAotMaterializerContributor.RegisterMigrationMaterializers(new DapperAotMaterializerRegistrar());
#endif
        services.AddIdentityOidcPersistence(configuration);
        // 种子贡献者在模块迁移入口显式登记，分发清单无需推测持久化辅助方法的调用图。
        if (configuration.GetValue<bool>("Identity:Oidc:Enable"))
            services.TryAddEnumerable(ServiceDescriptor.Scoped<IDataSeedContributor, IdentityOidcClientSeedContributor>());
        services.AddOptions<IdentityOptions>()
            .Bind(configuration.GetSection(IdentityOptions.SectionName))
            .ValidateOnStart();
        services.TryAddEnumerable(ServiceDescriptor.Singleton<
            IValidateOptions<IdentityOptions>,
            IdentityOptionsValidator>());
        services.AddOptions<SignatureAuthenticationOptions>()
            .Bind(configuration.GetSection(SignatureAuthenticationOptions.SectionName))
            .ValidateOnStart();
        services.TryAddEnumerable(ServiceDescriptor.Singleton<
            IValidateOptions<SignatureAuthenticationOptions>,
            SignatureAuthenticationOptionsValidator>());
        services.TryAddSingleton<IClock, Abstractions.Time.SystemClock>();
        services.TryAddSingleton<IIdGenerator, GuidV7IdGenerator>();
        services.TryAddScoped<
            Microsoft.AspNetCore.Identity.IPasswordHasher<IdentityUser>,
            Microsoft.AspNetCore.Identity.PasswordHasher<IdentityUser>>();
        services.TryAddScoped<IIdentityBootstrapService, IdentityBootstrapService>();
        // 迁移宿主也会解析租户种子编排；默认角色初始化只依赖数据服务。
        services.TryAddScoped<Features.Bootstrap.TenantDefaultRoleInitializer>();
        services.TryAddScoped<ITenantDefaultRoleInitializer>(provider =>
            provider.GetRequiredService<Features.Bootstrap.TenantDefaultRoleInitializer>());
        AddHostNavigationCatalogSeedClosure(services);
        services.TryAddEnumerable(ServiceDescriptor.Scoped<
            IDataSeedContributor,
            HostAdministratorSeedContributor>());
        services.TryAddEnumerable(ServiceDescriptor.Scoped<
            IDataSeedContributor,
            BootstrapAdminTenantMembershipSeedContributor>());
        services.TryAddEnumerable(ServiceDescriptor.Scoped<
            IDataSeedContributor,
            DevelopmentBootstrapAdminTenantMembershipSeedContributor>());
        services.TryAddEnumerable(ServiceDescriptor.Scoped<
            IDataSeedContributor,
            HostNavigationCatalogSeedContributor>());
    }

    /// <summary>
    /// 为 Migrator Seed 注册导航目录同步所需的最小闭包，避免拉起完整 HTTP/认证运行时。
    /// </summary>
    private static void AddHostNavigationCatalogSeedClosure(IServiceCollection services)
    {
        services.TryAddEnumerable(ServiceDescriptor.Singleton<
            IAuthorizationCatalogContributor,
            IdentityAuthorizationContributor>());
        services.TryAddSingleton(provider => AuthorizationCatalog.Create(
            provider.GetServices<IAuthorizationCatalogContributor>()));
        services.TryAddScoped<HostNavigationCatalogSyncService>();
    }

    /// <summary>
    /// 映射 Identity 模块全部 HTTP 端点：OIDC 授权/令牌/用户信息/会话、会话认证、自助资料、
    /// 导航与授权树、宿主用户/角色/菜单/API Key、租户成员、LDAP/OAuth 等。
    /// </summary>
    public void MapEndpoints(IEndpointRouteBuilder endpoints)
    {
        var configuration = endpoints.ServiceProvider.GetRequiredService<IConfiguration>();
        var oidcOptions = configuration.GetSection(IdentityOidcOptions.SectionName)
            .Get<IdentityOidcOptions>() ?? new IdentityOidcOptions();
        var browserOptions = configuration.GetSection(IdentityBrowserOptions.SectionName)
            .Get<IdentityBrowserOptions>() ?? new IdentityBrowserOptions();
        if (oidcOptions.Enable)
        {
            Features.OidcAuthorization.Endpoint.Map(endpoints, oidcOptions);
            Features.OidcToken.Endpoint.Map(endpoints, oidcOptions);
            Features.OidcUserInfo.Endpoint.Map(endpoints, oidcOptions);
            Features.OidcSession.Endpoint.Map(endpoints, oidcOptions);
            Features.OidcEndSession.Endpoint.Map(endpoints);
            Features.OidcAccountRecovery.Endpoint.Map(endpoints);
            Features.BrowserSession.Endpoint.Map(endpoints, browserOptions);
            Features.ManageOidcClients.Endpoint.Map(endpoints);
            Features.ManageOidcLogoutDeliveries.Endpoint.Map(endpoints);
            Features.ManageOidcAuthorizations.Endpoint.Map(endpoints);
            Features.MyOidcAuthorizations.Endpoint.Map(endpoints);
            Features.ManageOidcSigningKeys.Endpoint.Map(endpoints);
        }

        var group = endpoints.MapGroup("/api/v1/auth").WithTags("IdentityAuthSession");
        if (!browserOptions.Enable)
        {
            Features.Login.Endpoint.Map(group);
            Features.RefreshSession.Endpoint.Map(group);
        }
        Features.Logout.Endpoint.Map(group);
        Features.RegisterAccount.Endpoint.Map(group);
        Features.RegisterAccount.SendEmailChallengeEndpoint.Map(group);
        Features.RecoverAccount.Endpoint.Map(group);
        Features.RegistrationInvitations.Endpoint.Map(group);
        Features.GetCurrentUser.Endpoint.Map(endpoints);
        Features.UpdateLocale.Endpoint.Map(endpoints);
        if (!browserOptions.Enable) Features.ChangePassword.Endpoint.Map(endpoints);
        Features.SelfServiceProfile.GetEndpoint.Map(endpoints);
        Features.SelfServiceProfile.UpdateEndpoint.Map(endpoints);
        Features.SelfServiceProfile.MediaEndpoints.Map(endpoints);
        Features.GetNavigation.Endpoint.Map(endpoints);
        Features.GetAuthorizationTree.Endpoint.Map(endpoints);
        Features.ManageSuperAdministrators.Endpoint.Map(endpoints);
        Features.ManageTotp.Endpoint.Map(endpoints);
        Features.ManageMfaRecoveryCodes.Endpoint.Map(endpoints);
        Features.ManageHostUsers.Endpoint.Map(endpoints);
        Features.ManageHostRoles.Endpoint.Map(endpoints);
        Features.ManageHostRoleFieldGrants.Endpoint.Map(endpoints);
        Features.ManageHostMenus.Endpoint.Map(endpoints);
        Features.ManageHostOnlineSessions.Endpoint.Map(endpoints);
        Features.QueryAuthenticationEvents.Endpoint.Map(endpoints);
        Features.ManageHostApiKeys.Endpoint.Map(endpoints);
        Features.ManageOpenAccessClients.Endpoint.Map(endpoints);
        Features.ManageRegistrationPolicy.Endpoint.Map(endpoints);
        Features.ManageRegistrationWays.Endpoint.Map(endpoints);
        Features.ManageTenantMembers.Endpoint.Map(endpoints);
        Features.ManageTenantOwnership.Endpoint.Map(endpoints);
        Features.AcceptTenantInvitation.Endpoint.Map(endpoints);
        Features.ManageMyTenantInvitations.Endpoint.Map(endpoints);
        Features.MyTenantRegistrations.Endpoint.Map(endpoints);
        Features.ManageLdapConnections.Endpoint.Map(endpoints);
        Features.ManageOAuthProviders.Endpoint.Map(endpoints);
        if (!browserOptions.Enable) Features.OAuthFlow.Endpoint.Map(endpoints);
        Features.ManageOAuthLinks.Endpoint.Map(endpoints);
        Features.PublicRegistrationWays.Endpoint.Map(endpoints);
        Features.QueryHostModuleCatalog.Endpoint.Map(endpoints);
        Features.QueryHostModuleSelection.Endpoint.Map(endpoints);
        Features.GetHostDashboardSummary.Endpoint.Map(endpoints);
        Features.OrganizationUnitProjection.Endpoint.Map(endpoints);
    }

    /// <inheritdoc />
    public void UseModuleMiddleware(IApplicationBuilder app, ModulePipelineStage stage)
    {
        if (stage == ModulePipelineStage.BeforeExceptionHandler)
        {
            app.UseMiddleware<LogCorrelationMiddleware>();
        }

        if (stage == ModulePipelineStage.BeforeAuthentication)
        {
            app.UseMiddleware<Middleware.IdentityOidcHostContextMiddleware>();
            app.UseMiddleware<Middleware.IdentityBrowserMiddleware>();
        }

        if (stage == ModulePipelineStage.BeforeAuthorization)
        {
            app.UseMiddleware<PasswordChangeRequiredMiddleware>();
        }
    }

    /// <summary>注册 Worker 消费机构单元投影事件所需的最小后台能力。</summary>
    public void AddBackgroundServices(
        IServiceCollection services,
        IConfiguration configuration) =>
        AddBackgroundServicesCore(services, configuration, workerHost: true);

    private static void AddBackgroundServicesCore(
        IServiceCollection services,
        IConfiguration configuration,
        bool workerHost)
    {
#if FULLNET_AOT_COMPILE
        new Persistence.IdentityDapperAotMaterializerContributor()
            .RegisterMaterializers(
                new global::Full.NET.Data.Dapper.DapperAotMaterializerRegistrar());
#endif
        RegisterOrganizationUnitChangedTopic(services);
        services.AddIdentityOidcLogout(configuration, workerHost);
        services.TryAddScoped<Features.TenantSeatOperations.TenantSeatOperationProcessor>();
        services.TryAddScoped<Features.AcceptTenantInvitation.ITenantInvitationGrantorAuthority, Features.AcceptTenantInvitation.TenantInvitationGrantorAuthority>();
        services.TryAddScoped<ITenantMemberSeatQuotaPort, Features.AcceptTenantInvitation.NullTenantMemberSeatQuotaPort>();
        AddOrganizationUnitProjection(services);
        // Workflow 通知事件必须按可信 Host/Tenant 作用域批量校验收件人，只注册所需目录而不装配完整 HTTP 身份域。
        services.AddNotificationRecipientDirectories();
        services.TryAddScoped<OrganizationUserUnitChangedIntegrationEventHandler>();
        services.TryAddEnumerable(ServiceDescriptor.Scoped<IIntegrationEventHandler, OrganizationUserUnitChangedIntegrationEventHandler>());
        services.TryAddScoped<OrganizationUnitChangedIntegrationEventHandler>();
        services.TryAddEnumerable(ServiceDescriptor.Scoped<
            IIntegrationEventHandler,
            OrganizationUnitChangedIntegrationEventHandler>());
        // 显式 Kafka 订阅：只有试点流才会被注册，不能把所有 legacy handler
        // 自动包装为订阅——避免未验证链路的业务事件被 CDC/Kafka 误消费。
        services.TryAddEnumerable(ServiceDescriptor.Scoped<
            IIntegrationEventSubscription,
            OrganizationUnitChangedKafkaSubscription>());
        services.TryAddEnumerable(ServiceDescriptor.Scoped<
            IHostFileReferenceClaimProbe,
            Features.HostFileReferences.IdentityUserProfileMediaReferenceProbe>());
        services.TryAddEnumerable(ServiceDescriptor.Scoped<IIntegrationEventHandler,
            Features.HostFileReferences.IdentityProfileMediaUnboundIntegrationEventHandler>());
        services.TryAddEnumerable(ServiceDescriptor.Singleton<
            IIntegrationEventHandlerRegistry,
            global::Full.NET.Generated.IntegrationEventHandlerRegistry>());
        services.TryAddSingleton<IClock, SystemClock>();
        services.AddHttpContextAccessor();
        services.TryAddScoped<HttpRequestAuthorityMemo>();
        // 后台组织归属业务服务使用静态数据范围契约，不引入 HTTP 授权中间件。
        services.TryAddSingleton<DataScope.RoleDataScopeProjection>();
        services.TryAddScoped<Contracts.IUserDataScopeResolver, DataScope.UserDataScopeResolver>();
        services.TryAddSingleton<Contracts.IDataScopeSqlFilterBuilder, DataScope.DataScopeSqlFilterBuilder>();
        // Worker 后台授权与工具执行依赖权限快照，但不装配完整 HTTP 授权中间件栈。
        services.TryAddEnumerable(ServiceDescriptor.Singleton<
            IAuthorizationCatalogContributor,
            IdentityAuthorizationContributor>());
        services.TryAddSingleton(provider => AuthorizationCatalog.Create(
            provider.GetServices<IAuthorizationCatalogContributor>()));
        services.TryAddSingleton<PermissionClaimEvaluator>();
        services.TryAddSingleton<IIdentityPermissionEvaluator>(provider => provider.GetRequiredService<PermissionClaimEvaluator>());
        services.TryAddScoped<IPermissionSnapshotReader, PermissionSnapshotReader>();
        services.AddHostUserDirectory();
        services.TryAddScoped<HostUsers.HostUserSelectionDirectory>();
        services.TryAddScoped<IHostUserSelectionDirectory>(provider =>
            provider.GetRequiredService<HostUsers.HostUserSelectionDirectory>());
        services.TryAddScoped<IIdentityRoleMemberDirectory, Workflow.WorkflowRoleMemberDirectory>();
        // FAQ 后台核证当前原会话的完整角色授予，只公开既有只读目录。
        services.TryAddScoped<IActiveRoleDirectory, Roles.ActiveRoleDirectory>();
        services.TryAddScoped<Contracts.IBackgroundSessionBindingValidator, BackgroundSessionBindingValidator>();
        services.TryAddScoped<IdentityTenantResourceAccess>();
        services.TryAddScoped<Contracts.IBackgroundSessionAuthorization, BackgroundSessionAuthorization>();
        services.AddIdentityDataScope();
        if (workerHost)
        {
            // 由宿主装配边界决定后台清理归属，不能依赖监控模块的角色配置。
            services.AddIdentityOidcRetentionBackgroundService(configuration);
            services.AddHostedService<Features.TenantSeatOperations.TenantSeatRecoveryWorker>();
            services.AddHostedService<Retention.IdentityEphemeralStateRetentionHostedService>();
            services.AddAuthenticationEventRetentionBackgroundService(configuration);
            services.AddAccountChallengeReconciliation(configuration);
        }
    }

    private static void AddOrganizationUnitProjection(IServiceCollection services)
    {
        services.TryAddScoped<OrganizationUnitProjectionWriter>();
        services.TryAddScoped<OrganizationUnitProjectionDirectory>();
        services.TryAddScoped<IOrganizationUnitProjectionDirectory>(provider =>
            provider.GetRequiredService<OrganizationUnitProjectionDirectory>());
        services.TryAddScoped<OrganizationUnitProjectionBackfillService>();
        services.TryAddScoped<OrganizationUnitProjectionReconciliationService>();
    }

    internal static void RegisterOrganizationUnitChangedTopic(IServiceCollection services)
    {
        var userUnitTopic = IntegrationEventTopicDefinition.Create("organization.user-unit-changed.v1",
            IdentityOrganizationUserUnitEventTypes.Changed, 1, EventDeliveryOwner.LegacyPolling);
        if (!services.Any(descriptor => descriptor.ImplementationInstance is IntegrationEventTopicDefinition value && value.TopicCode == userUnitTopic.TopicCode))
            services.AddSingleton(userUnitTopic);
        var topic = IdentityIntegrationEventTopicDefinitions.OrganizationUnitChanged;
        if (!services.Any(descriptor =>
                descriptor.ServiceType == typeof(IntegrationEventTopicDefinition)
                && descriptor.ImplementationInstance is IntegrationEventTopicDefinition existing
                && existing.TopicCode == topic.TopicCode))
        {
            services.AddSingleton(topic);
        }
    }
}
