using Full.NET.Abstractions.Messaging;
using Full.NET.Abstractions.Ids;
using Full.NET.Abstractions.Time;
using Full.NET.Data.Abstractions;
using Full.NET.Data.Dapper.Health;
using Full.NET.Data.Dapper.Inbox;
using Full.NET.Data.Dapper.Outbox;
using Full.NET.Messaging.Abstractions;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Options;
using OpenTelemetry.Metrics;
using global::Dapper;

namespace Full.NET.Data.Dapper;

/// <summary>
/// Full.NET Dapper 数据访问模块的依赖注入扩展方法集合，入口为
/// <see cref="AddFullNetDapper(IServiceCollection, IConfiguration)"/> 系列重载。
/// </summary>
/// <remarks>
/// <para><b>注册内容概览：</b></para>
/// <list type="number">
/// <item>Dapper TypeHandler 层：移除内置 Guid 映射并注册
/// <see cref="AssignedGuidTypeHandler"/>（RFC 9562 Big-Endian + 禁止 Empty）与
/// <see cref="UtcDateTimeOffsetTypeHandler"/>（双向 UTC 标准化）。</item>
/// <item>Options 层：绑定 <see cref="DatabaseOptions"/> 与 <see cref="MessagingOutboxOptions"/>，
/// 并执行生产环境强约束校验（MySQL 必须显式 Binary16 GuidStorageMode 等）。</item>
/// <item>基础设施层：<see cref="DbConnectionFactory"/>（Singleton）、
/// <see cref="DbSession"/>（Scoped，实现 <see cref="IDbTransactionCoordinator"/>）、
/// <see cref="DapperSqlExecutor"/>（Scoped，实现三个 Executor 接口）、
/// <see cref="DapperDatabaseSessionLock"/>（Singleton 分布式锁）。</item>
/// <item>Messaging 层：<see cref="DapperOutboxWriter"/>（Legacy）/
/// <see cref="DapperAppendOnlyOutboxWriter"/>（Append-Only）/
/// <see cref="DapperRoutedOutboxWriter"/>（按所有权路由，注册为 IOutboxWriter 接口）、
/// <see cref="DapperEventStreamOwnershipGate"/>（CAS 所有权门禁）、
/// <see cref="DapperOutboxStore"/>（领取/续租/完成/死信）、
/// <see cref="DapperIntegrationEventInbox"/>（消费端去重）。</item>
/// <item>可观测性层：OpenTelemetry Meter（DapperTelemetry）、
/// 两类健康检查（database-connectivity + database-schema-contract）。</item>
/// </list>
/// </remarks>
public static class ServiceCollectionExtensions
{
#if !FULLNET_AOT_COMPILE
    static ServiceCollectionExtensions()
    {
        // 先安装处理器，再移除优先级更高的内置映射，避免并发参数绑定找不到 Guid 映射。
        SqlMapper.AddTypeHandler(new AssignedGuidTypeHandler());
        SqlMapper.RemoveTypeMap(typeof(Guid));
        SqlMapper.AddTypeHandler(new UtcDateTimeOffsetTypeHandler());
    }
#endif

    /// <summary>
    /// 从宿主配置推断环境并注册 Full.NET Dapper 数据边界。
    /// </summary>
    /// <remarks>
    /// 环境键缺失时按 Production 处理，避免旧重载绕过生产配置门禁。
    /// </remarks>
    /// <param name="services">宿主服务集合。</param>
    /// <param name="configuration">包含宿主环境键的最终配置。</param>
    /// <returns>原服务集合，便于链式装配。</returns>
    public static IServiceCollection AddFullNetDapper(
        this IServiceCollection services,
        IConfiguration configuration)
    {
        ArgumentNullException.ThrowIfNull(services);
        ArgumentNullException.ThrowIfNull(configuration);

        var environmentName = configuration[HostDefaults.EnvironmentKey];
        return services.AddFullNetDapper(
            configuration,
            string.IsNullOrWhiteSpace(environmentName)
                ? Environments.Production
                : environmentName);
    }

    /// <summary>
    /// 注册 Full.NET Dapper 数据边界与启动配置验证。
    /// </summary>
    /// <param name="services">宿主服务集合。</param>
    /// <param name="configuration">宿主最终配置。</param>
    /// <param name="environmentName">当前宿主环境名称。</param>
    /// <returns>原服务集合，便于链式装配。</returns>
    public static IServiceCollection AddFullNetDapper(
        this IServiceCollection services,
        IConfiguration configuration,
        string environmentName) => services.AddFullNetDapper(configuration, environmentName, false);

    /// <summary>按宿主类型限制数据库提供程序。</summary>
    /// <param name="services">宿主服务集合。</param>
    /// <param name="configuration">宿主最终配置。</param>
    /// <param name="environmentName">当前宿主环境名称。</param>
    /// <param name="migrationHost">仅由一次性迁移宿主启用尚未开放业务运行的数据库。</param>
    /// <returns>原服务集合，便于链式装配。</returns>
    public static IServiceCollection AddFullNetDapper(
        this IServiceCollection services,
        IConfiguration configuration,
        string environmentName,
        bool migrationHost)
    {
        ArgumentNullException.ThrowIfNull(services);
        ArgumentNullException.ThrowIfNull(configuration);
        ArgumentException.ThrowIfNullOrWhiteSpace(environmentName);
        services.AddOptions<FrameworkManifestMigrationOptions>()
            .Bind(configuration.GetSection(FrameworkManifestMigrationOptions.SectionName));

#if FULLNET_AOT_COMPILE
        DapperAotInfrastructureRegistration.Register();
#endif
        var databaseSection = configuration.GetSection(DatabaseOptions.SectionName);
        var hasExplicitMySqlGuidStorageMode = databaseSection
            .GetSection(nameof(DatabaseOptions.MySqlGuidStorageMode))
            .Value is not null;
        // BindConfiguration 从 DI 解析配置；固定注册调用方传入实例，保持独立 ServiceCollection 与宿主行为一致。
        services.AddSingleton(configuration);
        // Outbox 存储属于数据边界，精简 Worker 不一定装配会提供时钟与主键生成器的业务模块。
        services.TryAddSingleton<IClock, SystemClock>();
        services.TryAddSingleton<IIdGenerator, GuidV7IdGenerator>();
        services.AddOptions<DatabaseOptions>()
            .BindConfiguration(DatabaseOptions.SectionName)
            .PostConfigure(options =>
            {
                if (string.IsNullOrWhiteSpace(options.ConnectionString))
                {
                    options.ConnectionString = configuration.GetConnectionString(
                        options.ConnectionName) ?? string.Empty;
                }
            })
            .Validate(
                options => !string.IsNullOrWhiteSpace(options.ConnectionString),
                "A database connection string is required.")
            .Validate(
                options => options.CommandTimeoutSeconds > 0,
                "CommandTimeoutSeconds must be greater than zero.")
            .Validate(
                options => options.Provider switch
                {
#if !FULLNET_AOT_COMPILE
                    DatabaseProvider.TiDb or DatabaseProvider.OceanBase => migrationHost
                        && options.MySqlGuidStorageMode == MySqlGuidStorageMode.Binary16,
#endif
                    DatabaseProvider.MySql or DatabaseProvider.SqlServer or DatabaseProvider.PostgreSql or DatabaseProvider.Oracle => true,
                    _ => false,
                },
                "Provider must be a supported value.")
#if FULLNET_AOT_COMPILE
            .Validate(options => options.Provider != DatabaseProvider.Oracle || Full.NET.Data.Providers.RelationalProvider.IncludesOracle,
                "当前原生发布未包含 Oracle 驱动。")
#endif
            .Validate(
                options => Enum.IsDefined(options.MySqlGuidStorageMode),
                "MySqlGuidStorageMode must be a supported value.")
            .Validate(
                options => !string.Equals(
                        environmentName,
                        Environments.Production,
                        StringComparison.OrdinalIgnoreCase)
                    || options.Provider is DatabaseProvider.PostgreSql or DatabaseProvider.Oracle
                    || hasExplicitMySqlGuidStorageMode,
                "MySqlGuidStorageMode must be explicitly configured in Production.")
            .Validate(
                options => !string.Equals(
                        environmentName,
                        Environments.Production,
                        StringComparison.OrdinalIgnoreCase)
                    || options.Provider != DatabaseProvider.MySql
                    || options.MySqlGuidStorageMode == MySqlGuidStorageMode.Binary16,
                "LegacyChar36 is not permitted in Production; use Binary16.")
            .ValidateOnStart();

        services.AddSingleton<
            IValidateOptions<DatabaseCapacityOptions>,
            DatabaseCapacityOptionsValidator>();
        services.AddOptions<DatabaseCapacityOptions>()
            .BindConfiguration(DatabaseCapacityOptions.SectionName)
            .ValidateOnStart();

        services.AddSingleton<DbConnectionFactory>();
        services.AddSingleton<IDbConnectionFactory>(provider =>
            provider.GetRequiredService<DbConnectionFactory>());
        services.AddOptions<ExternalDatabaseAccessOptions>()
            .BindConfiguration(ExternalDatabaseAccessOptions.SectionName)
            .Validate(options => options.MaxConcurrentSessions is >= 1 and <= 256,
                "External database MaxConcurrentSessions must be between 1 and 256.")
            .Validate(options => options.AdmissionTimeoutSeconds is >= 1 and <= 30,
                "External database AdmissionTimeoutSeconds must be between 1 and 30.")
            .Validate(options => options.AllowedDestinations is not null
                && options.AllowedDestinations.All(destination =>
                    (destination.Provider is DatabaseProvider.SqlServer or DatabaseProvider.MySql or DatabaseProvider.PostgreSql or DatabaseProvider.Oracle)
                    && !string.IsNullOrWhiteSpace(destination.Host)
                    && destination.Port is >= 1 and <= 65535),
                "External database destinations require a supported provider, host, and port.")
            .ValidateOnStart();
        services.TryAddSingleton<IExternalDatabaseConnectionFactory, ExternalDatabaseConnectionFactory>();
        services.AddSingleton<DatabaseConnectionTelemetry>();
        services.AddSingleton<DatabaseAdmissionGate>();
        services.AddScoped<DatabaseAdmissionPriorityScope>();
        services.AddScoped<IDatabaseBulkWorkload>(provider => provider.GetRequiredService<DatabaseAdmissionPriorityScope>());
        services.AddScoped<DatabaseAuthorizationReadScope>();
        services.AddScoped<IDatabaseAuthorizationReadScope>(provider => provider.GetRequiredService<DatabaseAuthorizationReadScope>());
        services.AddScoped<IDatabaseAdmissionPriorityScope>(provider =>
            provider.GetRequiredService<DatabaseAdmissionPriorityScope>());
        services.AddSingleton<IDatabaseSessionLock, DapperDatabaseSessionLock>();
        services.AddScoped<DbSession>();
        services.AddScoped<IDatabaseTransactionBoundSessionLock, DapperTransactionBoundSessionLock>();
        services.AddScoped<IDataTransactionState>(provider => provider.GetRequiredService<DbSession>());
        services.AddScoped<IDbTransactionCoordinator>(provider =>
            provider.GetRequiredService<DbSession>());
        services.AddScoped<DapperSqlExecutor>();
        services.AddScoped<IQueryExecutor>(provider =>
            provider.GetRequiredService<DapperSqlExecutor>());
        services.AddScoped<ICommandExecutor>(provider =>
            provider.GetRequiredService<DapperSqlExecutor>());
        services.AddScoped<IMultiResultQueryExecutor>(provider =>
            provider.GetRequiredService<DapperSqlExecutor>());
        services.AddOptions<MessagingOutboxOptions>()
            .BindConfiguration(MessagingOutboxOptions.SectionName);
        services.AddOptions<ShadowCaptureOptions>().BindConfiguration(ShadowCaptureOptions.SectionName)
            .Validate<IOptions<DatabaseOptions>>((capture, database) => !capture.Enabled
                || database.Value.Provider is not (DatabaseProvider.TiDb or DatabaseProvider.OceanBase),
                "Messaging:ShadowCapture:Enabled must be false for TiDB and OceanBase.")
            .ValidateOnStart();
        services.TryAddEnumerable(ServiceDescriptor.Singleton<IValidateOptions<ShadowCaptureOptions>, ShadowCaptureOptionsValidator>());
        services.AddScoped<DapperShadowCaptureWriter>();
        var outboxCommandPath = DapperOutboxCommandPathPolicy.Resolve(
            configuration,
            environmentName);
        services.AddScoped(provider =>
            ActivatorUtilities.CreateInstance<DapperOutboxWriter>(
                provider,
                outboxCommandPath));
        services.AddScoped(provider =>
            ActivatorUtilities.CreateInstance<DapperAppendOnlyOutboxWriter>(
                provider,
                outboxCommandPath));
        services.AddScoped<IEventStreamOwnershipGate, DapperEventStreamOwnershipGate>();
        services.AddScoped<IEventDeliveryProducerFencePositionReader, DapperEventDeliveryProducerFencePositionReader>();
        services.AddScoped<ICdcPlatformHealthReader, DapperCdcPlatformHealthReader>();
        services.TryAddScoped<IEffectiveEventDeliveryOwnerResolver, LegacyPollingEventDeliveryOwnerResolver>();
        // 不单独公开 DapperRoutedOutboxWriter 具体类型，业务只依赖 IOutboxWriter。
        // 精简宿主使用 LegacyPolling 兼容解析器；装配 Messaging 模块后会替换为持久化所有权解析器。
        services.AddScoped<IOutboxWriter>(provider =>
            ActivatorUtilities.CreateInstance<DapperRoutedOutboxWriter>(
                provider,
                provider.GetRequiredService<DapperOutboxWriter>(),
                provider.GetRequiredService<DapperAppendOnlyOutboxWriter>()));
        services.AddScoped<DapperIntegrationEventInbox>();
        services.AddScoped<IIntegrationEventInbox>(provider =>
            provider.GetRequiredService<DapperIntegrationEventInbox>());
        services.AddScoped<DapperOutboxStore>();
        services.AddScoped<IOutboxDeadLetterStore, DapperOutboxDeadLetterStore>();
        services.AddScoped<IOutboxStore>(provider =>
            provider.GetRequiredService<DapperOutboxStore>());
        services.AddScoped<IOutboxBacklogReader>(provider =>
            provider.GetRequiredService<DapperOutboxStore>());
        services.AddScoped<IOutboxRetentionStore>(provider =>
            provider.GetRequiredService<DapperOutboxStore>());
        // 命令与提交观测必须共享同一队列，不能由两个 Scoped 注册各自构造协调器。
        services.AddScoped<DapperCommandTransaction>();
        services.AddScoped<ICommandTransaction>(provider => provider.GetRequiredService<DapperCommandTransaction>());
        services.AddScoped<ICommandCommitObserver>(provider => provider.GetRequiredService<DapperCommandTransaction>());
        services
            .AddOpenTelemetry()
            .WithMetrics(metrics => metrics
                .AddMeter(DapperTelemetry.MeterName)
                .AddMeter(DatabaseConnectionTelemetry.MeterName));
        services.AddHealthChecks()
            .AddCheck<DatabaseConnectivityHealthCheck>(
                "database-connectivity",
                tags: ["ready"])
            .AddCheck<DatabaseSchemaHealthCheck>(
                "database-schema-contract",
                tags: ["startup", "ready"]);
        return services;
    }

    /// <summary>
    /// 注册 MySQL UUID 应用模式与数据库 Contract schema 的启动前一致性门禁。
    /// </summary>
    /// <remarks>
    /// API 与 Worker 必须注册该门禁；Migrator 需要连接旧 schema 执行 009，因此不得注册。
    /// </remarks>
    /// <param name="services">宿主服务集合。</param>
    /// <returns>原服务集合，便于链式装配。</returns>
    public static IServiceCollection AddFullNetDatabaseSchemaModeGuard(
        this IServiceCollection services)
    {
        ArgumentNullException.ThrowIfNull(services);
        services.AddHostedService<MySqlSchemaModeStartupValidator>();
        return services;
    }
}
