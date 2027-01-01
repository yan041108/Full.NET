namespace Full.NET.Data.Abstractions;

/// <summary>
/// 定义数据库连接池静态预算与单进程准入上限。
/// </summary>
/// <remarks>
/// Provider 连接池上限仍由连接字符串控制；本配置只负责把部署预算与运行时真实值闭环校验，
/// 并在进入连接池前施加更低的应用准入上限。
/// </remarks>
public sealed class DatabaseCapacityOptions
{
    /// <summary>配置节名称。</summary>
    public const string SectionName = "DatabaseCapacity";

    /// <summary>是否启用预算校验与应用层连接准入；默认关闭。启用后，预算不一致会使启动校验失败。</summary>
    public bool Enabled { get; set; }

    /// <summary>当前进程角色；启用预算时不能保留默认的未指定角色。</summary>
    public DatabaseHostRole HostRole { get; set; }

    /// <summary>单进程普通数据库会话的并发许可数，默认 1，不包含专用预留。</summary>
    public int PermitLimit { get; set; } = 1;

    /// <summary>单个已解析租户占用的普通许可及等待者总上限。零表示不细分。</summary>
    public int TenantPermitLimit { get; set; }

    /// <summary>报表和批处理普通许可及等待者合计上限。零表示不细分。</summary>
    public int BulkPermitLimit { get; set; }

    /// <summary>等待许可的最大请求数，允许 0 到 1000；默认 0，不排队。</summary>
    public int QueueLimit { get; set; }

    /// <summary>准入等待上限，单位为毫秒，默认 250；不包含驱动打开连接或执行命令的时间。</summary>
    public int AcquireTimeoutMilliseconds { get; set; } = 250;

    /// <summary>当前角色预期的连接池上限；启用预算时必须与驱动解析出的上限一致。</summary>
    public int ExpectedMaxPoolSize { get; set; }

    /// <summary>获取或设置为健康检查保留的连接数量。</summary>
    public int HealthReserve { get; set; }

    /// <summary>获取或设置为 Worker 续租和终态写入保留的连接数量。</summary>
    public int CriticalWorkerReserve { get; set; }

    /// <summary>独立权威授权读取的专用预留；默认零，不能隐式借用普通或 Worker 许可。</summary>
    public int AuthorizationReadReserve { get; set; }

    /// <summary>API 同时持有池的副本上限，包含滚动增加和退出排空的副本。</summary>
    public int ApiMaxReplicas { get; set; }

    /// <summary>获取或设置单个 API 副本的连接池上限。</summary>
    public int ApiMaxPoolSize { get; set; }

    /// <summary>Worker 同时持有池的副本上限，包含滚动增加和退出排空的副本。</summary>
    public int WorkerMaxReplicas { get; set; }

    /// <summary>获取或设置单个 Worker 副本的连接池上限。</summary>
    public int WorkerMaxPoolSize { get; set; }

    /// <summary>获取或设置迁移连接保留量。</summary>
    public int MigrationReserve { get; set; }

    /// <summary>为运维诊断和恢复工具独立保留的连接数，不参与应用准入。</summary>
    public int OperationsReserve { get; set; }

    /// <summary>整个部署可用的连接预算；不得低于 API 和 Worker 按最大副本数计算的池容量与迁移预留之和。</summary>
    public int TotalBudget { get; set; }
}

/// <summary>
/// 定义产生数据库连接池指标的低基数宿主角色。
/// </summary>
public enum DatabaseHostRole
{
    /// <summary>尚未声明宿主角色。</summary>
    Unspecified = 0,

    /// <summary>HTTP API 宿主。</summary>
    Api = 1,

    /// <summary>后台 Worker 宿主。</summary>
    Worker = 2,

    /// <summary>数据库迁移宿主。</summary>
    Migrator = 3,
}
