using DotNet.Testcontainers.Builders;
using DotNet.Testcontainers.Containers;
using Full.NET.Data.Abstractions;
using Full.NET.Data.Providers;
using Npgsql;

namespace Full.NET.IntegrationTests.Data;

/// <summary>PostgreSQL 每例独立库，Oracle 在本测试程序集的临时 PDB 内每例独立用户。</summary>
internal sealed class AdditionalDatabaseFixture(
    IContainer? container, string connectionString, IContainer? sharedContainer = null) : IAsyncDisposable
{
    private static readonly SemaphoreSlim OracleStartLock = new(1, 1);
    private static readonly OwnedTestDatabases LocalPostgresDatabases = new();
    private static IContainer? _oracle;
    private static bool _closing;

    public string ConnectionString { get; } = connectionString;

    /// <summary>只在夹具创建的容器中执行备份和恢复工具。</summary>
    internal Task<ExecResult> ExecuteInContainerAsync(IList<string> arguments, CancellationToken cancellationToken) =>
        (container ?? sharedContainer ?? throw new InvalidOperationException("当前测试库没有独立容器。"))
            .ExecAsync(arguments, cancellationToken);

    public static async Task<AdditionalDatabaseFixture> StartAsync(DatabaseProvider provider, CancellationToken token)
    {
        if (provider == DatabaseProvider.Oracle) return await CreateOracleSchemaAsync(token);
        if (provider != DatabaseProvider.PostgreSql) throw new ArgumentOutOfRangeException(nameof(provider));

        if (Environment.GetEnvironmentVariable("FULLNET_TEST_POSTGRES_PORT") is { } port)
            return await CreateLocalPostgresDatabaseAsync(port, token);
        return await StartPostgreSqlAsync(token);
    }

    internal static async Task<AdditionalDatabaseFixture> StartPostgreSqlAsync(CancellationToken token, params string[] options)
    {
        var password = "Fn" + Guid.NewGuid().ToString("N");
        var db = new ContainerBuilder("postgres:17-alpine")
            .WithPortBinding(5432, true)
            .WithCommand(options)
            .WithEnvironment("POSTGRES_PASSWORD", password)
            // 初始化进程退出后正式服务才会监听 TCP，不能只凭初始化日志立即开始测试。
            .WithWaitStrategy(Wait.ForUnixContainer()
                .UntilMessageIsLogged("PostgreSQL init process complete")
                .UntilCommandIsCompleted("pg_isready", "-h", "127.0.0.1", "-U", "postgres"))
            .Build();
        try
        {
            await db.StartAsync(token);
            return new(db, $"Host={db.Hostname};Port={db.GetMappedPublicPort(5432)};Database=postgres;Username=postgres;Password={password}");
        }
        catch
        {
            await db.DisposeAsync();
            throw;
        }
    }

    // 无 Docker 的本机验收仍须每例独立建库。固定环回地址和专用测试角色，不接受任意连接串。
    private static async Task<AdditionalDatabaseFixture> CreateLocalPostgresDatabaseAsync(string port, CancellationToken token)
    {
        var password = Environment.GetEnvironmentVariable("FULLNET_TEST_POSTGRES_PASSWORD");
        if (!int.TryParse(port, out var number) || number is < 1 or > 65535 || string.IsNullOrWhiteSpace(password))
            throw new InvalidOperationException("本机 PostgreSQL 测试必须提供有效端口和专用测试口令。");
        var admin = new NpgsqlConnectionStringBuilder
        {
            Host = "127.0.0.1", Port = number, Database = "postgres", Username = "fullnet_test",
            Password = password, Pooling = false, Timeout = 10
        }.ConnectionString;
        async Task ExecuteAsync(string sql, CancellationToken cancellation, int commandTimeoutSeconds = 30)
        {
            await using var connection = new NpgsqlConnection(admin);
            await connection.OpenAsync(cancellation);
            await using var command = new NpgsqlCommand(sql, connection);
            command.CommandTimeout = commandTimeoutSeconds;
            await command.ExecuteNonQueryAsync(cancellation);
        }
        string ApplicationConnection(string name) => new NpgsqlConnectionStringBuilder(admin) { Database = name, Pooling = true }.ConnectionString;
        async Task DropAsync(string name)
        {
            var connectionString = ApplicationConnection(name);
            // 先禁止停止中的宿主重新连接，再清理此库的直连和运行时 UTC 池键。
            await ExecuteAsync($"ALTER DATABASE {name} WITH ALLOW_CONNECTIONS false", CancellationToken.None);
            using var direct = new NpgsqlConnection(connectionString);
            using var runtime = (NpgsqlConnection)RelationalProvider.Create(DatabaseProvider.PostgreSql, connectionString, nativeSql: true);
            NpgsqlConnection.ClearPool(direct);
            NpgsqlConnection.ClearPool(runtime);
            await ExecuteAsync($"DROP DATABASE {name} WITH (FORCE)", CancellationToken.None, commandTimeoutSeconds: 90);
        }

        // 业务连接保留正常池化。只有本进程成功创建并登记的测试库才允许强制清理。
        var database = await LocalPostgresDatabases.CreateAsync(
            name => ExecuteAsync($"CREATE DATABASE {name} TEMPLATE template0 ENCODING 'UTF8'", token),
            DropAsync);
        return new(null, ApplicationConnection(database));
    }

    internal static Task DisposeLocalPostgresAsync() => LocalPostgresDatabases.CleanupAsync();

    private static async Task<AdditionalDatabaseFixture> CreateOracleSchemaAsync(CancellationToken token)
    {
        await OracleStartLock.WaitAsync(token);
        try
        {
            ObjectDisposedException.ThrowIf(_closing, typeof(AdditionalDatabaseFixture));
            _oracle ??= await StartOracleContainerAsync(token);
            var connection = await CreateOracleSchemaAsync(_oracle, token);
            return new(null, connection, _oracle);
        }
        finally { OracleStartLock.Release(); }
    }

    internal static async Task<AdditionalDatabaseFixture> StartDedicatedOracleAsync(CancellationToken token)
    {
        var database = await StartOracleContainerAsync(token);
        try { return new(database, await CreateOracleSchemaAsync(database, token)); }
        catch { await database.DisposeAsync(); throw; }
    }

    /// <summary>在本用例独占的 Oracle PDB 增建恢复用户，以访问同一容器中的转储文件。</summary>
    internal Task<string> CreateOracleRecoverySchemaAsync(CancellationToken token) =>
        CreateOracleSchemaAsync(container ?? throw new InvalidOperationException("Oracle 恢复需要独占容器。"), token);

    private static async Task<IContainer> StartOracleContainerAsync(CancellationToken token)
    {
        // 离线 CI 可指定同版本镜像。只允许对本次创建的容器执行管理命令。
        var image = Environment.GetEnvironmentVariable("FULLNET_TEST_ORACLE_FREE_IMAGE")
            ?? "gvenzl/oracle-free:23-slim-faststart";
        var db = new ContainerBuilder(image)
            .WithPortBinding(1521, true)
            .WithEnvironment("ORACLE_PASSWORD", "Fn" + Guid.NewGuid().ToString("N")[..24])
            .WithWaitStrategy(Wait.ForUnixContainer().UntilMessageIsLogged("DATABASE IS READY TO USE"))
            .Build();
        try { await db.StartAsync(token); return db; }
        catch { await db.DisposeAsync(); throw; }
    }

    internal static async Task<string> CreateOracleSchemaAsync(IContainer database, CancellationToken token)
    {
        // 标识符和口令只含本地生成的字母数字，不允许来自配置或用例输入。
        var owner = "FN" + Guid.NewGuid().ToString("N")[..20].ToUpperInvariant();
        var password = "Fn" + Guid.NewGuid().ToString("N")[..24];
        var grant = await database.ExecAsync(["sh", "-c",
            $"""
            sqlplus -s '/ as sysdba' <<'SQL'
            whenever sqlerror exit failure
            alter session set container=FREEPDB1;
            create user {owner} identified by "{password}" quota unlimited on users;
            grant create session, create table, create view, create sequence, create procedure to {owner};
            grant execute on sys.dbms_lock to {owner};
            grant execute on sys.dbms_crypto to {owner};
            grant execute on sys.dbms_flashback to {owner};
            grant select on sys.v_$database to {owner};
            grant select on sys.v_$log to {owner};
            grant select on sys.v_$archived_log to {owner};
            grant select on sys.v_$session to {owner};
            exit
            SQL
            """], token);
        Assert.AreEqual(0L, grant.ExitCode, "创建 Oracle 隔离用户失败。");
        return $"User Id={owner};Password={password};Data Source={database.Hostname}:{database.GetMappedPublicPort(1521)}/FREEPDB1";
    }

    // Oracle 所有用例使用不同 schema，结束时统一释放实例和专用数据卷。
    internal static async Task DisposeSharedOracleAsync()
    {
        await OracleStartLock.WaitAsync();
        try
        {
            _closing = true;
            if (_oracle is not null) await _oracle.DisposeAsync();
        }
        finally { OracleStartLock.Release(); }
    }

    public ValueTask DisposeAsync() => container?.DisposeAsync() ?? ValueTask.CompletedTask;
}
