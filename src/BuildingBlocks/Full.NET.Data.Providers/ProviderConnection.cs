using System.Diagnostics.CodeAnalysis;
using Npgsql;
#if FULLNET_ORACLE
using Oracle.ManagedDataAccess.Client;
#endif
using System.Data;
using System.Data.Common;

namespace Full.NET.Data.Providers;

/// <summary>在租户守卫和 Dapper 参数展开之后进行数据库方言绑定。事务归属始终是同一个物理连接。</summary>
/// <param name="inner">底层驱动连接，由此包装器负责释放。</param>
internal sealed class ProviderConnection(DbConnection inner)
    : DbConnection
{
    private readonly DbConnection _inner = inner;

    public DbConnection InnerConnection => _inner;

    protected override DbTransaction BeginDbTransaction(IsolationLevel isolationLevel) =>
        _inner.BeginTransaction(isolationLevel);

    protected override DbCommand CreateDbCommand() =>
        new ProviderCommand(this, _inner.CreateCommand());

    public override void ChangeDatabase(string databaseName) =>
        _inner.ChangeDatabase(databaseName);

    public override void Close() => _inner.Close();

    public override void Open() => _inner.Open();

    public override Task OpenAsync(CancellationToken cancellationToken) =>
        _inner.OpenAsync(cancellationToken);

    [AllowNull]
    public override string ConnectionString
    {
        get => _inner.ConnectionString;
        set => _inner.ConnectionString = value;
    }

    public override string Database => _inner.Database;

    public override ConnectionState State => _inner.State;

    public override string DataSource => _inner.DataSource;

    public override string ServerVersion => _inner.ServerVersion;

    protected override void Dispose(bool disposing)
    {
        if (disposing)
        {
            _inner.Dispose();
        }

        base.Dispose(disposing);
    }

    public override ValueTask DisposeAsync() => _inner.DisposeAsync();
}

/// <summary>在执行前把框架命令的 SQL 与参数转换为驱动命令，保留原连接上的事务。</summary>
/// <param name="owner">命令对外关联的框架连接；释放命令不会释放该连接。</param>
/// <param name="inner">由此包装器负责释放的底层驱动命令。</param>
internal sealed class ProviderCommand(ProviderConnection owner, DbCommand inner) : DbCommand
{
    private readonly DbCommand _inner = inner;

    // 使用独立参数集合，防止 ODP.NET 在 Dapper 写入 Guid 时按平台字节序提前转换。
    private readonly NpgsqlCommand _parameters = new();

    private DbCommand Bind()
    {
        var oracle = _inner is not NpgsqlCommand;
        // 同一命令可能再次绑定；旧参数和 Oracle 输出参数不能带入下一次执行。
        _inner.Parameters.Clear();
        IReadOnlySet<string>? names = null;
        if (oracle)
        {
            var plan = ProviderSql.GetOraclePlan(CommandText);
            _inner.CommandText = plan.Sql;
            // Dapper 允许 SQL 分支共用一组参数，ODP.NET 拒绝没有占位符的多余绑定。
            names = plan.ParameterNames;
        }
        else
        {
            var nullNames = _parameters.Parameters.Where(parameter => parameter.Value is null or DBNull)
                .Select(parameter => parameter.ParameterName.TrimStart('@', ':'))
                .ToHashSet(StringComparer.OrdinalIgnoreCase);
            _inner.CommandText = ProviderSql.Render(CommandText, oracle: false, nullNames);
        }
        foreach (NpgsqlParameter source in _parameters.Parameters)
        {
            var parameter = _inner.CreateParameter();
            parameter.ParameterName = source.ParameterName.TrimStart('@', ':');
            if (names is not null && !names.Contains(parameter.ParameterName)) continue;
            var value = source.Value;
            parameter.Value = value switch
            {
                // Oracle 把空串当 NULL。前缀本身也要转义，防止两个合法输入映射到相同值。
                string text when oracle && (text.Length == 0 || text.StartsWith('\u0001')) => "\u0001" + text,
                Guid guid when oracle => guid.ToByteArray(bigEndian: true),
                DateTimeOffset instant => instant.UtcDateTime,
                DateTime { Kind: DateTimeKind.Local } local => local.ToUniversalTime(),
                DateTime date => DateTime.SpecifyKind(date, DateTimeKind.Utc),
                bool flag => flag ? (short)1 : (short)0,
                _ => value ?? DBNull.Value
            };
#if FULLNET_ORACLE
            if (parameter is OracleParameter op)
            {
                if (value is Guid) op.OracleDbType = OracleDbType.Raw;
                if (value is DateTimeOffset or DateTime) op.OracleDbType = OracleDbType.TimeStamp;
                if (value is string { Length: > 4000 }) op.OracleDbType = OracleDbType.Clob;
                if (value is byte[] { Length: > 2000 }) op.OracleDbType = OracleDbType.Blob;
            }
#endif
            _inner.Parameters.Add(parameter);
        }
#if FULLNET_ORACLE
        if (_inner is OracleCommand oc)
        {
            oc.BindByName = true;
            ProviderSql.BindOracleBatch(oc);
        }
#endif
        return _inner;
    }

    protected override DbDataReader ExecuteDbDataReader(CommandBehavior behavior) =>
        Wrap(Bind().ExecuteReader(behavior));

    private static DbDataReader Wrap(DbDataReader reader) => new ProviderValueReader(reader);

    protected override async Task<DbDataReader> ExecuteDbDataReaderAsync(
        CommandBehavior behavior, CancellationToken cancellationToken) =>
        Wrap(await Bind().ExecuteReaderAsync(behavior, cancellationToken));

    [AllowNull]
    public override string CommandText { get; set; } = string.Empty;

    public override int CommandTimeout
    {
        get => _inner.CommandTimeout;
        set => _inner.CommandTimeout = value;
    }

    public override CommandType CommandType
    {
        get => _inner.CommandType;
        set => _inner.CommandType = value;
    }

    public override bool DesignTimeVisible
    {
        get => _inner.DesignTimeVisible;
        set => _inner.DesignTimeVisible = value;
    }

    public override UpdateRowSource UpdatedRowSource
    {
        get => _inner.UpdatedRowSource;
        set => _inner.UpdatedRowSource = value;
    }

    protected override DbConnection? DbConnection
    {
        get => _inner.Connection is null ? null : owner;
        set => _inner.Connection = value is ProviderConnection wrapper ? wrapper.InnerConnection : value;
    }

    protected override DbParameterCollection DbParameterCollection => _parameters.Parameters;

    protected override DbTransaction? DbTransaction
    {
        get => _inner.Transaction;
        set => _inner.Transaction = value;
    }

    public override void Cancel() => _inner.Cancel();

    public override int ExecuteNonQuery() => Affected(Bind().ExecuteNonQuery());

    public override async Task<int> ExecuteNonQueryAsync(CancellationToken cancellationToken) =>
        Affected(await Bind().ExecuteNonQueryAsync(cancellationToken).ConfigureAwait(false));

    // 仅显式请求计数的 Oracle 匿名块使用输出参数；其他命令保留驱动返回值。
    private int Affected(int count) =>
#if FULLNET_ORACLE
        _inner is OracleCommand oracle && oracle.Parameters.Contains("fn_count")
            ? int.Parse(oracle.Parameters["fn_count"].Value.ToString()!, System.Globalization.CultureInfo.InvariantCulture)
            : count;
#else
        count;
#endif

    public override object? ExecuteScalar() => Bind().ExecuteScalar();

    public override Task<object?> ExecuteScalarAsync(CancellationToken cancellationToken) =>
        Bind().ExecuteScalarAsync(cancellationToken);

    protected override DbParameter CreateDbParameter() => _parameters.CreateParameter();

    public override void Prepare() => Bind().Prepare();

    protected override void Dispose(bool disposing)
    {
        if (disposing)
        {
            _parameters.Dispose();
            _inner.Dispose();
        }

        base.Dispose(disposing);
    }
}
