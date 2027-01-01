using System.Data;
using System.Data.Common;
using System.Diagnostics;
using Full.NET.Abstractions.Tenancy;
using Full.NET.Data.Abstractions;

namespace Full.NET.Data.Dapper;

/// <summary>
/// 数据库会话（Database Session），非事务命令按次租用连接，显式事务持有唯一连接。
/// </summary>
/// <remarks>
/// <para>生命周期：Scoped，与业务请求/工作单元绑定；Dispose 时按事务→连接顺序释放资源。</para>
/// <para>线程安全：该类非线程安全，不应在并发异步流中共享同一实例。</para>
/// <para>事务隔离级别：默认使用 ReadCommitted，以避免脏读并平衡并发性能。</para>
/// </remarks>
/// <param name="connectionFactory">物理连接工厂。</param>
/// <param name="admissionGate">连接准入预算。</param>
/// <param name="telemetry">连接指标。</param>
/// <param name="admissionPriority">当前准入优先级。</param>
/// <param name="authorizationRead">独立权威读取范围，默认不使用授权预留。</param>
/// <param name="currentTenant">请求作用域的可信租户，未解析和 Host 不建立虚构租户分区。</param>
internal sealed class DbSession(
    IDbConnectionFactory connectionFactory,
    DatabaseAdmissionGate admissionGate,
    DatabaseConnectionTelemetry telemetry,
    DatabaseAdmissionPriorityScope admissionPriority, DatabaseAuthorizationReadScope? authorizationRead = null,
    ICurrentTenant? currentTenant = null)
    : IAsyncDisposable, IDbTransactionCoordinator, IDataTransactionState
{
    private DbTransaction? _transaction;
    private long _transactionStartedAt;
    private DbSessionConnectionLease? _transactionConnectionLease;
    private DbSessionConnectionLease? _pinnedConnectionLease;

    /// <summary>
    /// 获取当前活动的数据库事务；若未开启事务则为 null。
    /// </summary>
    /// <summary>内层失败一旦标记，当前本地事务只能回滚。</summary>
    public bool IsRollbackOnly { get; private set; }

    public void MarkRollbackOnly() => IsRollbackOnly = true;

    public DbTransaction? Transaction => _transaction;

    /// <summary>
    /// 获取一个值，指示当前会话是否已开启活动事务。
    /// </summary>
    public bool HasTransaction => _transaction is not null;

    /// <summary>
    /// 为一次命令获取连接租约；无事务时由租约拥有连接，有事务时只借用会话连接。
    /// </summary>
    /// <param name="cancellationToken">用于取消打开连接操作的令牌。</param>
    /// <returns>包含已打开连接和当前事务的异步租约。</returns>
    public async Task<DbSessionConnectionLease> AcquireConnectionAsync(
        CancellationToken cancellationToken)
    {
        if (_transaction is not null)
        {
            return DbSessionConnectionLease.CreateBorrowed(
                _transactionConnectionLease!.Connection,
                _transaction);
        }

        if (_pinnedConnectionLease is not null)
            return DbSessionConnectionLease.CreateBorrowed(_pinnedConnectionLease.Connection, null);

        return await OpenOwnedConnectionAsync(cancellationToken).ConfigureAwait(false);
    }

    /// <summary>
    /// 以 ReadCommitted 隔离级别异步开启新的数据库事务。
    /// </summary>
    /// <param name="cancellationToken">用于取消开启事务操作的令牌。</param>
    /// <exception cref="InvalidOperationException">当当前会话已存在活动事务时抛出。</exception>
    public async Task BeginAsync(CancellationToken cancellationToken)
    {
        if (_transaction is not null)
        {
            throw new InvalidOperationException("A database transaction is already active.");
        }

        var connectionLease = _pinnedConnectionLease is null
            ? await OpenOwnedConnectionAsync(cancellationToken).ConfigureAwait(false)
            : DbSessionConnectionLease.CreateBorrowed(_pinnedConnectionLease.Connection, null);
        try
        {
            var transaction = await connectionLease.Connection
                .BeginTransactionAsync(IsolationLevel.ReadCommitted, cancellationToken)
                .ConfigureAwait(false);
            _transactionStartedAt = Stopwatch.GetTimestamp();
            connectionLease.Transaction = transaction;
            _transactionConnectionLease = connectionLease;
            _transaction = transaction;
            IsRollbackOnly = false;
        }
        catch
        {
            await connectionLease.DisposeAsync().ConfigureAwait(false);
            throw;
        }
    }

    /// <summary>
    /// 异步提交当前活动的数据库事务，并释放事务资源。
    /// </summary>
    /// <param name="cancellationToken">用于取消提交操作的令牌。</param>
    /// <exception cref="InvalidOperationException">当当前会话无活动事务时抛出。</exception>
    public async Task CommitAsync(CancellationToken cancellationToken)
    {
        var transaction = _transaction ?? throw new InvalidOperationException(
            "No database transaction is active.");

        if (IsRollbackOnly)
            throw new InvalidOperationException("The transaction is marked for rollback.");

        await transaction.CommitAsync(cancellationToken).ConfigureAwait(false);
        _transaction = null;
        try
        {
            await transaction.DisposeAsync().ConfigureAwait(false);
        }
        finally
        {
            await ReleaseTransactionConnectionAsync().ConfigureAwait(false);
        }
    }

    /// <summary>
    /// 异步回滚当前活动的数据库事务（若存在），并释放事务资源。
    /// </summary>
    /// <param name="cancellationToken">用于取消回滚操作的令牌。</param>
    /// <remarks>无活动事务时为 no-op，允许在不确定状态下安全重复调用。</remarks>
    public async Task RollbackAsync(CancellationToken cancellationToken)
    {
        var transaction = _transaction;
        if (transaction is null)
        {
            return;
        }

        _transaction = null;
        try
        {
            await transaction.RollbackAsync(cancellationToken).ConfigureAwait(false);
        }
        finally
        {
            try
            {
                await transaction.DisposeAsync().ConfigureAwait(false);
            }
            finally
            {
                await ReleaseTransactionConnectionAsync().ConfigureAwait(false);
            }
        }
    }

    /// <summary>
    /// 异步释放当前会话持有的事务与连接资源。
    /// </summary>
    /// <remarks>
    /// 释放顺序：先 DbTransaction（若未提交/回滚将隐式回滚），后事务连接租约。
    /// </remarks>
    public async ValueTask DisposeAsync()
    {
        try
        {
            var transaction = _transaction;
            _transaction = null;
            if (transaction is not null)
            {
                await transaction.DisposeAsync().ConfigureAwait(false);
            }
        }
        finally
        {
            try { await ReleaseTransactionConnectionAsync().ConfigureAwait(false); }
            finally
            {
                var pinned = _pinnedConnectionLease;
                _pinnedConnectionLease = null;
                if (pinned is not null) await pinned.DisposeAsync().ConfigureAwait(false);
            }
        }
    }

    internal async Task<DbSessionConnectionLease> PinConnectionAsync(CancellationToken cancellationToken)
    {
        if (_transaction is not null || _pinnedConnectionLease is not null)
            throw new InvalidOperationException("控制锁必须在无事务且未固定连接的作用域获取。");
        var lease = await OpenOwnedConnectionAsync(cancellationToken).ConfigureAwait(false);
        _pinnedConnectionLease = lease;
        return lease;
    }

    internal async ValueTask ReleasePinnedConnectionAsync(DbSessionConnectionLease lease)
    {
        if (!ReferenceEquals(_pinnedConnectionLease, lease)) throw new InvalidOperationException("控制锁连接归属不匹配。");
        if (_transaction is not null) await RollbackAsync(CancellationToken.None).ConfigureAwait(false);
        _pinnedConnectionLease = null;
        await lease.DisposeAsync().ConfigureAwait(false);
    }

    private async Task<DbSessionConnectionLease> OpenOwnedConnectionAsync(
        CancellationToken cancellationToken)
    {
        var connection = connectionFactory.Create();
        DatabaseAdmissionLease? admissionLease = null;
        var acquisitionStartedAt = Stopwatch.GetTimestamp();
        var accessMode = authorizationRead?.IsActive == true ? DatabaseConnectionAccessMode.Authorization
            : admissionPriority.IsCritical ? DatabaseConnectionAccessMode.Critical : DatabaseConnectionAccessMode.Normal;
        try
        {
            try
            {
                admissionLease = accessMode == DatabaseConnectionAccessMode.Authorization
                    ? await admissionGate.AcquireAuthorizationAsync(cancellationToken).ConfigureAwait(false)
                    : accessMode == DatabaseConnectionAccessMode.Critical
                    ? await admissionGate.AcquireCriticalAsync(cancellationToken).ConfigureAwait(false)
                    : await admissionGate.AcquireOrdinaryAsync(
                        currentTenant is { IsAvailable: true, IsHost: false } ? currentTenant.Id : null,
                        admissionPriority.IsBulk, cancellationToken).ConfigureAwait(false);
            }
            finally
            {
                // 准入拒绝/取消也记录实际阶段耗时；未进入 OpenAsync 时不制造打开样本。
                telemetry.RecordPhase(DatabaseConnectionPhase.Admission, accessMode,
                    Stopwatch.GetElapsedTime(acquisitionStartedAt));
            }
            var openStartedAt = Stopwatch.GetTimestamp();
            try
            {
                await connection.OpenAsync(cancellationToken).ConfigureAwait(false);
                await connectionFactory.VerifySessionAsync(connection, cancellationToken).ConfigureAwait(false);
            }
            catch (OperationCanceledException)
                when (cancellationToken.IsCancellationRequested)
            {
                telemetry.RecordAcquisition(
                    DatabaseConnectionAcquireOutcome.Canceled,
                    Stopwatch.GetElapsedTime(acquisitionStartedAt));
                throw;
            }
            catch
            {
                telemetry.RecordAcquisition(
                    DatabaseConnectionAcquireOutcome.Failure,
                    Stopwatch.GetElapsedTime(acquisitionStartedAt));
                throw;
            }
            finally
            {
                telemetry.RecordPhase(DatabaseConnectionPhase.Open, accessMode,
                    Stopwatch.GetElapsedTime(openStartedAt));
            }

            telemetry.RecordAcquisition(
                DatabaseConnectionAcquireOutcome.Success,
                Stopwatch.GetElapsedTime(acquisitionStartedAt));
            return DbSessionConnectionLease.CreateOwned(
                connection,
                admissionLease,
                telemetry,
                Stopwatch.GetTimestamp(),
                accessMode);
        }
        catch
        {
            try
            {
                await connection.DisposeAsync().ConfigureAwait(false);
            }
            finally
            {
                // Provider 释放失败不能吞掉准入许可归还，否则后续请求会永久失去这部分容量。
                if (admissionLease is not null)
                {
                    await admissionLease.DisposeAsync().ConfigureAwait(false);
                }
            }

            throw;
        }
    }

    private async ValueTask ReleaseTransactionConnectionAsync()
    {
        var connectionLease = _transactionConnectionLease;
        _transactionConnectionLease = null;
        if (connectionLease is null) return;

        // 提交、回滚与作用域兜底都收敛到这里。先截断事务计时，再释放连接和准入许可。
        var held = Stopwatch.GetElapsedTime(_transactionStartedAt);
        try
        {
            await connectionLease.DisposeAsync().ConfigureAwait(false);
        }
        finally
        {
            telemetry.RecordTransactionHold(held);
        }
    }
}
