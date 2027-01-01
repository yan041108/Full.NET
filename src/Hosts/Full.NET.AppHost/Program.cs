// Aspire AppHost 编排入口；声明 API、Worker、Migrator 与基础设施依赖。
using Aspire.Hosting.ApplicationModel;
using Microsoft.Extensions.Configuration;

var builder = DistributedApplication.CreateBuilder(args);
var useMySql = builder.Configuration.GetValue<bool>("UseMySql");
var provider = builder.Configuration["Database:Provider"] ?? (useMySql ? "MySql" : "SqlServer");

if (provider is "TiDb" or "OceanBase")
{
    // 候选库只运行无播种迁移。由 Aspire 引用注入连接串，避免直配项覆盖外部连接资源。
    var tenant = builder.Configuration["Database:OceanBaseTenant"];
    if (provider == "OceanBase" &&
        (string.IsNullOrWhiteSpace(tenant) || tenant != tenant.Trim() || tenant.Equals("sys", StringComparison.OrdinalIgnoreCase)))
        throw new InvalidOperationException("Database:OceanBaseTenant 必须指定非 sys 的业务租户。");
    if (string.IsNullOrWhiteSpace(builder.Configuration.GetConnectionString("fullnet")))
        throw new InvalidOperationException("分布式数据库迁移需要通过 ConnectionStrings:fullnet 配置外部连接。");

    var external = builder.AddConnectionString("fullnet");
    var migration = builder.AddProject<Projects.Full_NET_Host_Migrator>("migrator")
        .WithReference(external)
        .WithEnvironment("DOTNET_ENVIRONMENT", "Development")
        .WithEnvironment("Database__Provider", provider)
        .WithEnvironment("Database__MySqlGuidStorageMode", "Binary16")
        .WithEnvironment("Database__ConnectionString", string.Empty)
        .WithEnvironment("Database__ConnectionName", "fullnet")
        .WaitFor(external);
    if (provider == "OceanBase")
        migration.WithEnvironment("Database__OceanBaseTenant", tenant!);
    builder.Build().Run();
    return;
}

var redis = builder.AddRedis("redis");
var bootstrapUsername = builder.AddParameter("identity-bootstrap-username");
var bootstrapPassword = builder.AddParameter(
    "identity-bootstrap-password",
    secret: true);
var uuidContractMaintenanceMode = builder.AddParameter(
    "uuid-contract-maintenance-mode");
var uuidContractBackupVerified = builder.AddParameter(
    "uuid-contract-backup-verified");
var uuidContractLegacyWritersStopped = builder.AddParameter(
    "uuid-contract-legacy-writers-stopped");
var uuidContractApprovalId = builder.AddParameter(
    "uuid-contract-ddl-approval-id");
var namingContractMaintenanceMode = builder.AddParameter(
    "pre-v1-naming-contract-maintenance-mode");
var namingContractBackupVerified = builder.AddParameter(
    "pre-v1-naming-contract-backup-verified");
var namingContractLegacyWritersStopped = builder.AddParameter(
    "pre-v1-naming-contract-legacy-writers-stopped");
var namingContractLegacyOutboxDrained = builder.AddParameter(
    "pre-v1-naming-contract-legacy-outbox-drained");
var namingContractApprovalId = builder.AddParameter(
    "pre-v1-naming-contract-ddl-approval-id");

// PostgreSQL 和 Oracle 使用外部专用库，连接串由 Aspire 配置或 Secret 提供。
IResourceBuilder<IResourceWithConnectionString> database = provider switch
{
    "SqlServer" => builder.AddSqlServer("sql").AddDatabase("fullnet"),
    "MySql" => builder.AddMySql("mysql").AddDatabase("fullnet"),
    "PostgreSql" or "Oracle" => builder.AddConnectionString("fullnet"),
    _ => throw new InvalidOperationException("Database:Provider 不受支持。")
};
var migrator = builder
    .AddProject<Projects.Full_NET_Host_Migrator>("migrator")
    .WithReference(database)
    .WithEnvironment("DOTNET_ENVIRONMENT", "Development")
    .WithEnvironment("Database__Provider", provider)
    .WithEnvironment("Database__MySqlGuidStorageMode", "Binary16")
    .WithEnvironment(
        "UuidBinaryContract__MaintenanceMode",
        uuidContractMaintenanceMode)
    .WithEnvironment(
        "UuidBinaryContract__BackupVerified",
        uuidContractBackupVerified)
    .WithEnvironment(
        "UuidBinaryContract__LegacyWritersStopped",
        uuidContractLegacyWritersStopped)
    .WithEnvironment(
        "UuidBinaryContract__DestructiveDdlApprovalId",
        uuidContractApprovalId)
    .WithEnvironment(
        "PreV1NamingContract__MaintenanceMode",
        namingContractMaintenanceMode)
    .WithEnvironment(
        "PreV1NamingContract__BackupVerified",
        namingContractBackupVerified)
    .WithEnvironment(
        "PreV1NamingContract__LegacyWritersStopped",
        namingContractLegacyWritersStopped)
    .WithEnvironment(
        "PreV1NamingContract__LegacyOutboxDrained",
        namingContractLegacyOutboxDrained)
    .WithEnvironment(
        "PreV1NamingContract__DestructiveDdlApprovalId",
        namingContractApprovalId)
    .WithEnvironment("Identity__Bootstrap__Username", bootstrapUsername)
    .WithEnvironment("Identity__Bootstrap__Password", bootstrapPassword)
    .WithArgs("--seed", "development")
    .WaitFor(database);

builder
    .AddProject<Projects.Full_NET_Host_Api>("api")
    .WithReference(database)
    .WithReference(redis)
    .WithEnvironment("DOTNET_ENVIRONMENT", "Development")
    .WithEnvironment("Database__Provider", provider)
    .WithEnvironment("Database__MySqlGuidStorageMode", "Binary16")
    // 本地 Aspire 仍共用一个 Redis；生产隔离由显式 Cache/Realtime 连接串门禁强制。
    .WithEnvironment("Realtime__AllowSharedRedisInDevelopment", "true")
    .WaitForCompletion(migrator);

builder
    .AddProject<Projects.Full_NET_Host_Worker>("worker")
    .WithReference(database)
    .WithReference(redis)
    .WithEnvironment("DOTNET_ENVIRONMENT", "Development")
    .WithEnvironment("Database__Provider", provider)
    .WithEnvironment("Database__MySqlGuidStorageMode", "Binary16")
    .WithEnvironment("Realtime__AllowSharedRedisInDevelopment", "true")
    .WaitForCompletion(migrator);

builder.Build().Run();

/// <summary>
/// Full.NET 本地开发 Aspire 编排入口；按依赖顺序启动资源与项目。
/// </summary>
/// <remarks>
/// 编排拓扑先就绪 Redis 与所选数据库。PostgreSQL 和 Oracle 通过外部 fullnet 连接资源接入。
/// <c>migrator</c> <c>WaitFor(database)</c>，<c>api</c> 与 <c>worker</c> 均 <c>WaitForCompletion(migrator)</c>，
/// 确保迁移与 Seed 完成后才启动业务进程。本地共用一个 Redis，生产 Cache/Realtime 隔离由显式连接串门禁强制。
/// </remarks>
public partial class Program;
