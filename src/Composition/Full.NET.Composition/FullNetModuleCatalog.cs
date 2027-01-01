#region FullNetModules Ai
using Full.NET.AI.Abstractions.Credentials;
using Full.NET.Agents.Runtime;
using OpenTelemetry.Metrics;
using OpenTelemetry.Trace;
using Full.NET.AI.Abstractions.Models;
using Full.NET.AI.Providers.Http;
using Full.NET.AI.Abstractions.Connectivity;
using Full.NET.AI.Providers.OpenAI;
using Full.NET.AI.Providers.Ollama;
using Full.NET.AI.Providers.AzureOpenAI;
using Microsoft.Extensions.DependencyInjection.Extensions;
#endregion
using Full.NET.Modularity.Messaging;
using Full.NET.Modularity.Modules;
using Full.NET.Modules.Identity;
using Full.NET.Modules.Tenancy;
using Full.NET.Modules.Organization;
using Full.NET.Modules.Settings;
using Full.NET.Modules.Auditing;
using Full.NET.Modules.Files;
using Full.NET.Modules.Document;
using Full.NET.Modules.Notifications;
using Full.NET.Modules.Calendar;
using Full.NET.Modules.Platform;
using Full.NET.Modules.Regions;
using Full.NET.Modules.Jobs;
using Full.NET.Modules.Messaging;
using Full.NET.Modules.CodeGeneration;
using Full.NET.Modules.SerialNumbers;
using Full.NET.Modules.DataApproval;
using Full.NET.Modules.ImportExport;
using Full.NET.Modules.Reporting;
using Full.NET.Modules.Printing;
using Full.NET.Modules.Ai;
using Full.NET.Modules.Payments;
using Full.NET.Modules.GoView;
using Full.NET.Modules.K3Cloud;
using Full.NET.Modules.Ocr;
using Full.NET.Modules.Points;
using Full.NET.Modules.Growth;
using Full.NET.Modules.Mall;
using Full.NET.Modules.ObservabilityAdmin;
using Full.NET.Modules.Workflow;
using Full.NET.Modules.Mqtt;
using Full.NET.Modules.Webhooks;
using Full.NET.Modules.Cryptography;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;

namespace Full.NET.Composition;

/// <summary>
/// 集中维护官方模块与宿主 Profile 的显式映射，禁止宿主各自复制模块清单。
/// </summary>
/// <remarks>
/// <para>Composition 组合根是代码库中<strong>唯一</strong>允许直接引用具体模块实现类型（如 <c>IdentityModule</c>）的位置。
/// 宿主项目（Api/Worker/Migrator）必须通过本类提供的扩展方法完成装配，禁止自行 new 模块实例或调用 <c>AddModule{T}</c>。</para>
/// <para>模块注册遵循依赖顺序：先置模块（Tenancy→Identity→Organization）优先注册，
/// 保证下游业务模块解析基础设施时无顺序依赖问题。</para>
/// </remarks>
public static class FullNetModuleCatalog
{
    /// <summary>
    /// 浏览器管理端使用的精确来源 CORS 策略名称。
    /// </summary>
    /// <remarks>
    /// 由 IdentityModule 统一定义，API Host 通过 <c>UseCors(BrowserCorsPolicy)</c> 启用，
    /// 允许管理端前端域名访问后端 API。
    /// </remarks>
    public const string BrowserCorsPolicy = IdentityModule.BrowserCorsPolicy;

    /// <summary>
    /// 按宿主 Profile 注册完整模块或最小后台能力。
    /// </summary>
    /// <param name="services">宿主 DI 服务集合。</param>
    /// <param name="configuration">宿主配置根，用于绑定模块级 Options。</param>
    /// <param name="profile">宿主角色装配 Profile，决定启用的注入入口。</param>
    /// <returns>链式返回 <paramref name="services"/>。</returns>
    /// <remarks>
    /// <para>显式逐个调用 <c>AddModule{T}</c>，<strong>不做</strong>程序集扫描，保证依赖关系可见且可被架构测试断言。</para>
    /// <para>按 Profile 选择性注入：</para>
    /// <list type="table">
    /// <listheader>
    /// <term>Profile</term>
    /// <description>调用的注入入口</description>
    /// </listheader>
    /// <item>
    /// <term><see cref="FullNetHostProfile.Api"/></term>
    /// <description><c>AddServices(services, config)</c> + 物化只读目录快照</description>
    /// </item>
    /// <item>
    /// <term><see cref="FullNetHostProfile.Worker"/></term>
    /// <description><c>AddBackgroundServices(services, config)</c>（只装配后台消费者最小依赖）</description>
    /// </item>
    /// <item>
    /// <term><see cref="FullNetHostProfile.Migrator"/></term>
    /// <description><c>AddMigrationServices(services, config)</c>（只装配迁移/初始化领域服务）</description>
    /// </item>
    /// <item>
    /// <term><see cref="FullNetHostProfile.Test"/></term>
    /// <description>由测试项目自行控制模块子集，宿主入口不直接使用</description>
    /// </item>
    /// </list>
    /// </remarks>
    public static IServiceCollection AddFullNetApplicationModules(
        this IServiceCollection services,
        IConfiguration configuration,
        FullNetHostProfile profile) =>
        services.AddFullNetApplicationModules(configuration, profile, []);

    /// <summary>合并官方预设与应用组合根的静态模块清单，先验证依赖再按角色注册。</summary>
    /// <param name="services">宿主服务集合。</param>
    /// <param name="configuration">官方预设及模块配置。</param>
    /// <param name="profile">API、Worker 或 Migrator 角色。</param>
    /// <param name="applicationModules">应用拥有的静态实例，不通过配置或程序集扫描加载。</param>
    /// <returns>宿主服务集合。</returns>
    public static IServiceCollection AddFullNetApplicationModules(
        this IServiceCollection services, IConfiguration configuration, FullNetHostProfile profile,
        IReadOnlyList<IFullNetModule> applicationModules)
    {
        ArgumentNullException.ThrowIfNull(services);
        ArgumentNullException.ThrowIfNull(configuration);
        ArgumentNullException.ThrowIfNull(applicationModules);
        if (profile is not (FullNetHostProfile.Api or FullNetHostProfile.Worker or FullNetHostProfile.Migrator))
        {
            throw new ArgumentOutOfRangeException(nameof(profile), profile, "未知的 Full.NET 宿主 Profile。");
        }
        var applications = applicationModules.ToArray();
        var hostModules = ResolveHostModules(configuration, applications);
        // 区块声明编译依赖，运行时仍须同时启用双方，迁移宿主不参与联合注册。
        #region FullNetModules Growth Points
        if (profile != FullNetHostProfile.Migrator && hostModules.Any(module => module is GrowthModule)
            && hostModules.Any(module => module is PointsModule))
            PointsModule.AddGrowthRouting(services, profile == FullNetHostProfile.Worker);
        #endregion
        var applicationNames = applications.Select(module => module.Name).ToHashSet(StringComparer.Ordinal);

        switch (profile)
        {
            case FullNetHostProfile.Api:
                services.AddFullNetModularity();
                var apiModules = hostModules;
                #region FullNetModules Ai
                // Provider 消费 Ai 的请求凭据作用域；裁剪 Ai 模块时不能留下悬空依赖。
                if (apiModules.Any(module => module is AiModule))
                {
                    AddAiProviderServices(services, configuration);
                }
                #endregion
                foreach (var module in apiModules)
                {
                    services.AddFullNetModule(module, configuration);
                }

                // 只读模块清单必须在全部模块注册后物化，禁止运行时再追加或编译加载。
                services.AddFullNetModuleCatalogSnapshot(module => applicationNames.Contains(module.Name)
                    ? CreateDescriptor(module, FullNetModuleSourceClassification.Application)
                    : CreateOfficialDescriptor(module));
                services.AddSingleton<IFullNetModuleSelectionPreview>(
                    _ => new FullNetModuleSelectionPreview(CreateAllModules()));
                break;

            case FullNetHostProfile.Migrator:
                services.AddFullNetModularity();
                foreach (var module in hostModules)
                {
                    module.AddMigrationServices(services, configuration);
                }

                break;

            case FullNetHostProfile.Worker:
            {
                // Worker 只装配各模块声明的后台能力，避免把 HTTP、认证和完整模块依赖图带入后台进程。
                var workerModules = hostModules;
                #region FullNetModules Ai
                if (workerModules.Any(module => module is AiModule))
                {
                    AddAiProviderServices(services, configuration);
                }
                #endregion

                foreach (var module in workerModules)
                {
                    module.AddBackgroundServices(services, configuration);
                }

                break;
            }

            default:
                throw new ArgumentOutOfRangeException(
                    nameof(profile),
                    profile,
                    "未知的 Full.NET 宿主 Profile。");
        }

        return services;
    }

    // 在修改服务集合之前验证完整图，不能因 API、Worker、Migrator 的入口不同而漏过依赖。
    private static IReadOnlyList<IFullNetModule> ResolveHostModules(
        IConfiguration configuration, IReadOnlyList<IFullNetModule> applications)
    {
        var official = CreateModules(configuration);
        if (applications.Count == 0) return official;
        var registry = new FullNetModuleRegistry();
        foreach (var module in official) registry.Add(module);
        foreach (var module in applications)
        {
            ArgumentNullException.ThrowIfNull(module);
            if (FullNetModuleSelection.IsOfficialModuleName(module.Name))
            {
                throw new InvalidOperationException($"应用模块不得占用官方模块键：{module.Name}。");
            }
            registry.Add(module);
        }
        var ordered = registry.GetOrderedModules();
        var applicationNames = applications.Select(module => module.Name).ToHashSet(StringComparer.Ordinal);
        // 可选契约不参与必需闭包；未安装官方实现仍是已知来源，应用来源须在静态清单中声明。
        foreach (var module in applications)
        {
            foreach (var optionalDependency in module.OptionalContractDependencies)
            {
                if ((!FullNetModuleSelection.IsOfficialModuleName(optionalDependency)
                        && !applicationNames.Contains(optionalDependency))
                    || module.Dependencies.Contains(optionalDependency, StringComparer.Ordinal))
                {
                    throw new InvalidOperationException($"模块“{module.Name}”包含无效或重复的可选契约依赖“{optionalDependency}”。");
                }
            }
        }
        return ordered;
    }

    /// <summary>
    /// 官方模块的唯一集中清单；新增模块只在此追加一行。
    /// </summary>
    /// <remarks>
    /// Composition 项目引用全部实现以形成编译闭包；<see cref="CreateModules"/> 按
    /// <c>FullNet:Modules</c> 配置裁剪运行时注册子集。
    /// </remarks>
    private static IReadOnlyList<IFullNetModule> CreateAllModules() =>
    [
        new IdentityModule(),
        new AuditingModule(),
        new FilesModule(),
        new DocumentModule(),
        new NotificationsModule(),
        new CalendarModule(),
        new PlatformModule(),
        new RegionsModule(),
        new JobsModule(),
        new MessagingModule(),
        new TenancyModule(),
        new OrganizationModule(),
        new ImportExportModule(),
        new ReportingModule(),
        new PrintingModule(),
        new AiModule(),
        new PaymentsModule(),
        new GoViewModule(),
        new K3CloudModule(),
        new OcrModule(),
        new PointsModule(),
        new GrowthModule(),
        new MallModule(),
        new SettingsModule(),
        new CodeGenerationModule(),
        new SerialNumbersModule(),
        new ObservabilityAdminModule(),
        new WorkflowModule(),
        new DataApprovalModule(),
        new MqttModule(),
        new WebhooksModule(),
        new CryptographyModule(),
    ];

    private static IReadOnlyList<IFullNetModule> CreateModules(IConfiguration configuration) =>
        FullNetModuleSelection.ResolveEnabledModules(configuration, CreateAllModules());

    #region FullNetModules Ai
    /// <summary>
    /// 仅在 AiModule 启用时注册 AI Provider 基础设施，包含 HTTP 客户端、网关策略、凭据保护器与各提供程序的连接探针和客户端工厂。
    /// </summary>
    /// <remarks>
    /// 必须在 AiModule 注册前调用，否则 Provider 无法解析 Ai 模块声明的请求凭据作用域；裁剪 Ai 模块时本方法不会执行，避免留下悬空依赖。
    /// </remarks>
    private static void AddAiProviderServices(IServiceCollection services, IConfiguration configuration)
    {
        services.AddAiProviderHttpClients(configuration);
        services.AddOpenTelemetry()
            .WithMetrics(metrics => metrics.AddMeter(AiProviderHttpClients.TelemetryName, AgentExecutionTelemetry.Name))
            .WithTracing(tracing => tracing.AddSource(AiProviderHttpClients.TelemetryName, AgentExecutionTelemetry.Name));
        services.TryAddSingleton(new OpenAiGatewayPolicy(configuration));
        services.TryAddSingleton<IAiModelCredentialProtector, AiModelCredentialProtector>();
        services.TryAddEnumerable(ServiceDescriptor.Scoped<IAiModelConnectivityProbe, OpenAiModelClientFactory>());
        services.TryAddEnumerable(ServiceDescriptor.Scoped<IAiModelConnectivityProbe, OllamaModelClientFactory>());
        services.TryAddEnumerable(ServiceDescriptor.Scoped<IAiModelConnectivityProbe, AzureOpenAiModelClientFactory>());
        services.TryAddEnumerable(ServiceDescriptor.Scoped<IAiModelClientFactory, OpenAiModelClientFactory>());
        services.TryAddEnumerable(ServiceDescriptor.Scoped<IAiModelClientFactory, OllamaModelClientFactory>());
        services.TryAddEnumerable(ServiceDescriptor.Scoped<IAiModelClientFactory, AzureOpenAiModelClientFactory>());
    }
    #endregion

    private static readonly string[] OfficialHostProfiles =
    [
        nameof(FullNetHostProfile.Api),
        nameof(FullNetHostProfile.Worker),
        nameof(FullNetHostProfile.Migrator),
    ];

    /// <summary>
    /// 由已注册模块生成官方描述符；版本取程序集版本，不暴露路径或载荷。
    /// </summary>
    private static FullNetModuleDescriptor CreateOfficialDescriptor(IFullNetModule module) =>
        CreateDescriptor(module, FullNetModuleSourceClassification.Official);

    private static FullNetModuleDescriptor CreateDescriptor(
        IFullNetModule module, FullNetModuleSourceClassification classification)
    {
        var assemblyVersion = module.GetType().Assembly.GetName().Version;
        var version = assemblyVersion is null
            ? "0.0.0"
            : $"{assemblyVersion.Major}.{assemblyVersion.Minor}.{assemblyVersion.Build}";

        return FullNetModuleDescriptor.Create(
            module.Name,
            module.Name,
            version,
            module.Dependencies,
            OfficialHostProfiles,
            classification,
            FullNetModuleHealthCapability.None);
    }
}
