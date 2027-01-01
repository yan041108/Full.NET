using Full.NET.Abstractions.Ids;
using Full.NET.Abstractions.Time;
using Full.NET.Modularity.Modules;
using Full.NET.Modules.Identity.Contracts;
using Full.NET.Modules.Points.Features;
using Full.NET.Modules.Points.Contracts;
using Full.NET.Abstractions.Messaging;
using Full.NET.Modules.Points.Persistence;
using Full.NET.Modules.Points.Serialization;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;

namespace Full.NET.Modules.Points;

/// <summary>积分模块。独立运行时只维护本地账本，不向未装配的业务模块发送回执。</summary>
public sealed class PointsModule : IFullNetModule
{
    /// <inheritdoc/>
    public string Name => "Points";

    /// <inheritdoc/>
    public IReadOnlyCollection<string> Dependencies => ["Identity", "Tenancy"];

    /// <inheritdoc/>
    public void AddServices(IServiceCollection services, IConfiguration configuration)
    {
        AddLedger(services);
        services.TryAddScoped<PointsAccess>();

        services.TryAddEnumerable(ServiceDescriptor.Singleton<IAuthorizationCatalogContributor, PointsAuthorizationContributor>());
        services.ConfigureHttpJsonOptions(options =>
            options.SerializerOptions.TypeInfoResolverChain.Insert(0, PointsJsonContext.Default));
    }

    /// <inheritdoc/>
    public void AddBackgroundServices(IServiceCollection services, IConfiguration configuration)
    {
        AddLedger(services);
        services.AddHostedService<PointsExpiryWorker>();
    }

    /// <summary>只在 Growth 与 Points 同时选中时绑定投递路径，独立积分计划不产生孤立回执。</summary>
    /// <param name="services">当前宿主的服务集合。</param>
    /// <param name="worker">仅 Worker 负责消费申请。</param>
    public static void AddGrowthRouting(IServiceCollection services, bool worker)
    {
        services.TryAddScoped<GrowthReceiptWriter>();
        if (worker)
        {
            services.TryAddEnumerable(ServiceDescriptor.Scoped<IIntegrationEventHandler, GrowthRewardHandler>());
            services.TryAddEnumerable(ServiceDescriptor.Scoped<IIntegrationEventHandler, ReferralBudgetHandler>());
            services.TryAddEnumerable(ServiceDescriptor.Scoped<IIntegrationEventHandler, ReferralSettlementHandler>());
            services.TryAddScoped<ReferralPaymentAdmission>();
            services.TryAddEnumerable(ServiceDescriptor.Scoped<IIntegrationEventHandler, ReferralInstallmentHandler>());
            services.TryAddScoped<ReferralAppealProcessor>();
            services.TryAddEnumerable(ServiceDescriptor.Scoped<IIntegrationEventHandler, ReferralAppealHandler>());
        }
    }

    private static void AddLedger(IServiceCollection services)
    {
#if FULLNET_AOT_COMPILE
        new PointsDapperAotMaterializerContributor().RegisterMaterializers(
            new global::Full.NET.Data.Dapper.DapperAotMaterializerRegistrar());
#endif
        services.TryAddSingleton<IClock, SystemClock>();
        services.TryAddSingleton<IIdGenerator, GuidV7IdGenerator>();
        services.TryAddScoped<PointsStore>();
        services.TryAddScoped<IPointsProgramReader, PointsProgramReader>();
        services.TryAddScoped<IReferralBudgetReader, ReferralBudgetReader>();
        services.TryAddScoped<IReferralAppealReader, ReferralAppealReader>();
        services.TryAddScoped<ICampaignSpendReader>(sp => sp.GetRequiredService<PointsStore>());
        services.TryAddScoped<PointsService>();
        services.TryAddScoped<IMallLedger, MallLedger>();
        services.TryAddScoped<IMallItemLedger, MallLedger>();
    }

    /// <inheritdoc/>
    public void MapEndpoints(IEndpointRouteBuilder endpoints)
    {
        Endpoint.Map(endpoints);
        ReferralAppealFundEndpoint.Map(endpoints);
    }
}
