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

    /// <summary>为宿主、迁移和播种创建尚未打开的连接。迁移使用原生 SQL。</summary>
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

    /// <summary>只允许单一目标，禁用外部会话池。外部数据库保留其自身的数据类型和文本约定。</summary>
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

    /// <summary>从驱动的连接字符串解析真实池大小，关闭池时返回零。</summary>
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

    /// <summary>调用方取消令牌已触发时才允许将以下提供程序异常归为取消。</summary>
    public static bool IsCancellation(Exception exception)
    {
#if FULLNET_ORACLE
        if (exception is OracleException { Number: 1013 }) return true;
#endif
        return exception is PostgresException { SqlState: "57014" };
    }

    /// <summary>SCN 已超出实例保留的时间映射，日志位置的可恢复性须独立判断。</summary>
    public static bool IsOracleScnTimestampUnavailable(Exception exception)
    {
#if FULLNET_ORACLE
        return exception is OracleException { Number: 8181 };
#else
        return false;
#endif
    }

    /// <summary>只映射明确的约束和死锁错误，连接故障保留原始诊断。</summary>
    public static DataCommandFailureKind? Classify(Exception exception) => exception switch
    {
        PostgresException { SqlState: "23505" } => DataCommandFailureKind.UniqueConstraint,
        PostgresException { SqlState: "40P01" } => DataCommandFailureKind.Deadlock,
        PostgresException { SqlState: "23502" or "23503" or "23514" or "22001" } => DataCommandFailureKind.InvalidValue,
#if FULLNET_ORACLE
        OracleException { Number: 1 } => DataCommandFailureKind.UniqueConstraint,
        OracleException { Number: 60 } => DataCommandFailureKind.Deadlock,
        OracleException { Number: 1400 or 12899 or 2290 or 2291 or 2292 } => DataCommandFailureKind.InvalidValue,
#endif
        _ => null
    };
}
