using System.Data.Common;
using System.Data;
using System.Diagnostics;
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
    private readonly DatabaseOptions _options;
    private readonly Lazy<DistributedScript[]>? _requiredScripts;
    private readonly string? _database;

    public DbConnectionFactory(IOptions<DatabaseOptions> options, IOptions<FrameworkManifestMigrationOptions>? manifest = null)
    {
        var databaseOptions = options.Value;
        _options = databaseOptions;
        _provider = databaseOptions.Provider;
        _connectionString = _provider is DatabaseProvider.MySql or DatabaseProvider.TiDb or DatabaseProvider.OceanBase
            ? MySqlConnectionStringPolicy.Create(
                databaseOptions.ConnectionString,
                databaseOptions.MySqlGuidStorageMode,
                allowUserVariables: false)
            : databaseOptions.ConnectionString;
        if (_provider is DatabaseProvider.TiDb or DatabaseProvider.OceanBase)
        {
            var settings = new MySqlConnectionStringBuilder(_connectionString);
            if (databaseOptions.MySqlGuidStorageMode != MySqlGuidStorageMode.Binary16 ||
                string.IsNullOrWhiteSpace(settings.Database) || settings.Pooling && !settings.ConnectionReset)
                throw new InvalidOperationException("分布式主库需要 Binary16、目标库名和连接池会话重置。");
            _database = settings.Database;
            _requiredScripts = new(() => DistributedScript.Read(_provider,
                FrameworkManifestMigrationScope.TryLoadAllowedScriptNames(manifest?.Value ?? new())));
        }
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
        DatabaseProvider.TiDb or DatabaseProvider.OceanBase => new MySqlConnection(_connectionString),
        _ => throw new ArgumentOutOfRangeException(
            nameof(DatabaseOptions.Provider),
            _provider,
            "Unsupported database provider."),
    };

    /// <summary>在每次借出的原会话上核实目标和契约。事务内复用同一条已检查连接。</summary>
    public async ValueTask VerifySessionAsync(DbConnection connection, CancellationToken token)
    {
        if (_requiredScripts is null) return;
        await using var command = ((MySqlConnection)connection).CreateCommand();
        command.CommandTimeout = Math.Clamp(_options.CommandTimeoutSeconds, 1, 5);
        await MySqlServerIdentity.VerifyTargetAsync(command, _options, _database!, token);
        const string configureSession = "SET SESSION time_zone = '+00:00', SESSION autocommit = 1, SESSION foreign_key_checks = 1";
        command.CommandText = _provider == DatabaseProvider.TiDb
            ? configureSession + ", SESSION tidb_txn_mode = 'pessimistic'"
            : configureSession;
        await command.ExecuteNonQueryAsync(token);
        if (!await VerifyContractAsync(command, _requiredScripts.Value, token).ConfigureAwait(false))
            throw new InvalidOperationException("分布式主库契约或迁移状态不满足执行要求。");
    }

    private async Task<bool> VerifyContractAsync(MySqlCommand command, DistributedScript[] requiredScripts, CancellationToken token)
    {
        var startedAt = Stopwatch.GetTimestamp();
        try
        {
            return await DistributedScript.IsReadyAsync(command, requiredScripts, token, verifyUuidContract: true)
                .ConfigureAwait(false);
        }
        catch (MySqlException exception) when (_provider == DatabaseProvider.TiDb &&
            exception.ErrorCode == MySqlErrorCode.CommandTimeoutExpired &&
            command.Connection?.State == ConnectionState.Open && !token.IsCancellationRequested)
        {
            // 只重新读取原会话的权威契约，迁移校验返回不匹配时直接拒绝连接。
            // 使用已配置的命令预算，且最多增加三秒。业务语句和事务尚未开始。
            var budget = TimeSpan.FromSeconds(Math.Min(_options.CommandTimeoutSeconds, command.CommandTimeout + 3));
            var remaining = budget - Stopwatch.GetElapsedTime(startedAt);
            if (remaining <= TimeSpan.Zero) throw;

            using var deadline = CancellationTokenSource.CreateLinkedTokenSource(token);
            deadline.CancelAfter(remaining);
            command.CommandTimeout = (int)Math.Ceiling(remaining.TotalSeconds);
            return await DistributedScript.IsReadyAsync(command, requiredScripts, deadline.Token, verifyUuidContract: true)
                .ConfigureAwait(false);
        }
    }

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
