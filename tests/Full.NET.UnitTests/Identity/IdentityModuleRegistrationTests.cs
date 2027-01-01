using FluentValidation;
using Full.NET.Abstractions.Ids;
using Full.NET.Abstractions.Messaging;
using Full.NET.Abstractions.Observability;
using Full.NET.Abstractions.Results;
using Full.NET.Abstractions.Time;
using Full.NET.Data.Abstractions;
using Full.NET.Hosting.Api;
using Full.NET.Hosting.RateLimiting;
using Full.NET.Hosting.Security;
using Full.NET.Localization;
using Full.NET.Messaging.Abstractions;
using Full.NET.Modules.Files.Contracts;
using Full.NET.Modules.Identity;
using Full.NET.Modules.Identity.Authorization;
using Full.NET.Modules.Identity.Configuration;
using Full.NET.Modules.Identity.Contracts;
using Full.NET.Modules.Identity.DataScope;
using Full.NET.Modules.Identity.DependencyInjection;
using Full.NET.Modules.Identity.Domain;
using Full.NET.Modules.Identity.Features.Bootstrap;
using Full.NET.Modules.Identity.Features.ChangeSessionContext;
using Full.NET.Modules.Identity.Features.GetAuthorizationTree;
using Full.NET.Modules.Identity.Features.GetNavigation;
using Full.NET.Modules.Identity.Features.Login;
using Full.NET.Modules.Identity.Features.ManageHostApiKeys;
using Full.NET.Modules.Identity.Features.ManageOpenAccessClients;
using Full.NET.Modules.Identity.Features.ManageHostMenus;
using Full.NET.Modules.Identity.Features.ManageHostOnlineSessions;
using Full.NET.Modules.Identity.Features.ManageHostRoles;
using Full.NET.Modules.Identity.Features.ManageHostRoleFieldGrants;
using Full.NET.Modules.Identity.Features.ManageHostUsers;
using Full.NET.Modules.Identity.Features.ManageLdapConnections;
using Full.NET.Modules.Identity.Features.ManageOAuthLinks;
using Full.NET.Modules.Identity.Features.ManageOAuthProviders;
using Full.NET.Modules.Identity.Features.ManageRegistrationPolicy;
using Full.NET.Modules.Identity.Features.ManageRegistrationWays;
using Full.NET.Modules.Identity.Features.OAuthFlow;
using Full.NET.Modules.Identity.Features.OrganizationUnitProjection;
using Full.NET.Modules.Identity.Features.PublicRegistrationWays;
using Full.NET.Modules.Identity.FieldProjection;
using Full.NET.Modules.Identity.Features.ManageSuperAdministrators;
using Full.NET.Modules.Identity.Features.ManageTotp;
using Full.NET.Modules.Identity.HostUsers;
using Full.NET.Modules.Identity.Http;
using Full.NET.Modules.Identity.OAuth;
using Full.NET.Modules.Identity.Oidc;
using Full.NET.Modules.Identity.Persistence;
using Full.NET.Modules.Identity.Retention;
using Full.NET.Modules.Identity.Directory;
using Full.NET.Modules.Identity.RateLimiting;
using Full.NET.Modules.Identity.Resources;
using Full.NET.Modules.Identity.Security;
using Full.NET.Modules.Identity.Seeding;
using Full.NET.Modules.Identity.Serialization;
using Full.NET.Modules.Identity.Workflow;
using Full.NET.Seeding.Abstractions;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Authorization.Policy;
using Microsoft.AspNetCore.Cors.Infrastructure;
using Microsoft.AspNetCore.Http.Json;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.RateLimiting;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Options;
using Microsoft.IdentityModel.JsonWebTokens;
using NSubstitute;
using AspNetPasswordHasher =
    Microsoft.AspNetCore.Identity.PasswordHasher<
        Full.NET.Modules.Identity.Domain.IdentityUser>;
using AspNetPasswordHasherContract =
    Microsoft.AspNetCore.Identity.IPasswordHasher<
        Full.NET.Modules.Identity.Domain.IdentityUser>;
using IdentityFeatures = Full.NET.Modules.Identity.Features;
using IdentityUser = Full.NET.Modules.Identity.Domain.IdentityUser;
using LoginCommand = Full.NET.Modules.Identity.Features.Login.Command;
using LoginHandler = Full.NET.Modules.Identity.Features.Login.Handler;

namespace Full.NET.UnitTests.Identity;

/// <summary>单元测试（Identity）：Identity Module Registration。</summary>
[TestClass]
public sealed class IdentityModuleRegistrationTests
{
    /// <summary>API 与 Worker 共享同一权限解释器实例，重复装配不产生旁路实现。</summary>
    [TestMethod]
    [DataRow(false)]
    [DataRow(true)]
    public void Permission_evaluator_contract_reuses_singleton_in_each_host_profile(bool background)
    {
        var services = new ServiceCollection();
        var configuration = new ConfigurationBuilder().Build();
        for (var iteration = 0; iteration < 2; iteration++)
        {
            if (background) new IdentityModule().AddBackgroundServices(services, configuration);
            else services.AddIdentityAuthorization(configuration);
        }
        using var provider = services.BuildServiceProvider();
        var evaluator = provider.GetRequiredService<IIdentityPermissionEvaluator>();
        Assert.AreSame(provider.GetRequiredService<PermissionClaimEvaluator>(), evaluator);
        Assert.AreEqual(1, provider.GetServices<IIdentityPermissionEvaluator>().Count());
        Assert.AreEqual(ServiceLifetime.Singleton,
            services.Single(descriptor => descriptor.ServiceType == typeof(IIdentityPermissionEvaluator)).Lifetime);
        Assert.AreEqual(ServiceLifetime.Scoped,
            services.Single(descriptor => descriptor.ServiceType == typeof(IdentityTenantResourceAccess)).Lifetime);
    }

    [TestMethod]
    [DataRow(false)]
    [DataRow(true)]
    public void Authentication_registers_request_context_once_and_preserves_host_override(bool hasOverride)
    {
        var services = new ServiceCollection();
        var configuration = new ConfigurationBuilder().Build();
        var hostAccessor = hasOverride ? Substitute.For<IHttpContextAccessor>() : null;
        if (hostAccessor is not null) services.AddSingleton(hostAccessor);

        services.AddIdentityAuthentication(configuration);
        services.AddIdentityAuthentication(configuration);
        using var provider = services.BuildServiceProvider();
        var accessor = provider.GetRequiredService<IHttpContextAccessor>();

        Assert.AreEqual(1, services.Count(descriptor => descriptor.ServiceType == typeof(IHttpContextAccessor)));
        Assert.AreEqual(ServiceLifetime.Singleton,
            services.Single(descriptor => descriptor.ServiceType == typeof(IHttpContextAccessor)).Lifetime);
        Assert.AreEqual(1, services.Count(descriptor => descriptor.ServiceType == typeof(HttpRequestAuthorityMemo)));
        Assert.AreEqual(ServiceLifetime.Scoped,
            services.Single(descriptor => descriptor.ServiceType == typeof(HttpRequestAuthorityMemo)).Lifetime);
        if (hostAccessor is not null) Assert.AreSame(hostAccessor, accessor);
    }

    private static readonly Type[] ModuleOwnedExternalServiceTypes =
    [
        typeof(IClock),
        typeof(IIdGenerator),
        typeof(AspNetPasswordHasherContract),
    ];

    [TestMethod]
    public void Identity_module_delegation_matches_responsibility_registration_pipeline()
    {
        var configuration = new ConfigurationBuilder().Build();
        var moduleServices = new ServiceCollection();
        var splitServices = new ServiceCollection();
        var module = new IdentityModule();

        module.AddServices(moduleServices, configuration);
        IdentityLogTimelineSources.Register(splitServices);
        module.AddMigrationServices(splitServices, configuration);
        splitServices.AddIdentityAuthentication(configuration);
        splitServices.AddIdentityOidc(configuration);
        splitServices.AddIdentityBrowser(configuration);
        splitServices.AddAuthenticationEventRetention(configuration);
        splitServices.AddIdentityAuthorization(configuration);
        splitServices.AddIdentityDomainServices(configuration);
        splitServices.AddIdentityHttpPolicies(configuration);
        module.AddBackgroundServices(splitServices, configuration);

        CollectionAssert.AreEqual(
            SnapshotIdentityOwnedRegistrations(moduleServices),
            SnapshotIdentityOwnedRegistrations(splitServices.Where(descriptor =>
                descriptor.ImplementationType != typeof(AuthenticationEventRetentionHostedProcessor)
                && descriptor.ImplementationType != typeof(IdentityOidcRetentionHostedProcessor)
                && descriptor.ImplementationType != typeof(IdentityFeatures.TenantSeatOperations.TenantSeatRecoveryWorker)
                && descriptor.ImplementationType != typeof(Full.NET.Modules.Identity.Retention.IdentityEphemeralStateRetentionHostedService)
                && descriptor.ImplementationType != typeof(IdentityFeatures.AccountChallenges.AccountChallengeReconciliationHostedProcessor)
                && descriptor.ImplementationType != typeof(IdentityFeatures.AccountChallenges.AccountChallengeReconciliationRunner)
                && descriptor.ImplementationType != typeof(IdentityFeatures.AccountChallenges.AccountChallengeReconciliationOptionsValidator))));

        CollectionAssert.AreEqual(
            ExpectedIdentityOwnedRegistrations(),
            SnapshotIdentityOwnedRegistrations(moduleServices));
    }

    /// <summary>清理循环只由 Worker 装配，不能依赖监控模块是否配置或配置了什么主机角色。</summary>
    [TestMethod]
    [DataRow(null)]
    [DataRow("Api")]
    [DataRow("Worker")]
    public void Oidc_retention_runs_only_in_worker_regardless_of_monitoring_role(string? role)
    {
        var configuration = new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string, string?>
        {
            ["FullNet:ObservabilityAdmin:HostRole"] = role
        }).Build();
        var api = new ServiceCollection();
        var worker = new ServiceCollection();
        var module = new IdentityModule();
        module.AddServices(api, configuration);
        module.AddBackgroundServices(worker, configuration);
        module.AddBackgroundServices(worker, configuration);

        static int Count(IServiceCollection services) => services.Count(descriptor =>
            descriptor.ServiceType == typeof(IHostedService)
            && descriptor.ImplementationType == typeof(IdentityOidcRetentionHostedProcessor));
        Assert.AreEqual(0, Count(api));
        Assert.AreEqual(1, Count(worker));
    }

    [TestMethod]
    public void Identity_background_services_register_organization_kafka_subscription_once()
    {
        // 目标：Worker profile 下恰好有一个 IIntegrationEventSubscription，
        // 三元路由为 (fullnet.identity.organization-unit-projection,
        // fullnet.organization.unit.changed, 1)，且生命周期为 Scoped。
        var configuration = new ConfigurationBuilder()
            .AddInMemoryCollection(new Dictionary<string, string?>
            {
                [$"{IdentityOptions.SectionName}:AllowDevelopmentEphemeralSigningKey"] =
                    "true",
            })
            .Build();
        var services = new ServiceCollection();
        var module = new IdentityModule();
        module.AddServices(services, configuration);

        var subscriptionDescriptors = services
            .Where(d => d.ServiceType == typeof(IIntegrationEventSubscription))
            .ToArray();

        Assert.AreEqual(1, subscriptionDescriptors.Length);
        Assert.AreEqual(ServiceLifetime.Scoped, subscriptionDescriptors[0].Lifetime);
        var implementationType = subscriptionDescriptors[0].ImplementationType;
        Assert.IsNotNull(implementationType);
        StringAssert.EndsWith(
            implementationType.FullName,
            "OrganizationUnitChangedKafkaSubscription");

        // 不能是 LegacyIntegrationEventHandlerSubscriptionAdapter——那是旧轮询路径的适配器
        Assert.AreNotEqual(
            typeof(LegacyIntegrationEventHandlerSubscriptionAdapter),
            implementationType);
        Assert.IsTrue(
            typeof(IIntegrationEventSubscription).IsAssignableFrom(implementationType));

        // ConsumerName/EventType/SchemaVersion/IdempotencyStrategy 在实现类中都是
        // 纯常量 getter（不依赖构造注入的字段）。为避免拉通整条依赖链
        // （IIntegrationEventSerializer/OrganizationUnitProjectionWriter 等），
        // 通过 System.ComponentModel.TypeDescriptor.GetProperties 的弱类型 getter
        // 创建无参代理型未初始化实例并读取属性值——使用 RuntimeHelpers.GetUninitializedObject
        // 跳过构造函数（不跑字段初始化），因为常量属性 getter 不访问字段。
        var uninitialized = System.Runtime.CompilerServices.RuntimeHelpers
            .GetUninitializedObject(implementationType) as IIntegrationEventSubscription;
        Assert.IsNotNull(uninitialized);

        Assert.AreEqual(
            "fullnet.identity.organization-unit-projection",
            uninitialized.ConsumerName);
        Assert.AreEqual(
            IdentityOrganizationUnitProjectionIntegrationEventTypes.UnitChanged,
            uninitialized.EventType);
        Assert.AreEqual(1, uninitialized.SchemaVersion);
        Assert.AreEqual(
            IntegrationEventIdempotencyStrategy.NaturallyIdempotent,
            uninitialized.IdempotencyStrategy);

        using var provider = services.BuildServiceProvider();
        var registry = provider.GetRequiredService<IIntegrationEventHandlerRegistry>();
        Assert.IsTrue(registry.TryResolve(
            IdentityOrganizationUnitProjectionIntegrationEventTypes.UnitChanged,
            1,
            "fullnet.identity.organization-unit-projection",
            out var descriptor));
        Assert.AreEqual(implementationType, descriptor.HandlerType);
    }

    [TestMethod]
    public void Identity_background_services_register_scope_aware_notification_recipient_directories()
    {
        var services = new ServiceCollection();

        new IdentityModule().AddBackgroundServices(
            services,
            new ConfigurationBuilder().Build());

        Assert.IsTrue(services.Any(descriptor =>
            descriptor.ServiceType == typeof(IHostUserBatchSelectionDirectory)
            && descriptor.Lifetime == ServiceLifetime.Scoped));
        Assert.IsTrue(services.Any(descriptor =>
            descriptor.ServiceType == typeof(ITenantUserSelectionDirectory)
            && descriptor.Lifetime == ServiceLifetime.Scoped));
        Assert.IsTrue(services.Any(descriptor =>
            descriptor.ServiceType == typeof(ITenantMemberSelectionDirectory)
            && descriptor.ImplementationType == typeof(TenantMemberSelectionDirectory)
            && descriptor.Lifetime == ServiceLifetime.Scoped));
        Assert.IsTrue(services.Any(descriptor =>
            descriptor.ServiceType == typeof(ITenantMemberBatchSelectionDirectory)
            && descriptor.ImplementationFactory is not null
            && descriptor.Lifetime == ServiceLifetime.Scoped));
        // Worker 也装配工作流候选服务，必须真实解析分页成员 Port，不能只有批量目录。
        services.AddSingleton(Substitute.For<IQueryExecutor>());
        services.AddSingleton(Substitute.For<Full.NET.Abstractions.Tenancy.ICurrentTenant>());
        services.AddOptions<DatabaseOptions>();
        using var provider = services.BuildServiceProvider();
        using var scope = provider.CreateScope();
        Assert.IsInstanceOfType<TenantMemberSelectionDirectory>(scope.ServiceProvider.GetRequiredService<ITenantMemberSelectionDirectory>());
    }

    [TestMethod]
    public async Task Identity_module_repeated_registration_preserves_critical_contracts()
    {
        var configuration = new ConfigurationBuilder()
            .AddInMemoryCollection(new Dictionary<string, string?>
            {
                [$"{IdentityOptions.SectionName}:AllowDevelopmentEphemeralSigningKey"] =
                    "true",
            })
            .Build();
        var services = new ServiceCollection();
        var module = new IdentityModule();
        var environment = Substitute.For<IHostEnvironment>();
        environment.EnvironmentName.Returns("Testing");
        services.AddSingleton(environment);
        services.AddLogging();
        var foreignReader = Substitute.For<ILogTimelineReader>();
        services.AddScoped<ILogTimelineReader>(_ => foreignReader);
        services.AddScoped<IQueryExecutor>(_ => Substitute.For<IQueryExecutor>());

        module.AddServices(services, configuration);
        module.AddServices(services, configuration);

        Assert.AreEqual(2, services.Count(descriptor => descriptor.ServiceType == typeof(ILogTimelineReader)));
        CollectionAssert.AreEqual(
            ExpectedIdentityOwnedRegistrations(),
            SnapshotIdentityOwnedRegistrations(services));

        using var provider = services.BuildServiceProvider();
        var readers = provider.GetServices<ILogTimelineReader>().ToArray();
        Assert.HasCount(2, readers);
        Assert.AreSame(foreignReader, readers[0]);
        Assert.AreEqual("identity.auth.audit", readers[1].Source);
        var authentication = provider
            .GetRequiredService<IOptions<AuthenticationOptions>>()
            .Value;
        Assert.AreEqual(
            SmartAuthenticationDefaults.AuthenticationScheme,
            authentication.DefaultAuthenticateScheme);
        Assert.AreEqual(
            JwtBearerDefaults.AuthenticationScheme,
            authentication.DefaultChallengeScheme);

        var schemes = (await provider
                .GetRequiredService<IAuthenticationSchemeProvider>()
                .GetAllSchemesAsync())
            .OrderBy(scheme => scheme.Name, StringComparer.Ordinal)
            .ToArray();
        Assert.HasCount(5, schemes);
        AssertScheme<ApiKeyAuthenticationHandler>(
            schemes,
            ApiKeyAuthenticationDefaults.AuthenticationScheme);
        AssertScheme<JwtBearerHandler>(
            schemes,
            JwtBearerDefaults.AuthenticationScheme);
        AssertScheme<JwtBearerHandler>(schemes, McpResourceAuthentication.Scheme);
        AssertScheme<PolicySchemeHandler>(
            schemes,
            SmartAuthenticationDefaults.AuthenticationScheme);
        AssertScheme<SignatureAuthenticationHandler>(
            schemes,
            SignatureAuthenticationDefaults.AuthenticationScheme);

        var jwt = provider
            .GetRequiredService<IOptionsMonitor<JwtBearerOptions>>()
            .Get(JwtBearerDefaults.AuthenticationScheme);
        Assert.IsFalse(jwt.MapInboundClaims);
        Assert.AreEqual(typeof(FullNetJwtBearerEvents), jwt.EventsType);
        Assert.IsTrue(jwt.TokenValidationParameters.ValidateIssuerSigningKey);
        Assert.IsTrue(jwt.TokenValidationParameters.ValidateIssuer);
        Assert.AreEqual(
            "Full.NET",
            jwt.TokenValidationParameters.ValidIssuer);
        Assert.IsTrue(jwt.TokenValidationParameters.ValidateAudience);
        Assert.AreEqual(
            "Full.NET.Api",
            jwt.TokenValidationParameters.ValidAudience);
        Assert.IsTrue(jwt.TokenValidationParameters.ValidateLifetime);
        Assert.IsTrue(jwt.TokenValidationParameters.RequireExpirationTime);
        Assert.IsTrue(jwt.TokenValidationParameters.RequireSignedTokens);
        Assert.AreEqual(
            TimeSpan.FromSeconds(30),
            jwt.TokenValidationParameters.ClockSkew);
        Assert.AreEqual(
            JwtRegisteredClaimNames.Name,
            jwt.TokenValidationParameters.NameClaimType);
        Assert.IsTrue(jwt.TokenValidationParameters.IssuerSigningKeys.Any());

        var cors = provider.GetRequiredService<IOptions<CorsOptions>>().Value;
        Assert.IsNotNull(cors.GetPolicy(IdentityModule.BrowserCorsPolicy));

        var json = provider.GetRequiredService<IOptions<JsonOptions>>().Value;
        Assert.AreSame(
            IdentityJsonSerializerContext.Default,
            json.SerializerOptions.TypeInfoResolverChain[0]);
        Assert.AreEqual(
            1,
            json.SerializerOptions.TypeInfoResolverChain.Count(
                resolver => ReferenceEquals(
                    resolver,
                    IdentityJsonSerializerContext.Default)));

        var overrideServices = new ServiceCollection();
        overrideServices.AddSingleton(Substitute.For<IApiResultMapper>());
        module.AddServices(overrideServices, configuration);
        overrideServices.AddSingleton(
            Substitute.For<IAuthorizationPolicyProvider>());
        overrideServices.AddSingleton(
            Substitute.For<IAuthorizationMiddlewareResultHandler>());
        module.AddServices(overrideServices, configuration);

        using var overrideProvider = overrideServices.BuildServiceProvider();
        Assert.IsInstanceOfType<FullNetPermissionPolicyProvider>(
            overrideProvider.GetRequiredService<IAuthorizationPolicyProvider>());
        Assert.IsInstanceOfType<FullNetAuthorizationResultHandler>(
            overrideProvider.GetRequiredService<
                IAuthorizationMiddlewareResultHandler>());
    }

    private static RegistrationExpectation[] ExpectedIdentityOwnedRegistrations() =>
    [
        RegistrationExpectation.Factory<ILogTimelineReader>(ServiceLifetime.Scoped),
        RegistrationExpectation.Type<
            IValidateOptions<IdentityOptions>,
            IdentityOptionsValidator>(ServiceLifetime.Singleton),
        RegistrationExpectation.Type<
            IValidateOptions<SignatureAuthenticationOptions>,
            SignatureAuthenticationOptionsValidator>(ServiceLifetime.Singleton),
        RegistrationExpectation.Type<
            IClock,
            Full.NET.Abstractions.Time.SystemClock>(ServiceLifetime.Singleton),
        RegistrationExpectation.Type<
            IIdGenerator,
            GuidV7IdGenerator>(ServiceLifetime.Singleton),
        RegistrationExpectation.Type<
            AspNetPasswordHasherContract,
            AspNetPasswordHasher>(ServiceLifetime.Scoped),
        RegistrationExpectation.Type<
            IIdentityBootstrapService,
            IdentityBootstrapService>(ServiceLifetime.Scoped),
        RegistrationExpectation.Self<TenantDefaultRoleInitializer>(ServiceLifetime.Scoped),
        RegistrationExpectation.Factory<ITenantDefaultRoleInitializer>(ServiceLifetime.Scoped),
        RegistrationExpectation.Type<
            IAuthorizationCatalogContributor,
            IdentityAuthorizationContributor>(ServiceLifetime.Singleton),
        RegistrationExpectation.Factory<AuthorizationCatalog>(
            ServiceLifetime.Singleton),
        RegistrationExpectation.Self<HostNavigationCatalogSyncService>(
            ServiceLifetime.Scoped),
        RegistrationExpectation.Type<
            IDataSeedContributor,
            HostAdministratorSeedContributor>(ServiceLifetime.Scoped),
        RegistrationExpectation.Type<
            IDataSeedContributor,
            BootstrapAdminTenantMembershipSeedContributor>(ServiceLifetime.Scoped),
        RegistrationExpectation.Type<
            IDataSeedContributor,
            DevelopmentBootstrapAdminTenantMembershipSeedContributor>(ServiceLifetime.Scoped),
        RegistrationExpectation.Type<
            IDataSeedContributor,
            HostNavigationCatalogSeedContributor>(ServiceLifetime.Scoped),

        RegistrationExpectation.Self<
            IdentityAuthenticationRegistrationMarker>(ServiceLifetime.Singleton),
        RegistrationExpectation.Self<AccessSessionValidator>(ServiceLifetime.Scoped),
        RegistrationExpectation.Type<Full.NET.Realtime.IRealtimeConnectionAuthorizer, RealtimeConnectionAuthorizer>(ServiceLifetime.Scoped),
        RegistrationExpectation.Type<ICurrentSessionAuthorization, CurrentSessionAuthorization>(ServiceLifetime.Scoped),
        RegistrationExpectation.Type<IIndependentCurrentSessionAuthorization, IndependentCurrentSessionAuthorization>(ServiceLifetime.Scoped),
        RegistrationExpectation.Type<ICurrentApiKeyAuthorization, CurrentApiKeyAuthorization>(ServiceLifetime.Scoped),
        RegistrationExpectation.Type<IBackgroundSessionBindingValidator, BackgroundSessionBindingValidator>(ServiceLifetime.Scoped),
        RegistrationExpectation.Type<IBackgroundSessionAuthorization, BackgroundSessionAuthorization>(ServiceLifetime.Scoped),
        RegistrationExpectation.Self<FullNetJwtBearerEvents>(ServiceLifetime.Scoped),
        RegistrationExpectation.Self<TotpSecretProtector>(ServiceLifetime.Singleton),
        RegistrationExpectation.Self<LdapBindPasswordProtector>(ServiceLifetime.Singleton),
        RegistrationExpectation.Self<OAuthClientSecretProtector>(ServiceLifetime.Singleton),
        RegistrationExpectation.Type<
            ILdapDirectoryClient,
            DirectoryServicesLdapClient>(ServiceLifetime.Singleton),
        RegistrationExpectation.Type<
            IStrongReauthenticationProvider,
            PasswordReauthenticationProvider>(ServiceLifetime.Scoped),
        RegistrationExpectation.Self<TotpEnrollmentService>(ServiceLifetime.Scoped),
        RegistrationExpectation.Self<ApiKeyAuthenticationService>(ServiceLifetime.Scoped),
        RegistrationExpectation.Self<SignatureAuthenticationService>(ServiceLifetime.Scoped),
        RegistrationExpectation.Self<RsaSigningKeyRing>(ServiceLifetime.Singleton),
        RegistrationExpectation.Type<
            IRandomTokenGenerator,
            CryptographicTokenGenerator>(ServiceLifetime.Singleton),
        RegistrationExpectation.Type<
            IAccessTokenIssuer,
            JwtAccessTokenIssuer>(ServiceLifetime.Singleton),
        RegistrationExpectation.Self<ApiKeyAuthenticationHandler>(
            ServiceLifetime.Transient),
        RegistrationExpectation.Self<SignatureAuthenticationHandler>(
            ServiceLifetime.Transient),

        RegistrationExpectation.Self<IdentityOidcRegistrationMarker>(ServiceLifetime.Singleton),
        RegistrationExpectation.Self<IdentityOidcSessionService>(ServiceLifetime.Scoped),
        RegistrationExpectation.Self<IdentityOidcGrantRevocationService>(ServiceLifetime.Scoped),
        RegistrationExpectation.Self<IdentityOidcPrincipalFactory>(ServiceLifetime.Singleton),
        RegistrationExpectation.Self<IdentityOidcAccessSessionValidator>(ServiceLifetime.Scoped),
        RegistrationExpectation.Type<IValidateOptions<IdentityOidcOptions>, IdentityOidcOptionsValidator>(ServiceLifetime.Singleton),
        RegistrationExpectation.Type<IValidateOptions<IdentityOidcRetentionOptions>, IdentityOidcRetentionOptionsValidator>(ServiceLifetime.Singleton),
        RegistrationExpectation.Self<IdentityOidcRetentionRunner>(ServiceLifetime.Scoped),
        RegistrationExpectation.Type<IIdentityBrowserSession, NoIdentityBrowserSession>(ServiceLifetime.Singleton),
        RegistrationExpectation.Type<IValidateOptions<AuthenticationEventRetentionOptions>, AuthenticationEventRetentionOptionsValidator>(ServiceLifetime.Singleton),
        RegistrationExpectation.Self<AuthenticationEventRetentionRunner>(ServiceLifetime.Scoped),

        RegistrationExpectation.Self<PermissionClaimEvaluator>(
            ServiceLifetime.Singleton),
        RegistrationExpectation.Factory<IIdentityPermissionEvaluator>(ServiceLifetime.Singleton),
        RegistrationExpectation.Type<
            IPermissionSnapshotReader,
            PermissionSnapshotReader>(ServiceLifetime.Scoped),
        RegistrationExpectation.Self<IdentityTenantResourceAccess>(ServiceLifetime.Scoped),
        RegistrationExpectation.Type<IIdentityTenantContextAccess, IdentityTenantContextAccessReader>(ServiceLifetime.Scoped),
        RegistrationExpectation.Type<
            IIdentitySessionContextService,
            IdentitySessionContextService>(ServiceLifetime.Scoped),
        RegistrationExpectation.Self<NavigationProjector>(
            ServiceLifetime.Singleton),
        RegistrationExpectation.Self<AuthorizationTreeProjector>(
            ServiceLifetime.Singleton),
        RegistrationExpectation.Type<
            IAuthorizationHandler,
            FullNetPermissionHandler>(ServiceLifetime.Scoped),
        RegistrationExpectation.Type<
            IHostedService,
            AuthorizationCatalogValidator>(ServiceLifetime.Singleton),
        RegistrationExpectation.Type<
            IUserDataScopeResolver,
            UserDataScopeResolver>(ServiceLifetime.Scoped),
        RegistrationExpectation.Self<RoleDataScopeProjection>(
            ServiceLifetime.Singleton),
        RegistrationExpectation.Type<
            IDataScopeSqlFilterBuilder,
            DataScopeSqlFilterBuilder>(ServiceLifetime.Singleton),
        RegistrationExpectation.Type<
            IAuthorizationPolicyProvider,
            FullNetPermissionPolicyProvider>(ServiceLifetime.Singleton),
        RegistrationExpectation.Type<
            IAuthorizationMiddlewareResultHandler,
            FullNetAuthorizationResultHandler>(ServiceLifetime.Singleton),

        RegistrationExpectation.Type<
            IErrorResourceSource,
            IdentityErrorResourceSource>(ServiceLifetime.Singleton),
        RegistrationExpectation.Type<
            ISuperAdministratorService,
            SuperAdministratorService>(ServiceLifetime.Scoped),
        RegistrationExpectation.Self<SuperAdministratorManagementService>(
            ServiceLifetime.Scoped),
        RegistrationExpectation.Self<SuperAdministratorQueryService>(
            ServiceLifetime.Scoped),
        RegistrationExpectation.Self<HostUserQueryService>(ServiceLifetime.Scoped),
        RegistrationExpectation.Self<HostUserManagementService>(
            ServiceLifetime.Scoped),
        RegistrationExpectation.Self<AuthenticationSecurityEventWriter>(
            ServiceLifetime.Scoped),
        RegistrationExpectation.Type<IIdentityOidcUserAuthorityRevoker, NullIdentityOidcUserAuthorityRevoker>(ServiceLifetime.Scoped),
        RegistrationExpectation.Self<HostUserSensitiveFieldRevealService>(
            ServiceLifetime.Scoped),
        RegistrationExpectation.Self<HostUserLoginLockoutUnlockService>(
            ServiceLifetime.Scoped),
        RegistrationExpectation.Type<
            IHostFileRetentionContributor,
            IdentityFeatures.HostFileReferences.IdentityHostFileRetentionContributor>(
            ServiceLifetime.Scoped),
        RegistrationExpectation.Type<
            IHostFileReferenceClaimProbe,
            IdentityFeatures.HostFileReferences.IdentityUserProfileMediaReferenceProbe>(
            ServiceLifetime.Scoped),
        RegistrationExpectation.Self<IdentityFeatures.SelfServiceProfile.SelfServiceProfileService>(
            ServiceLifetime.Scoped),
        RegistrationExpectation.Self<IdentityFeatures.SelfServiceProfile.SelfServiceProfileMediaService>(
            ServiceLifetime.Scoped),
        RegistrationExpectation.Self<HostUserRolesService>(ServiceLifetime.Scoped),
        RegistrationExpectation.Self<HostRoleQueryService>(ServiceLifetime.Scoped),
        RegistrationExpectation.Self<HostRoleManagementService>(
            ServiceLifetime.Scoped),
        RegistrationExpectation.Self<HostRoleMembersService>(
            ServiceLifetime.Scoped),
        RegistrationExpectation.Self<HostRoleDataScopeService>(
            ServiceLifetime.Scoped),
        RegistrationExpectation.Factory<FieldProjectionCatalog>(
            ServiceLifetime.Singleton),
        RegistrationExpectation.Type<
            IUserFieldProjectionResolver,
            UserFieldProjectionResolver>(ServiceLifetime.Scoped),
        RegistrationExpectation.Self<HostRoleFieldGrantService>(
            ServiceLifetime.Scoped),
        RegistrationExpectation.Self<HostMenuQueryService>(ServiceLifetime.Scoped),
        RegistrationExpectation.Self<HostMenuPermissionOptionsQueryService>(
            ServiceLifetime.Scoped),
        RegistrationExpectation.Self<HostMenuManagementService>(
            ServiceLifetime.Scoped),
        RegistrationExpectation.Self<HostOnlineSessionQueryService>(
            ServiceLifetime.Scoped),
        RegistrationExpectation.Self<IdentityFeatures.QueryAuthenticationEvents.AuthenticationEventQueryService>(
            ServiceLifetime.Scoped),
        RegistrationExpectation.Self<IdentityFeatures.QueryAuthenticationEvents.AuthenticationEventExportService>(
            ServiceLifetime.Scoped),
        RegistrationExpectation.Self<HostOnlineSessionManagementService>(
            ServiceLifetime.Scoped),
        RegistrationExpectation.Self<IdentitySessionPolicyQueryService>(
            ServiceLifetime.Scoped),
        RegistrationExpectation.Self<IdentitySessionRealtimeDelivery>(
            ServiceLifetime.Scoped),
        RegistrationExpectation.Self<HostApiKeyQueryService>(ServiceLifetime.Scoped),
        RegistrationExpectation.Self<HostApiKeyManagementService>(
            ServiceLifetime.Scoped),
        RegistrationExpectation.Self<OpenAccessClientQueryService>(ServiceLifetime.Scoped),
        RegistrationExpectation.Self<OpenAccessClientManagementService>(
            ServiceLifetime.Scoped),
        RegistrationExpectation.Self<OpenAccessClientAccessSupport>(ServiceLifetime.Scoped),
        RegistrationExpectation.Self<OpenAccessClientObservabilityService>(
            ServiceLifetime.Scoped),
        RegistrationExpectation.Self<RegistrationPolicyService>(ServiceLifetime.Scoped),
        RegistrationExpectation.Self<IdentityFeatures.AccountChallenges.AccountChallengeService>(ServiceLifetime.Scoped),
        RegistrationExpectation.Self<IdentityFeatures.RegistrationInvitations.RegistrationInvitationService>(ServiceLifetime.Scoped),
        RegistrationExpectation.Type<IIdentityChallengeDeliveryPort, IdentityFeatures.AccountChallenges.NullIdentityChallengeDeliveryPort>(ServiceLifetime.Scoped),
        RegistrationExpectation.Type<ITenantMemberSeatQuotaPort, IdentityFeatures.AcceptTenantInvitation.NullTenantMemberSeatQuotaPort>(ServiceLifetime.Scoped),
        RegistrationExpectation.Self<RegistrationWayQueryService>(ServiceLifetime.Scoped),
        RegistrationExpectation.Self<RegistrationWayManagementService>(
            ServiceLifetime.Scoped),
        RegistrationExpectation.Self<IdentityFeatures.ManageTenantMembers.TenantMembershipQueryService>(ServiceLifetime.Scoped),
        RegistrationExpectation.Self<IdentityFeatures.ManageTenantMembers.TenantMembershipManagementService>(ServiceLifetime.Scoped),
        RegistrationExpectation.Self<IdentityFeatures.ManageTenantOwnership.TenantOwnerAccountGuard>(ServiceLifetime.Scoped),
        RegistrationExpectation.Self<IdentityFeatures.ManageTenantOwnership.TenantOwnershipService>(ServiceLifetime.Scoped),
        RegistrationExpectation.Type<ITenantIdentityBootstrap, TenantIdentityBootstrap>(ServiceLifetime.Scoped),
        RegistrationExpectation.Self<IdentityFeatures.ManageMfaRecoveryCodes.MfaRecoveryCodeService>(ServiceLifetime.Scoped),
        RegistrationExpectation.Self<IdentityFeatures.ManageTenantMembers.TenantMemberProvisionService>(ServiceLifetime.Scoped),
        RegistrationExpectation.Self<IdentityFeatures.AcceptTenantInvitation.AcceptTenantInvitationService>(ServiceLifetime.Scoped),
        RegistrationExpectation.Type<IdentityFeatures.AcceptTenantInvitation.ITenantInvitationGrantorAuthority, IdentityFeatures.AcceptTenantInvitation.TenantInvitationGrantorAuthority>(ServiceLifetime.Scoped),
        RegistrationExpectation.Self<IdentityFeatures.TenantSeatOperations.TenantSeatOperationProcessor>(ServiceLifetime.Scoped),
        RegistrationExpectation.Self<IdentityFeatures.ManageMyTenantInvitations.MyTenantInvitationQueryService>(ServiceLifetime.Scoped),
        RegistrationExpectation.Self<IdentityFeatures.MyTenantRegistrations.MyTenantRegistrationService>(ServiceLifetime.Scoped),
        RegistrationExpectation.Type<IdentityFeatures.RegisterAccount.IRegistrationMemberEnrollmentWriter,
            IdentityFeatures.RegisterAccount.RegistrationMemberEnrollmentWriter>(ServiceLifetime.Scoped),
        RegistrationExpectation.Self<PublicRegistrationWayQueryService>(
            ServiceLifetime.Scoped),
        RegistrationExpectation.Self<LdapConnectionQueryService>(ServiceLifetime.Scoped),
        RegistrationExpectation.Self<LdapConnectionManagementService>(
            ServiceLifetime.Scoped),
        RegistrationExpectation.Self<LdapConnectionOperationsService>(
            ServiceLifetime.Scoped),
        RegistrationExpectation.Self<OAuthProviderQueryService>(ServiceLifetime.Scoped),
        RegistrationExpectation.Self<OAuthProviderManagementService>(
            ServiceLifetime.Scoped),
        RegistrationExpectation.Self<OAuthFlowService>(ServiceLifetime.Scoped),
        RegistrationExpectation.Self<IdentityOAuthLoginSessionService>(
            ServiceLifetime.Scoped),
        RegistrationExpectation.Self<OAuthUserLinkQueryService>(ServiceLifetime.Scoped),
        RegistrationExpectation.Self<OAuthUserLinkManagementService>(
            ServiceLifetime.Scoped),
        RegistrationExpectation.Type<IOidcClient, HttpOidcClient>(ServiceLifetime.Singleton),
        RegistrationExpectation.Self<OAuthReturnUrlValidator>(ServiceLifetime.Singleton),
        RegistrationExpectation.Self<
            IdentityFeatures.QueryHostModuleCatalog.HostModuleCatalogQueryService>(
            ServiceLifetime.Scoped),
        RegistrationExpectation.Self<
            IdentityFeatures.QueryHostModuleSelection.HostModuleSelectionQueryService>(
            ServiceLifetime.Scoped),
        RegistrationExpectation.Self<
            IdentityFeatures.GetHostDashboardSummary.HostDashboardQueryService>(
            ServiceLifetime.Scoped),
        RegistrationExpectation.Self<HostUserDirectory>(ServiceLifetime.Scoped),
        RegistrationExpectation.Factory<IHostUserDirectory>(
            ServiceLifetime.Scoped),
        RegistrationExpectation.Type<
            IHostActiveUserCountReader,
            HostActiveUserCountReader>(ServiceLifetime.Scoped),
        RegistrationExpectation.Factory<IHostUserDisplayDirectory>(
            ServiceLifetime.Scoped),
        RegistrationExpectation.Self<HostUserSelectionDirectory>(ServiceLifetime.Scoped),
        RegistrationExpectation.Factory<IHostUserSelectionDirectory>(ServiceLifetime.Scoped),
        RegistrationExpectation.Factory<IHostUserBatchSelectionDirectory>(ServiceLifetime.Scoped),
        RegistrationExpectation.Type<
            ITenantUserSelectionDirectory,
            TenantUserSelectionDirectory>(ServiceLifetime.Scoped),
        RegistrationExpectation.Type<
            ITenantMemberSelectionDirectory,
            TenantMemberSelectionDirectory>(ServiceLifetime.Scoped),
        RegistrationExpectation.Type<IInteractiveLoginEvidence, IdentityFeatures.Login.InteractiveLoginEvidence>(ServiceLifetime.Scoped),
        RegistrationExpectation.Type<IProductParticipantDirectory, ProductParticipantDirectory>(ServiceLifetime.Scoped),
        RegistrationExpectation.Type<ITenantMemberBatchSelectionDirectory, TenantMemberSelectionDirectory>(ServiceLifetime.Scoped),
        RegistrationExpectation.Type<ITenantActiveMemberCountPort, TenantActiveMemberCountPort>(ServiceLifetime.Scoped),
        RegistrationExpectation.Self<HostTenantUserSelectionDirectory>(ServiceLifetime.Scoped),
        RegistrationExpectation.Factory<IHostTenantUserSelectionDirectory>(
            ServiceLifetime.Scoped),
        RegistrationExpectation.Type<
            IIdentityRoleMemberDirectory,
            WorkflowRoleMemberDirectory>(ServiceLifetime.Scoped),
        RegistrationExpectation.Type<IActiveRoleDirectory, Full.NET.Modules.Identity.Roles.ActiveRoleDirectory>(ServiceLifetime.Scoped),
        RegistrationExpectation.Self<HostNavigationDefinitionLoader>(
            ServiceLifetime.Scoped),
        RegistrationExpectation.Type<
            IValidator<LoginCommand>,
            LoginCommandValidator>(ServiceLifetime.Scoped),
        RegistrationExpectation.Type<
            IValidator<IdentityFeatures.UpdateLocale.Command>,
            IdentityFeatures.UpdateLocale.Validator>(ServiceLifetime.Scoped),
        RegistrationExpectation.Type<
            IValidator<IdentityFeatures.ChangePassword.Command>,
            IdentityFeatures.ChangePassword.Validator>(ServiceLifetime.Scoped),
        RegistrationExpectation.Type<
            IValidator<IdentityFeatures.SelfServiceProfile.UpdateCommand>,
            IdentityFeatures.SelfServiceProfile.UpdateValidator>(ServiceLifetime.Scoped),
        RegistrationExpectation.Type<
            ICommandHandler<LoginCommand, LoginSessionResult>,
            LoginHandler>(ServiceLifetime.Scoped),
        RegistrationExpectation.Self<IdentityCookieWriter>(ServiceLifetime.Scoped),
        RegistrationExpectation.Type<
            ICommandHandler<
                IdentityFeatures.RefreshSession.Command,
                IdentityFeatures.RefreshSession.RefreshSessionResult>,
            IdentityFeatures.RefreshSession.Handler>(ServiceLifetime.Scoped),
        RegistrationExpectation.Type<
            ICommandHandler<
                IdentityFeatures.Logout.Command,
                IdentityFeatures.Logout.LogoutResult>,
            IdentityFeatures.Logout.Handler>(ServiceLifetime.Scoped),
        RegistrationExpectation.Type<
            ICommandHandler<
                IdentityFeatures.UpdateLocale.Command,
                LocalePreferenceResponse>,
            IdentityFeatures.UpdateLocale.Handler>(ServiceLifetime.Scoped),
        RegistrationExpectation.Type<
            ICommandHandler<
                IdentityFeatures.ChangePassword.Command,
                IdentityFeatures.ChangePassword.ChangePasswordSessionResult>,
            IdentityFeatures.ChangePassword.Handler>(ServiceLifetime.Scoped),
        RegistrationExpectation.Type<
            ICommandHandler<
                IdentityFeatures.SelfServiceProfile.UpdateCommand,
                SelfServiceProfileResponse>,
            IdentityFeatures.SelfServiceProfile.UpdateHandler>(ServiceLifetime.Scoped),

        RegistrationExpectation.Type<IValidator<IdentityFeatures.RegisterAccount.Command>, IdentityFeatures.RegisterAccount.Validator>(ServiceLifetime.Scoped),
        RegistrationExpectation.Type<ICommandHandler<IdentityFeatures.RegisterAccount.Command, RegisterAccountResponse>, IdentityFeatures.RegisterAccount.Handler>(ServiceLifetime.Scoped),
        RegistrationExpectation.Type<ICommandHandler<IdentityFeatures.RecoverAccount.RequestCommand, AccountChallengeAcceptedResponse>, IdentityFeatures.RecoverAccount.RequestHandler>(ServiceLifetime.Scoped),
        RegistrationExpectation.Type<ICommandHandler<IdentityFeatures.RecoverAccount.ConfirmCommand, bool>, IdentityFeatures.RecoverAccount.ConfirmHandler>(ServiceLifetime.Scoped),
        RegistrationExpectation.Self<AllowedOriginValidator>(
            ServiceLifetime.Singleton),
        RegistrationExpectation.Type<
            IConfigureOptions<CorsOptions>,
            IdentityCorsOptionsConfigurator>(ServiceLifetime.Singleton),
        RegistrationExpectation.Type<
            IConfigureOptions<RateLimiterOptions>,
            IdentityRateLimiterPolicyConfigurator>(ServiceLifetime.Singleton),
        RegistrationExpectation.Type<
            IConfigureOptions<RateLimitPolicyErrorCodes>,
            IdentityRateLimiterPolicyConfigurator>(ServiceLifetime.Singleton),
        RegistrationExpectation.Type<
            IConfigureOptions<JsonOptions>,
            IdentityHttpJsonOptionsConfigurator>(ServiceLifetime.Singleton),

        RegistrationExpectation.Self<OrganizationUnitProjectionWriter>(
            ServiceLifetime.Scoped),
        RegistrationExpectation.Self<OrganizationUnitProjectionDirectory>(
            ServiceLifetime.Scoped),
        RegistrationExpectation.Factory<IOrganizationUnitProjectionDirectory>(
            ServiceLifetime.Scoped),
        RegistrationExpectation.Self<OrganizationUnitProjectionBackfillService>(
            ServiceLifetime.Scoped),
        RegistrationExpectation.Self<OrganizationUnitProjectionReconciliationService>(
            ServiceLifetime.Scoped),
        RegistrationExpectation.Self<OrganizationUserUnitChangedIntegrationEventHandler>(
            ServiceLifetime.Scoped),
        RegistrationExpectation.Type<IIntegrationEventHandler, OrganizationUserUnitChangedIntegrationEventHandler>(
            ServiceLifetime.Scoped),
        RegistrationExpectation.Self<OrganizationUnitChangedIntegrationEventHandler>(
            ServiceLifetime.Scoped),
        RegistrationExpectation.Type<
            IIntegrationEventHandler,
            OrganizationUnitChangedIntegrationEventHandler>(
            ServiceLifetime.Scoped),
        // Kafka 订阅实现类在独立实现步骤中创建，此处用运行时反射断言保证类名与命名空间正确。
        new RegistrationExpectation(
            typeof(IIntegrationEventSubscription),
            ServiceLifetime.Scoped,
            RegistrationKind.Type,
            typeof(IdentityModule).Assembly.GetType(
                "Full.NET.Modules.Identity.Features.OrganizationUnitProjection.OrganizationUnitChangedKafkaSubscription")),
        RegistrationExpectation.Type<IIntegrationEventHandler,
            Full.NET.Modules.Identity.Features.HostFileReferences.IdentityProfileMediaUnboundIntegrationEventHandler>(ServiceLifetime.Scoped),
        new RegistrationExpectation(
            typeof(IIntegrationEventHandlerRegistry),
            ServiceLifetime.Singleton,
            RegistrationKind.Type,
            typeof(IdentityModule).Assembly.GetType(
                "Full.NET.Generated.IntegrationEventHandlerRegistry")),
    ];

    private static RegistrationExpectation[] SnapshotIdentityOwnedRegistrations(
        IEnumerable<ServiceDescriptor> services) =>
        services
            .Where(IsIdentityOwnedRegistration)
            .Select(RegistrationExpectation.FromDescriptor)
            .ToArray();

    private static bool IsIdentityOwnedRegistration(ServiceDescriptor descriptor)
    {
        var identityAssembly = typeof(IdentityModule).Assembly;
        return descriptor.ImplementationType?.Assembly == identityAssembly
            || descriptor.ImplementationInstance?.GetType().Assembly
            == identityAssembly
            || descriptor.ImplementationFactory?.Method.DeclaringType?.Assembly
            == identityAssembly
            || ModuleOwnedExternalServiceTypes.Contains(descriptor.ServiceType);
    }

    private static void AssertScheme<THandler>(
        IEnumerable<AuthenticationScheme> schemes,
        string name)
    {
        var scheme = schemes.Single(candidate =>
            string.Equals(candidate.Name, name, StringComparison.Ordinal));
        Assert.AreEqual(typeof(THandler), scheme.HandlerType);
    }

    private enum RegistrationKind
    {
        Type,
        Factory,
        Instance,
    }

    private sealed record RegistrationExpectation(
        Type ServiceType,
        ServiceLifetime Lifetime,
        RegistrationKind Kind,
        Type? ImplementationType)
    {
        internal static RegistrationExpectation Type<TService, TImplementation>(
            ServiceLifetime lifetime) =>
            new(
                typeof(TService),
                lifetime,
                RegistrationKind.Type,
                typeof(TImplementation));

        internal static RegistrationExpectation Self<TService>(
            ServiceLifetime lifetime) =>
            Type<TService, TService>(lifetime);

        internal static RegistrationExpectation Factory<TService>(
            ServiceLifetime lifetime) =>
            new(
                typeof(TService),
                lifetime,
                RegistrationKind.Factory,
                null);

        internal static RegistrationExpectation FromDescriptor(
            ServiceDescriptor descriptor)
        {
            if (descriptor.ImplementationType is not null)
            {
                return new(
                    descriptor.ServiceType,
                    descriptor.Lifetime,
                    RegistrationKind.Type,
                    descriptor.ImplementationType);
            }

            if (descriptor.ImplementationFactory is not null)
            {
                return new(
                    descriptor.ServiceType,
                    descriptor.Lifetime,
                    RegistrationKind.Factory,
                    null);
            }

            return new(
                descriptor.ServiceType,
                descriptor.Lifetime,
                RegistrationKind.Instance,
                descriptor.ImplementationInstance?.GetType());
        }
    }
}
