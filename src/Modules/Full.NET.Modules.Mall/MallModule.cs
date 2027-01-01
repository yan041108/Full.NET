using Full.NET.Abstractions.Messaging;
using Full.NET.Modularity.Modules;
using Full.NET.Modules.Identity.Contracts;
using Full.NET.Modules.Mall.Features;
using Full.NET.Modules.Mall.Persistence;
using Full.NET.Modules.Mall.Serialization;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Hosting;

namespace Full.NET.Modules.Mall;

/// <summary>积分商城按产品准入，数字读物与实物履约使用各自的原单。</summary>
public sealed class MallModule : IFullNetModule
{
    /// <inheritdoc/>
    public string Name => "Mall";

    /// <inheritdoc/>
    public IReadOnlyCollection<string> Dependencies => ["Identity", "Tenancy", "Points"];

    /// <inheritdoc/>
    public void AddServices(IServiceCollection services, IConfiguration configuration)
    {
        AddStore(services);
        services.TryAddScoped<MallAccess>();
        services.TryAddScoped<MallService>();
        services.TryAddScoped<PhysicalMallService>();
        services.TryAddSingleton<PhysicalMallOptions>();
        services.TryAddEnumerable(ServiceDescriptor.Singleton<IAuthorizationCatalogContributor, MallAuthorizationContributor>());
        services.ConfigureHttpJsonOptions(options =>
            options.SerializerOptions.TypeInfoResolverChain.Insert(0, MallJsonContext.Default));
    }

    /// <inheritdoc/>
    public void AddBackgroundServices(IServiceCollection services, IConfiguration configuration)
    {
        AddStore(services);
        services.TryAddEnumerable(ServiceDescriptor.Scoped<IIntegrationEventHandler, OrderHandler>());
        services.TryAddSingleton<PhysicalMallOptions>();
        services.TryAddEnumerable(ServiceDescriptor.Scoped<IIntegrationEventHandler, PhysicalOrderHandler>());
        services.TryAddEnumerable(ServiceDescriptor.Scoped<IIntegrationEventHandler, PhysicalRefundHandler>());
        services.TryAddScoped<PhysicalAddressRetention>();
        services.TryAddEnumerable(ServiceDescriptor.Singleton<IHostedService, PhysicalAddressRetentionWorker>());
    }

    private static void AddStore(IServiceCollection services)
    {
#if FULLNET_AOT_COMPILE
        new MallDapperAotMaterializerContributor().RegisterMaterializers(
            new global::Full.NET.Data.Dapper.DapperAotMaterializerRegistrar());
#endif
        services.TryAddScoped<MallStore>();
    }

    /// <inheritdoc/>
    public void MapEndpoints(IEndpointRouteBuilder endpoints)
    {
        Endpoint.Map(endpoints);
        PhysicalEndpoint.Map(endpoints);
    }
}
