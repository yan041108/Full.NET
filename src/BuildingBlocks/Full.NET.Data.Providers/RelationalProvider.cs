using System.Data.Common;
using Full.NET.Data.Abstractions;
using Npgsql;
#if FULLNET_ORACLE
using Oracle.ManagedDataAccess.Client;
#endif

namespace Full.NET.Data.Providers;

/// <summary>集中配置 PostgreSQL 和 Oracle 驱动，避免模块引用具体驱动或自行打开数据库。</summary>
public static class RelationalProvider
{
    /// <summary>区分原生发布是否实际包含 ODP.NET，禁止自动回落到其他提供程序。</summary>
    public static bool IncludesOracle =>
#if FULLNET_ORACLE
        true;
#else
        false;
#endif

    /// <summary>为宿主、迁移和播种创建 PostgreSQL 或 Oracle 连接。</summary>
    /// <param name="provider">目标数据库提供程序。</param>
    /// <param name="connectionString">由宿主配置提供的驱动连接字符串。</param>
    /// <param name="nativeSql">为 <see langword="true"/> 时返回驱动连接，供迁移等已准备原生方言的路径使用；否则应用框架的 SQL 与值映射。</param>
    /// <returns>尚未打开的连接，由调用方打开并释放。</returns>
    /// <exception cref="ArgumentOutOfRangeException">请求的提供程序不在此工厂的支持范围内，包括当前构建未包含 Oracle 驱动的情况。</exception>
    public static DbConnection Create(DatabaseProvider provider, string connectionString, bool nativeSql = false)
    {
        DbConnection connection = provider switch
        {
            DatabaseProvider.PostgreSql => new NpgsqlConnection(new NpgsqlConnectionStringBuilder(connectionString)
            {
                Timezone = "UTC",
                NoResetOnClose = false
            }.ConnectionString),
#if FULLNET_ORACLE
            DatabaseProvider.Oracle => new OracleConnection(connectionString) { BindByName = true },
#endif
            _ => throw new ArgumentOutOfRangeException(nameof(provider))
        };
        return nativeSql ? connection : new ProviderConnection(connection);
    }

    /// <summary>为外部数据库创建保留原生 SQL 与数据类型约定的连接。</summary>
    /// <param name="request">外部数据库的单一目标、凭据与连接选项。</param>
    /// <returns>尚未打开且禁用连接池的驱动连接，由调用方打开并释放。</returns>
    /// <exception cref="ArgumentException">目标主机或端口无效，或启用 Oracle 驱动时请求的提供程序或服务名不受支持。</exception>
    /// <exception cref="NotSupportedException">请求非 PostgreSQL 连接且当前构建未包含 Oracle 驱动。</exception>
    public static DbConnection CreateExternal(ExternalDatabaseConnectionRequest request)
    {
        var host = request.ServerHost;
        if (host.Length == 0 || host.Any(c => !char.IsAsciiLetterOrDigit(c) && c is not ('.' or '-' or '_'))
            || request.Port is < 1 or > 65535)
            throw new ArgumentException("外部数据库需要单一主机和端口。");
        if (request.Provider == DatabaseProvider.PostgreSql)
            return new NpgsqlConnection(new NpgsqlConnectionStringBuilder
            {
                Host = host, Port = request.Port, Database = request.DatabaseName,
                Username = request.Username, Password = request.Password,
                Timeout = request.ConnectionTimeoutSeconds, ApplicationName = request.ApplicationName,
                SslMode = SslMode.VerifyFull, Pooling = false
            }.ConnectionString);
#if FULLNET_ORACLE
        if (request.Provider != DatabaseProvider.Oracle || request.DatabaseName.Length == 0
            || request.DatabaseName.Any(c => !char.IsAsciiLetterOrDigit(c) && c is not ('.' or '-' or '_')))
            throw new ArgumentException("Oracle 需要单一服务名。");
        // 固定 TCPS 描述符并核对服务端证书，不接受用户传入连接描述符或重定向参数。
        var source = $"(DESCRIPTION=(CONNECT_TIMEOUT={request.ConnectionTimeoutSeconds})"
            + $"(ADDRESS=(PROTOCOL=TCPS)(HOST={host})(PORT={request.Port}))"
            + $"(CONNECT_DATA=(SERVICE_NAME={request.DatabaseName}))(SECURITY=(SSL_SERVER_DN_MATCH=YES)))";
        return new OracleConnection(new OracleConnectionStringBuilder
        {
            DataSource = source, UserID = request.Username, Password = request.Password, Pooling = false
        }.ConnectionString) { BindByName = true };
#else
        throw new NotSupportedException("原生构建未包含 Oracle 驱动。");
#endif
    }

    /// <summary>读取驱动连接字符串配置的池容量上限，而非当前占用连接数。</summary>
    /// <param name="options">包含目标提供程序和连接字符串的数据库配置。</param>
    /// <returns>每个连接池的最大连接数；禁用连接池时返回零。</returns>
    /// <exception cref="NotSupportedException">此工厂不支持该提供程序，或当前构建未包含所需驱动。</exception>
    public static int PoolSize(DatabaseOptions options)
    {
        if (options.Provider == DatabaseProvider.PostgreSql)
        {
            var pg = new NpgsqlConnectionStringBuilder(options.ConnectionString);
            return pg.Pooling ? pg.MaxPoolSize : 0;
        }
#if FULLNET_ORACLE
        if (options.Provider == DatabaseProvider.Oracle)
        {
            var oracle = new OracleConnectionStringBuilder(options.ConnectionString);
            return oracle.Pooling ? oracle.MaxPoolSize : 0;
        }
#endif
        throw new NotSupportedException("数据库驱动不可用。");
    }

    /// <summary>识别数据库驱动报告的语句取消信号。</summary>
    /// <param name="exception">待检查的驱动异常。</param>
    /// <returns>匹配已知取消信号时返回 <see langword="true"/>；否则返回 <see langword="false"/>。</returns>
    /// <remarks>驱动信号不代表调用方主动取消；只有调用方的取消令牌已触发时，才可据此将异常归为取消。</remarks>
    public static bool IsCancellation(Exception exception)
    {
#if FULLNET_ORACLE
        if (exception is OracleException { Number: 1013 }) return true;
#endif
        return exception is PostgresException { SqlState: "57014" };
    }

    /// <summary>识别 Oracle 无法将 SCN 转换为时间戳的错误。</summary>
    /// <param name="exception">SCN 时间转换时捕获的异常。</param>
    /// <returns>匹配 Oracle 的 SCN 时间转换错误时返回 <see langword="true"/>；否则返回 <see langword="false"/>。</returns>
    /// <remarks>时间映射不可用不代表日志位置已不可恢复；调用方须独立判断日志位置是否仍可用。</remarks>
    public static bool IsOracleScnTimestampUnavailable(Exception exception)
    {
#if FULLNET_ORACLE
        return exception is OracleException { Number: 8181 };
#else
        return false;
#endif
    }

    /// <summary>将已知约束、值错误和死锁映射为框架的数据库命令失败类别。</summary>
    /// <param name="exception">待归类的驱动异常。</param>
    /// <returns>匹配时返回框架失败类别；连接故障或其他未识别错误返回 <see langword="null"/>，由调用方保留原始诊断。</returns>
    public static DataCommandFailureKind? Classify(Exception exception) => exception switch
    {
        PostgresException { SqlState: "23505" } => DataCommandFailureKind.UniqueConstraint,
        PostgresException { SqlState: "40P01" } => DataCommandFailureKind.Deadlock,
        PostgresException { SqlState: "23502" or "23503" or "23514" or "22001" } => DataCommandFailureKind.InvalidValue,
#if FULLNET_ORACLE
        OracleException { Number: 1 } => DataCommandFailureKind.UniqueConstraint,
        OracleException { Number: 60 } => DataCommandFailureKind.Deadlock,
        OracleException { Number: 54 or 30006 } => DataCommandFailureKind.LockWaitExpired,
        OracleException { Number: 1400 or 12899 or 2290 or 2291 or 2292 } => DataCommandFailureKind.InvalidValue,
#endif
        _ => null
    };
}
