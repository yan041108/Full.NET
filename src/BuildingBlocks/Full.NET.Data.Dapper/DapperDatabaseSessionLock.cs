using System.Data.Common;
using System.Data;
using System.Globalization;
using Full.NET.Data.Abstractions;
using Microsoft.Extensions.Options;

namespace Full.NET.Data.Dapper;

/// <summary>
/// 通过 SQL Server 应用锁或 MySQL 命名锁提供数据库会话级互斥。
/// </summary>
internal sealed class DapperDatabaseSessionLock(
    DbConnectionFactory connectionFactory,
    IOptions<DatabaseOptions> databaseOptions) : IDatabaseSessionLock
{
    private readonly DatabaseProvider _provider = databaseOptions.Value.Provider;

    public async Task<IAsyncDisposable?> TryAcquireAsync(
        string resource,
        CancellationToken cancellationToken = default)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(resource);
        if (_provider is DatabaseProvider.TiDb or DatabaseProvider.OceanBase)
            throw new NotSupportedException("分布式主库尚未开放命名会话锁。");
        var connection = connectionFactory.Create();
        try
        {
            await connection.OpenAsync(cancellationToken).ConfigureAwait(false);
            if (!await TryAcquireProviderLockAsync(
                    connection,
                    _provider,
                    resource,
                    cancellationToken).ConfigureAwait(false))
            {
                await connection.DisposeAsync().ConfigureAwait(false);
                return null;
            }

            return new LeaseHandle(connection, _provider, resource);
        }
        catch
        {
            await connection.DisposeAsync().ConfigureAwait(false);
            throw;
        }
    }

    /// <summary>锁命令固定在原物理会话执行，显式绑定参数以同时支持 JIT 与 Native AOT。</summary>
    internal static DbCommand CreateResourceCommand(
        DbConnection connection, string sql, string resource, DbTransaction? transaction = null, int timeoutSeconds = 30)
    {
        var command = connection.CreateCommand();
        command.CommandText = sql;
        command.CommandType = CommandType.Text;
        command.Transaction = transaction;
        command.CommandTimeout = timeoutSeconds;
        var parameter = command.CreateParameter();
        parameter.ParameterName = "Resource";
        parameter.DbType = DbType.String;
        parameter.Value = resource;
        command.Parameters.Add(parameter);
        return command;
    }

    /// <summary>两种数据库可能返回 Int32、Int64 或 NULL；NULL 必须表示未取得或已失去锁。</summary>
    internal static async Task<int?> ReadLockResultAsync(DbCommand command, CancellationToken cancellationToken)
    {
        var value = await command.ExecuteScalarAsync(cancellationToken).ConfigureAwait(false);
        return value is null or DBNull ? null : Convert.ToInt32(value, CultureInfo.InvariantCulture);
    }

    internal static async Task<bool> TryAcquireProviderLockAsync(
        DbConnection connection,
        DatabaseProvider provider,
        string resource,
        CancellationToken cancellationToken)
    {
        if (provider is DatabaseProvider.TiDb or DatabaseProvider.OceanBase)
            throw new NotSupportedException("分布式主库尚未开放事务绑定的命名会话锁。");
        if (provider == DatabaseProvider.SqlServer)
        {
            const string sql =
                """
                DECLARE @Result int;
                EXEC @Result = sys.sp_getapplock
                    @Resource = @Resource,
                    @LockMode = 'Exclusive',
                    @LockOwner = 'Session',
                    @LockTimeout = 0;
                SELECT @Result;
                """;
            await using var command = CreateResourceCommand(connection, sql, resource);
            var result = await ReadLockResultAsync(command, cancellationToken).ConfigureAwait(false);
            return result >= 0;
        }

        const string mySql = "SELECT GET_LOCK(@Resource, 0);";
        await using var mySqlCommand = CreateResourceCommand(connection, mySql, resource);
        var acquired = await ReadLockResultAsync(mySqlCommand, cancellationToken).ConfigureAwait(false);
        return acquired == 1;
    }

    private sealed class LeaseHandle(
        DbConnection connection,
        DatabaseProvider provider,
        string resource) : IDatabaseSessionLockLease
    {
        private int _disposed;

        public async Task EnsureHeldAsync(CancellationToken cancellationToken = default)
        {
            if (Volatile.Read(ref _disposed) != 0 || connection.State != System.Data.ConnectionState.Open)
                throw new InvalidOperationException("数据库控制会话锁已丢失。");
            // 必须查询原连接；禁止用新连接的成功查询代替对旧执行者的持锁证明。
            var sql = provider == DatabaseProvider.SqlServer
                ? "SELECT CASE WHEN APPLOCK_MODE('public', @Resource, 'Session') = 'Exclusive' THEN 1 ELSE 0 END;"
                : "SELECT CASE WHEN IS_USED_LOCK(@Resource) = CONNECTION_ID() THEN 1 ELSE 0 END;";
            await using var command = CreateResourceCommand(connection, sql, resource, timeoutSeconds: 5);
            if (await ReadLockResultAsync(command, cancellationToken).ConfigureAwait(false) != 1)
                throw new InvalidOperationException("数据库控制会话不再持有原锁。");
        }

        public async ValueTask DisposeAsync()
        {
            if (Interlocked.Exchange(ref _disposed, 1) != 0)
            {
                return;
            }

            try
            {
                var releaseSql = provider == DatabaseProvider.SqlServer
                    ? "EXEC sys.sp_releaseapplock @Resource = @Resource, @LockOwner = 'Session';"
                    : "SELECT RELEASE_LOCK(@Resource);";
                await using var command = CreateResourceCommand(connection, releaseSql, resource);
                await command.ExecuteNonQueryAsync(CancellationToken.None).ConfigureAwait(false);
            }
            catch
            {
                // 会话连接关闭时数据库会回收锁；释放路径不能覆盖原业务结果。
            }
            finally
            {
                await connection.DisposeAsync().ConfigureAwait(false);
            }
        }
    }
}
