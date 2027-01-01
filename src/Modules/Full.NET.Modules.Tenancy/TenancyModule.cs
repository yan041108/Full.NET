// Tenancy 模块宿主入口；注册租户解析、开通、Host 管理与商业状态门禁。
using FluentValidation;
using Full.NET.Abstractions.Auditing;
using Full.NET.Abstractions.Ids;
using Full.NET.Abstractions.Messaging;
using Full.NET.Abstractions.Tenancy;
using Full.NET.Abstractions.Time;
using Full.NET.Data.Dapper;
using Full.NET.Hosting.Api;
using Full.NET.Hosting.Security;
using Full.NET.Modularity.Modules;
using Full.NET.Modules.Files.Contracts;
using Full.NET.Modules.Identity.Contracts;
using Full.NET.Modules.Tenancy.Auditing;
using Full.NET.Modules.Tenancy.Contracts;
using Full.NET.Modules.Tenancy.Features.GetCurrentTenant;
using Full.NET.Modules.Tenancy.Features.ProvisionTenant;
using Full.NET.Modules.Printing.Contracts;
using Full.NET.Modules.Tenancy.Features.PrintingBridge;
using Full.NET.Modules.Tenancy.Persistence;
using Full.NET.Modules.Tenancy.Resources;
using Full.NET.Modules.Tenancy.Seeding;
using Full.NET.Modules.Tenancy.Serialization;
using Full.NET.Seeding.Abstractions;
using Full.NET.Validation.FluentValidation;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Options;

namespace Full.NET.Modules.Tenancy;

/// <summary>
/// Tenancy 多租户模块入口。负责租户开通（Provision）、租户上下文解析、
/// 授权用户跨租户切换、Host 侧租户管理与禁用、以及基于权威源的租户准入。
/// 解析管道在 BeforeAuthorization 阶段注册，早于授权建立 ICurrentTenant 上下文；
/// 依赖 Identity 模块作为用户与会话的底层基座。
/// </summary>
public sealed class TenancyModule : IFullNetModule
{
    /// <summary>获取 Tenancy 模块在依赖图中的唯一稳定名称。</summary>
    public string Name => "Tenancy";

    /// <summary>获取 Tenancy 模块运行所需的模块依赖；Identity 提供用户与会话的底层基座。</summary>
    public IReadOnlyCollection<string> Dependencies => ["Identity"];

    /// <summary>租户品牌 Logo 走 Files 合同，打印桥接走 Printing 合同；二者均不阻断无对应模块的最小预设。</summary>
    public IReadOnlyCollection<string> OptionalContractDependencies => ["Files", "Printing"];

    /// <summary>
    /// 注册 Tenancy 模块的应用服务：租户解析与上下文、租户开通、租户生命周期/配额/订阅/权益管理、
    /// 租户品牌、跨租户切换查询/命令处理器、租户目录投影与 Host 侧管理服务，以及授权目录、
    /// 错误资源与 AOT 物化器。
    /// </summary>
    public void AddServices(
        IServiceCollection services,
        IConfiguration configuration)
    {
        Persistence.TenancyLogTimelineSources.Register(services);
        AddMigrationServices(services, configuration);

        services.TryAddEnumerable(ServiceDescriptor.Singleton<
            IAuthorizationCatalogContributor,
            TenancyAuthorizationContributor>());
        services.TryAddEnumerable(ServiceDescriptor.Singleton<
            IErrorResourceSource,
            TenancyErrorResourceSource>());
        AddBackgroundServicesCore(services, configuration, workerHost: false);
        services.AddScoped<
            IQueryHandler<GetCurrentTenantQuery, TenantSummary>,
            Features.GetCurrentTenant.Handler>();
        services.AddScoped<ITenantResolver, TenantResolver>();
        services.AddScoped<IActiveTenantContextResolver>(provider =>
            (TenantResolver)provider.GetRequiredService<ITenantResolver>());
        services.AddScoped<
            IQueryHandler<
                Features.GetAvailableTenants.Query,
                TenantContextSummary[]>,
            Features.GetAvailableTenants.Handler>();
        services.AddScoped<
            ICommandHandler<
                Features.ChangeTenantContext.Command,
                TenantContextTokenResponse>,
            Features.ChangeTenantContext.Handler>();
        services.TryAddScoped<
            ITransactionalDomainAuditWriter<TenancyDomainAuditWrite>,
            TenancyDomainAuditWriter>();
        services.TryAddScoped<Features.ManageHostTenants.HostTenantQueryService>();
        services.TryAddScoped<IPrintingTenantProfileBindingSource, TenancyPrintingTenantProfileBindingSource>();
        services.TryAddScoped<Features.ManageHostTenants.TenantHostPackageBinder>();
        services.AddScoped<Features.ManageHostTenants.HostTenantManagementService>();
        services.AddScoped<Features.ManageHostTenants.HostTenantDirectoryQueryService>();
        services.TryAddScoped<ITenantActivityReadPort>(provider =>
            provider.GetRequiredService<Directories.ActiveTenantDirectory>());
        services.AddScoped<Features.ManageHostTenantPackages.HostTenantPackageQueryService>();
        services.AddScoped<Features.ManageHostTenantPackages.HostTenantPackageManagementService>();
        services.AddScoped<Features.ManageTenantLifecycle.TenantCommercialReactivateGate>();
        services.AddScoped<Features.ManageTenantLifecycle.TenantLifecycleManagementService>();
        services.AddScoped<Features.ManageTenantLifecycle.TenantLifecycleWriteGuard>();
        services.AddScoped<Features.ManageTenantEntitlements.TenantEntitlementManagementService>();
        services.AddScoped<Features.ManageTenantSubscriptions.TenantSubscriptionQueryService>();
        services.AddScoped<Features.ManageTenantSubscriptions.TenantSubscriptionManagementService>();
        services.TryAddScoped<Features.SubscriptionBilling.TenantPackageOfferService>();
        services.TryAddScoped<Features.SubscriptionBilling.TenantSubscriptionRenewalPreviewService>();
        services.TryAddScoped<Features.SubscriptionBilling.TenantSubscriptionInvoiceQueryService>();
        services.TryAddScoped<ITenantQuotaReservationService, Features.ReserveTenantQuota.TenantQuotaReservationService>();
        services.AddScoped<Features.ReserveTenantQuota.TenantQuotaReservationService>();
        services.AddScoped<ITenantMemberSeatQuotaPort, Features.ReserveTenantQuota.TenantMemberSeatQuotaPort>();
        services.AddScoped<Features.ManageTenantEntitlements.TenantEntitlementBackfillService>();
        services.AddScoped<Features.ManageTenantQuota.TenantQuotaManagementService>();
        services.AddScoped<Features.ManageTenantQuota.TenantQuotaUsageQueryService>();
        services.AddScoped<Features.ManageTenantQuota.TenantQuotaUsageDiagnosticService>();
        services.AddScoped<Features.ReconcileQuotaReservationMetricIds.TenantQuotaMetricIdReconciliationService>();
        services.AddScoped<Features.ReconcileQuotaUsageBaseline.TenantQuotaUsageBaselineService>();
        services.AddScoped<Features.TenantBranding.TenantBrandingService>();
        services.AddScoped<Features.TenantBranding.TenantBrandingMediaService>();
        services.TryAddEnumerable(ServiceDescriptor.Scoped<
            IHostFileRetentionContributor,
            Features.HostFileReferences.TenancyHostFileRetentionContributor>());
        services.TryAddEnumerable(ServiceDescriptor.Scoped<
            IHostFileReferenceClaimProbe,
            Features.HostFileReferences.TenancyTenantLogoReferenceProbe>());
        services.TryAddEnumerable(ServiceDescriptor.Scoped<IIntegrationEventHandler,
            Features.HostFileReferences.TenantLogoUnboundIntegrationEventHandler>());
        services.TryAddEnumerable(ServiceDescriptor.Scoped<
            IHostDashboardTenantMetricsReader,
            HostDashboard.HostDashboardTenantMetricsReader>());
        services.ConfigureHttpJsonOptions(options =>
        {
            options.SerializerOptions.TypeInfoResolverChain.Insert(0, TenancyJsonSerializerContext.Default);
            options.SerializerOptions.TypeInfoResolverChain.Insert(0, Features.ProductReferralFeedJson.Default);
        });
#if FULLNET_AOT_COMPILE
        new Persistence.TenancyDapperAotMaterializerContributor()
            .RegisterMaterializers(new DapperAotMaterializerRegistrar());
#endif
    }

    /// <summary>
    /// 注册 Migrator/Seed 阶段所需的 Tenancy 服务：租户上下文访问器、Tenancy 选项校验、
    /// Saas 默认引导、租户开通命令与服务及本地租户种子贡献者。
    /// </summary>
    public void AddMigrationServices(
        IServiceCollection services,
        IConfiguration configuration)
    {
#if FULLNET_AOT_COMPILE
        Persistence.TenancyDapperAotMaterializerContributor.RegisterMigrationMaterializers(new global::Full.NET.Data.Dapper.DapperAotMaterializerRegistrar());
#endif
        AddTenantContextAccessor(services);
        AddTenancyOptionsOnce(services, configuration);
        services.AddOptions<TenancyCommercialOptions>()
            .Configure<IConfiguration>((options, config) =>
            {
                config.GetSection(TenancyCommercialOptions.SectionName).Bind(options);
                var preset = config["FullNet:Modules:Preset"];
                if (string.Equals(preset, "Saas", StringComparison.OrdinalIgnoreCase))
                {
                    options.RequirePackageOrSubscriptionOnReactivate = true;
                    options.BootstrapEntitlementEnforcementPhase =
                        Contracts.TenantEntitlementEnforcementPhases.Enforced;
                }
            });
        services.AddHostedService<TenancySaasDefaultsBootstrapHostedService>();
        services.AddFullNetFluentValidation<ProvisionTenantCommand, TenantSummary>();
        services.TryAddScoped<
            IValidator<ProvisionTenantCommand>,
            ProvisionTenantCommandValidator>();
        services.TryAddSingleton<IClock, SystemClock>();
        services.TryAddSingleton<IIdGenerator, GuidV7IdGenerator>();
        services.AddScoped<
            ICommandHandler<ProvisionTenantCommand, TenantSummary>,
            Features.ProvisionTenant.Handler>();
        services.AddScoped<ITenantProvisioningService, TenantProvisioningService>();
        // 开通编排需要查询最终状态，Migrator 的种子闭包必须能独立解析。
        services.TryAddScoped<Features.ManageHostTenants.HostTenantQueryService>();
        // Migrator 只走 AddMigrationServices；Identity Baseline 种子经消费方 Port 枚举活动租户。
        services.TryAddScoped<Directories.ActiveTenantDirectory>();
        services.TryAddScoped<IIdentityActiveTenantDirectory>(provider =>
            provider.GetRequiredService<Directories.ActiveTenantDirectory>());
        services.TryAddEnumerable(ServiceDescriptor.Scoped<
            IDataSeedContributor,
            LocalTenantSeedContributor>());
        services.TryAddEnumerable(ServiceDescriptor.Scoped<
            IDataSeedContributor,
            TenancyEntitlementCatalogBaselineSeedContributor>());
    }

    /// <summary>
    /// 映射 Tenancy 模块的 HTTP API 端点：当前租户查询、可用租户列表、跨租户切换、租户品牌、
    /// Host 侧租户/套餐/生命周期/权益/订阅/配额管理以及配额对账接口。
    /// </summary>
    public void MapEndpoints(IEndpointRouteBuilder endpoints)
    {
        var group = endpoints.MapGroup("/api/v1/tenancy").WithTags("Tenancy");
        Features.GetCurrentTenant.Endpoint.Map(group);
        Features.ProductReferralFeedEndpoint.Map(endpoints);
        Features.GetAvailableTenants.Endpoint.Map(group);
        Features.ChangeTenantContext.Endpoint.Map(group);
        Features.TenantBranding.Endpoint.Map(group);
        Features.ManageHostTenants.Endpoint.Map(endpoints);
        Features.ManageHostTenantPackages.Endpoint.Map(endpoints);
        Features.ManageTenantLifecycle.Endpoint.Map(endpoints);
        Features.ManageTenantEntitlements.Endpoint.Map(endpoints);
        Features.ManageTenantSubscriptions.Endpoint.Map(endpoints);
        Features.SubscriptionBilling.Endpoint.Map(endpoints);
        Features.ReserveTenantQuota.Endpoint.Map(endpoints);
        Features.ManageTenantQuota.Endpoint.Map(endpoints);
        Features.ReconcileQuotaReservationMetricIds.Endpoint.Map(endpoints);
        Features.ReconcileQuotaUsageBaseline.Endpoint.Map(endpoints);
    }

    /// <summary>
    /// 注册 Worker 的租户解析、活动目录、功能权益与文件配额 Port，后台不得回退为空配额实现。
    /// </summary>
    public void AddBackgroundServices(
        IServiceCollection services,
        IConfiguration configuration) => AddBackgroundServicesCore(services, configuration, workerHost: true);

    private static void AddBackgroundServicesCore(IServiceCollection services, IConfiguration configuration, bool workerHost)
    {
        services.TryAddScoped<IProductAdmission, Features.ProductAdmissionDirectory>();
        services.TryAddScoped<IProductRegionDirectory, Features.ProductRegionDirectory>();
        services.TryAddScoped<IProductLearningSource, Features.ProductLearningSource>();
        services.TryAddScoped<IProductActivationSource, Features.ProductActivationSource>();
        services.TryAddScoped<IProductRegistrationSource, Features.ProductRegistrationSource>();
        services.TryAddScoped<IProductReferralMilestoneSource, Features.ProductReferralMilestoneSource>();
        services.TryAddScoped<Features.ProductReferralFeed>();
        services.TryAddScoped<IProductReferralFeed>(provider => provider.GetRequiredService<Features.ProductReferralFeed>());
#if FULLNET_AOT_COMPILE
        new Persistence.TenancyDapperAotMaterializerContributor()
            .RegisterMaterializers(
                new global::Full.NET.Data.Dapper.DapperAotMaterializerRegistrar());
#endif
        AddTenantContextAccessor(services);
        AddTenancyOptionsOnce(services, configuration);
        services.AddHttpContextAccessor();
        services.TryAddScoped<HttpRequestAuthorityMemo>();
        // Worker 文件恢复也会解析租户文件服务；活动目录不能只由 API 入口提供。
        services.TryAddScoped<Directories.ActiveTenantDirectory>();
        services.TryAddScoped<IIdentityActiveTenantDirectory>(provider =>
            provider.GetRequiredService<Directories.ActiveTenantDirectory>());
        services.AddScoped<ITenantResolver, TenantResolver>();
        services.AddScoped<IActiveTenantContextResolver>(provider =>
            (TenantResolver)provider.GetRequiredService<ITenantResolver>());
        // 文件恢复在 Worker 使用原操作键确认配额，不能回退到 Files 的空端口。
        services.TryAddSingleton<IClock, SystemClock>();
        services.TryAddSingleton<IIdGenerator, GuidV7IdGenerator>();
        // 审批恢复可在 Worker 启动工作流；沿用真实权益判定，不能因后台入口缺少注册而失效。
        services.TryAddScoped<Features.ManageTenantEntitlements.TenantEntitlementQueryService>();
        services.TryAddScoped<ITenantFeatureEntitlementPort, Features.ManageTenantEntitlements.TenantFeatureEntitlementPort>();
        services.TryAddScoped<ITenantQuotaReservationService, Features.ReserveTenantQuota.TenantQuotaReservationService>();
        services.Replace(ServiceDescriptor.Scoped<ITenantFileStorageQuotaPort, Features.ReserveTenantQuota.TenantFileStorageQuotaPort>());
        services.Replace(ServiceDescriptor.Scoped<ITenantMemberSeatQuotaPort, Features.ReserveTenantQuota.TenantMemberSeatQuotaPort>());
        services.TryAddScoped<Features.ManageHostTenants.TenantHostPackageBinder>();
        services.TryAddScoped<Features.SubscriptionBilling.TenantSubscriptionWriteBoundary>();
        services.TryAddScoped<ITransactionalDomainAuditWriter<TenancyDomainAuditWrite>, TenancyDomainAuditWriter>();
        services.TryAddScoped<Features.SubscriptionBilling.TenantSubscriptionBillingService>();
        services.TryAddScoped<ITenantSubscriptionBillingPort>(provider => provider.GetRequiredService<Features.SubscriptionBilling.TenantSubscriptionBillingService>());
        services.TryAddScoped<Features.SubscriptionBilling.TenantSubscriptionExpirySweep>();
        if (workerHost) services.AddHostedService<Features.SubscriptionBilling.TenantSubscriptionExpiryWorker>();
        // Worker 也必须核对 Logo Pending 的权威代际，活动目录由公共注册提供。
        services.TryAddEnumerable(ServiceDescriptor.Scoped<IHostFileReferenceClaimProbe, Features.HostFileReferences.TenancyTenantLogoReferenceProbe>());
        services.TryAddEnumerable(ServiceDescriptor.Scoped<IIntegrationEventHandler, Features.HostFileReferences.TenantLogoUnboundIntegrationEventHandler>());
        services.TryAddScoped<ITenantActivityReadPort>(provider => provider.GetRequiredService<Directories.ActiveTenantDirectory>());
    }

    /// <summary>
    /// API 会同时走 AddMigrationServices 与 AddBackgroundServices，重复 Bind 会让 HostDomains 数组叠加并触发启动校验失败。
    /// </summary>
    private static void AddTenancyOptionsOnce(
        IServiceCollection services,
        IConfiguration configuration)
    {
        if (services.Any(descriptor =>
                descriptor.ServiceType == typeof(IValidateOptions<TenancyOptions>)))
        {
            return;
        }

        services.AddOptions<TenancyOptions>()
            .Bind(configuration.GetSection(TenancyOptions.SectionName))
            .ValidateOnStart();
        services.TryAddEnumerable(ServiceDescriptor.Singleton<
            IValidateOptions<TenancyOptions>,
            TenancyOptionsValidator>());
    }

    /// <summary>
    /// Migrator Seed/开通与 Outbox 写入都依赖宿主租户上下文；必须在迁移闭包中注册，不能仅留在 Worker 后台能力里。
    /// </summary>
    private static void AddTenantContextAccessor(IServiceCollection services)
    {
        services.TryAddScoped<CurrentTenantAccessor>();
        services.TryAddScoped<ICurrentTenant>(provider =>
            provider.GetRequiredService<CurrentTenantAccessor>());
        services.TryAddScoped<ICurrentTenantContextWriter>(provider =>
            provider.GetRequiredService<CurrentTenantAccessor>());
    }

    /// <summary>
    /// 租户解析必须在认证之后、授权之前建立上下文，因此只在 <see cref="ModulePipelineStage.BeforeAuthorization"/> 注册。
    /// </summary>
    public void UseModuleMiddleware(IApplicationBuilder app, ModulePipelineStage stage)
    {
        if (stage == ModulePipelineStage.BeforeAuthorization)
        {
            app.UseMiddleware<TenantResolutionMiddleware>();
        }
    }
}
