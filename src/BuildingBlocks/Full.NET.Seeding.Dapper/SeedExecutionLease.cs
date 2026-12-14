using Dapper;
using Full.NET.Data.Abstractions;
using Microsoft.Extensions.Options;

namespace Full.NET.Seeding.Dapper;

/// <summary>在专用数据库会话上持有播种锁；结束时先尝试显式解锁，再释放连接。</summary>
/// <param name="databaseOptions">目标应用主库及其提供程序配置。</param>
/// <param name="seedOptions">播种锁的等待时限。</param>
internal sealed class SeedExecutionLease(
    IOptions<DatabaseOptions> databaseOptions,
    IOptions<SeedOptions> seedOptions) : ISeedExecutionLeaseProvider
{
    private const string ResourceName = "Full.NET.Seeding";
    private readonly DatabaseOptions _databaseOptions = databaseOptions.Value;
    private readonly SeedOptions _seedOptions = seedOptions.Value;

    /// <summary>打开专用会话并取得独占播种锁，不使用该连接承载贡献者的业务事务。</summary>
    /// <param name="cancellationToken">用于取消连接打开和等待锁的令牌。</param>
    /// <returns>持有锁和专用连接的句柄；调用方应持有到完整播种结束并异步释放。</returns>
    /// <exception cref="SeedExecutionException">未能取得独占锁。</exception>
    public async Task<IAsyncDisposable> AcquireAsync(CancellationToken cancellationToken)
    {
        var connection = SeedDbConnectionFactory.Create(_databaseOptions);
        try
        {
            await connection.OpenAsync(cancellationToken);
            var acquired = await AcquireProviderLockAsync(connection, cancellationToken);
            if (!acquired)
            {
                throw new SeedExecutionException(SeedErrorCodes.LockTimeout);
            }

            return new LeaseHandle(connection, _databaseOptions.Provider);
        }
        catch
        {
            await connection.DisposeAsync();
            throw;
        }
    }

    private async Task<bool> AcquireProviderLockAsync(
        System.Data.Common.DbConnection connection,
        CancellationToken cancellationToken)
    {
        if (_databaseOptions.Provider == DatabaseProvider.SqlServer)
        {
            const string sql =
                """
                DECLARE @Result int;
                EXEC @Result = sys.sp_getapplock
                    @Resource = @Resource,
                    @LockMode = 'Exclusive',
                    @LockOwner = 'Session',
                    @LockTimeout = @TimeoutMilliseconds;
                SELECT @Result;
                """;
            var parameters = new DynamicParameters();
            parameters.Add("Resource", ResourceName);
            parameters.Add("TimeoutMilliseconds", _seedOptions.LockTimeoutSeconds * 1000);
            var result = await connection.ExecuteScalarAsync<int>(new CommandDefinition(
                sql,
                parameters,
                cancellationToken: cancellationToken));
            return result >= 0;
        }

        const string mySql = "SELECT GET_LOCK(@Resource, @TimeoutSeconds);";
        var mySqlParameters = new DynamicParameters();
        mySqlParameters.Add("Resource", ResourceName);
        mySqlParameters.Add("TimeoutSeconds", _seedOptions.LockTimeoutSeconds);
        // PostgreSQL 的 pg_try_advisory_lock 只尝试一次。固定在当前会话内等待，不重放任何播种写入。
        var wait = System.Diagnostics.Stopwatch.StartNew();
        var limit = TimeSpan.FromSeconds(_seedOptions.LockTimeoutSeconds);
        do
        {
            var acquired = await connection.ExecuteScalarAsync<int?>(new CommandDefinition(
                mySql,
                mySqlParameters,
                cancellationToken: cancellationToken));
            if (acquired == 1) return true;
            var remaining = limit - wait.Elapsed;
            if (_databaseOptions.Provider != DatabaseProvider.PostgreSql || remaining <= TimeSpan.Zero)
                return false;
            await Task.Delay(TimeSpan.FromMilliseconds(Math.Min(remaining.TotalMilliseconds, 100)), cancellationToken);
        }
        while (wait.Elapsed < limit);
        return false;
    }

    private sealed class LeaseHandle(
        System.Data.Common.DbConnection connection,
        DatabaseProvider provider) : IAsyncDisposable
    {
        private int _disposed;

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
                // 释放也必须静态绑定；即使上游失败，原生进程仍应优先主动释放会话锁。
                var parameters = new DynamicParameters();
                parameters.Add("Resource", ResourceName);
                await connection.ExecuteAsync(new CommandDefinition(
                    releaseSql,
                    parameters,
                    cancellationToken: CancellationToken.None));
            }
            catch
            {
                // 连接关闭同样会释放会话锁，释放命令失败不得覆盖原始 Seed 结果。
            }
            finally
            {
                await connection.DisposeAsync();
            }
        }
    }
}
