using System.Data.Common;
using Full.NET.Data.Abstractions;
using Full.NET.Data.MySql;
using Microsoft.Data.SqlClient;
using MySqlConnector;

namespace Full.NET.Seeding.Dapper;

/// <summary>为播种与租约获取打开连接，在同一会话上验证 MySQL 引擎。</summary>
internal static class SeedDbConnectionFactory
{
    /// <summary>仅向调用方移交已通过目标检查的会话，失败时释放连接。</summary>
    public static async Task<DbConnection> OpenAsync(DatabaseOptions options, CancellationToken cancellationToken)
    {
        var connection = Create(options);
        try
        {
            await connection.OpenAsync(cancellationToken);
            if (options.Provider == DatabaseProvider.MySql)
            {
                await MySqlServerIdentity.EnsureMySqlAsync(connection, cancellationToken);
            }

            return connection;
        }
        catch
        {
            await connection.DisposeAsync();
            throw;
        }
    }

    private static DbConnection Create(DatabaseOptions options) => options.Provider switch
    {
        DatabaseProvider.PostgreSql or DatabaseProvider.Oracle => Full.NET.Data.Providers.RelationalProvider.Create(options.Provider, options.ConnectionString),
        DatabaseProvider.SqlServer => new SqlConnection(options.ConnectionString),
        DatabaseProvider.MySql => new MySqlConnection(
            MySqlConnectionStringPolicy.Create(
                options.ConnectionString,
                options.MySqlGuidStorageMode,
                allowUserVariables: false)),
        _ => throw new ArgumentOutOfRangeException(
            nameof(options.Provider),
            options.Provider,
            "Unsupported database provider."),
    };
}
