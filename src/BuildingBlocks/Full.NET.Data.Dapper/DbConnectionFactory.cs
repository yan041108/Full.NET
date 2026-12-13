using System.Data.Common;
using Full.NET.Data.Abstractions;
using Full.NET.Data.MySql;
using Microsoft.Data.SqlClient;
using Microsoft.Extensions.Options;
using MySqlConnector;

namespace Full.NET.Data.Dapper;

/// <summary>
/// 数据库连接工厂，按 <see cref="DatabaseOptions.Provider"/> 创建对应 Provider 的 DbConnection 实例。
/// </summary>
/// <remarks>
/// <para>生命周期：Singleton，每次调用 <see cref="Create"/> 返回全新连接实例，由调用方（DbSession）负责释放。</para>
/// <para>MySQL 策略：初始化工厂时用 <see cref="MySqlConnectionStringPolicy"/> 规范化连接字符串，
/// 后续创建连接时复用同一份不可变配置。</para>
/// </remarks>
internal sealed class DbConnectionFactory : IDbConnectionFactory
{
    private readonly DatabaseProvider _provider;
    private readonly string _connectionString;

    public DbConnectionFactory(IOptions<DatabaseOptions> options)
    {
        var databaseOptions = options.Value;
        _provider = databaseOptions.Provider;
        _connectionString = _provider == DatabaseProvider.MySql
            ? MySqlConnectionStringPolicy.Create(
                databaseOptions.ConnectionString,
                databaseOptions.MySqlGuidStorageMode,
                allowUserVariables: false)
            : databaseOptions.ConnectionString;
    }

    /// <summary>
    /// 创建新的数据库连接实例（尚未打开）。
    /// </summary>
    /// <returns>根据 Provider 类型创建的 DbConnection。</returns>
    /// <exception cref="ArgumentOutOfRangeException">当 <see cref="DatabaseOptions.Provider"/> 为不支持的值时抛出。</exception>
    public DbConnection Create() => _provider switch
    {
        DatabaseProvider.PostgreSql or DatabaseProvider.Oracle => Full.NET.Data.Providers.RelationalProvider.Create(_provider, _connectionString),
        DatabaseProvider.SqlServer => new SqlConnection(_connectionString),
        DatabaseProvider.MySql => CreateMySqlConnection(),
        _ => throw new ArgumentOutOfRangeException(
            nameof(DatabaseOptions.Provider),
            _provider,
            "Unsupported database provider."),
    };

    private DbConnection CreateMySqlConnection()
    {
        var connection = new MySqlConnection(_connectionString);
#if FULLNET_AOT_COMPILE
        return new MySqlAotUtcDateTimeOffsetConnection(connection);
#else
        return connection;
#endif
    }
}
