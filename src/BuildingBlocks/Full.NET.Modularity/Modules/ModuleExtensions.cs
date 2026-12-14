using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;

namespace Full.NET.Modularity.Modules;

/// <summary>
/// 模块装配辅助扩展；提供从模块注册、端点映射、中间件注入到目录快照物化的完整链式 API，
/// 供宿主 Composition 层在启动时以声明式方式编排模块。
/// </summary>
public static class ModuleExtensions
{
    /// <summary>
    /// 通过无参构造器实例化并注册模块；适用于不含启动时参数的标准模块。
    /// </summary>
    /// <typeparam name="TModule">有公开无参构造器的模块实现。</typeparam>
    /// <param name="services">已安装模块基础设施的宿主服务集合。</param>
    /// <param name="configuration">传给模块服务注册回调的宿主配置。</param>
    /// <returns>原服务集合，供链式装配。</returns>
    /// <exception cref="InvalidOperationException">未安装模块基础设施，或模块注册声明无效。</exception>
    public static IServiceCollection AddFullNetModule<TModule>(
        this IServiceCollection services,
        IConfiguration configuration)
        where TModule : class, IFullNetModule, new()
        => services.AddFullNetModule(new TModule(), configuration);

    /// <summary>
    /// 注册一个已实例化的模块，供集中目录以统一顺序装配，避免宿主复制模块清单。
    /// </summary>
    /// <param name="services">已安装模块基础设施的宿主服务集合。</param>
    /// <param name="module">要登记并立即执行服务注册回调的模块。</param>
    /// <param name="configuration">传给模块服务注册回调的宿主配置。</param>
    /// <returns>原服务集合，供链式装配。</returns>
    /// <remarks>服务注册回调按调用顺序立即执行，不等待依赖排序。回调失败时应终止装配，不在同一集合重试。</remarks>
    /// <exception cref="InvalidOperationException">未安装模块基础设施，或模块注册声明无效。</exception>
    public static IServiceCollection AddFullNetModule(
        this IServiceCollection services,
        IFullNetModule module,
        IConfiguration configuration)
    {
        var registry = GetRegisteredRegistry(services);
        registry.Add(module);
        module.AddServices(services, configuration);
        return services;
    }

    /// <summary>
    /// 按模块依赖顺序遍历所有已注册模块，依次调用其 <see cref="IFullNetModule.MapEndpoints"/>，
    /// 不替代端点授权或宿主中间件顺序配置。
    /// </summary>
    /// <param name="endpoints">能够从已构建服务提供器解析模块注册表的路由构建器。</param>
    /// <returns>已经应用所有模块路由映射的原构建器。</returns>
    /// <exception cref="InvalidOperationException">未注册模块基础设施，或模块依赖图无效。</exception>
    public static IEndpointRouteBuilder MapFullNetModules(
        this IEndpointRouteBuilder endpoints)
    {
        var registry = endpoints.ServiceProvider
            .GetRequiredService<FullNetModuleRegistry>();
        foreach (var module in registry.GetOrderedModules())
        {
            module.MapEndpoints(endpoints);
        }

        return endpoints;
    }

    /// <summary>
    /// 在指定管道阶段按模块依赖顺序统一应用各模块中间件，使宿主无需直接引用具体模块。
    /// </summary>
    /// <param name="app">承载宿主管道和模块注册表的应用构建器。</param>
    /// <param name="stage">由宿主选择的管道阶段；应在对应位置调用。</param>
    /// <returns>原应用构建器，不创建新管道。</returns>
    /// <exception cref="InvalidOperationException">未注册模块基础设施，或模块依赖图无效。</exception>
    public static IApplicationBuilder UseFullNetModuleMiddleware(
        this IApplicationBuilder app,
        ModulePipelineStage stage)
    {
        var registry = app.ApplicationServices
            .GetRequiredService<FullNetModuleRegistry>();
        foreach (var module in registry.GetOrderedModules())
        {
            module.UseModuleMiddleware(app, stage);
        }

        return app;
    }

    /// <summary>
    /// 读取服务集合中已注册的模块注册表实例，供 Composition 在装配期物化只读清单。
    /// </summary>
    /// <param name="services">已安装模块基础设施的服务集合。</param>
    /// <returns>装配使用的原注册表实例，不构建服务提供器。</returns>
    /// <exception cref="InvalidOperationException">找不到以实例形式登记的模块注册表。</exception>
    public static FullNetModuleRegistry GetFullNetModuleRegistry(
        this IServiceCollection services) =>
        GetRegisteredRegistry(services);

    /// <summary>
    /// 基于当前注册表物化不可变模块清单，并注册为单例供 Host 只读查询。
    /// </summary>
    /// <param name="services">已完成模块注册的宿主服务集合。</param>
    /// <param name="descriptorFactory">为当前模块生成与其注册键一致的描述符。</param>
    /// <returns>原服务集合；成功时以新快照替换既有目录服务注册。</returns>
    /// <exception cref="ArgumentNullException">未提供描述符工厂。</exception>
    /// <exception cref="InvalidOperationException">模块基础设施缺失、依赖图无效或描述符无效。</exception>
    public static IServiceCollection AddFullNetModuleCatalogSnapshot(
        this IServiceCollection services,
        Func<IFullNetModule, FullNetModuleDescriptor> descriptorFactory)
    {
        ArgumentNullException.ThrowIfNull(descriptorFactory);
        var registry = GetRegisteredRegistry(services);
        var snapshot = FullNetModuleCatalogSnapshot.FromRegistry(
            registry,
            descriptorFactory);
        // Api Profile 必须替换 AddFullNetModularity 注册的空清单。
        services.RemoveAll<IFullNetModuleCatalog>();
        services.AddSingleton<IFullNetModuleCatalog>(snapshot);
        return services;
    }

    internal static FullNetModuleRegistry GetRegisteredRegistry(
        IServiceCollection services)
    {
        var descriptor = services.LastOrDefault(
            item => item.ServiceType == typeof(FullNetModuleRegistry));
        return descriptor?.ImplementationInstance as FullNetModuleRegistry
            ?? throw new InvalidOperationException(
                "Call AddFullNetModularity before registering modules.");
    }
}
