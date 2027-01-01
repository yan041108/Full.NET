using Full.NET.Abstractions.Messaging;
using Full.NET.Data.Abstractions;
using Full.NET.Modules.Points.Contracts;
using Microsoft.Extensions.Options;

namespace Full.NET.Modules.Growth.Persistence;

internal sealed record GateRow(int ClosedVersion);

/// <summary>原件持有计划行锁直至原件及 Outbox 一起提交。清算独占同一行，核清未决后永久拒绝该版本及更早的写入。</summary>
internal sealed class GrowthSettlement(IQueryExecutor queries, ICommandExecutor commands, ICommandTransaction transaction,
    IOptions<DatabaseOptions> database) : IGrowthSettlement
{
    private const string Read = "SELECT ClosedVersion FROM fn_growth_gate";
    private const string Scope = " WHERE TenantId = @TenantId AND ProductCode = @ProductCode AND Id = @ProgramId";


    private static readonly SqlStatement Find = new("growth.find_gate", Read + Scope, SqlDataScope.TenantRequired, SqlTenantBinding.CurrentTenantId);
    private static readonly SqlStatement Insert = new("growth.insert_gate", """
        INSERT INTO fn_growth_gate (Id, TenantId, ProductCode, ClosedVersion)
        VALUES (@ProgramId, @TenantId, @ProductCode, 0)
        """, SqlDataScope.TenantRequired, SqlTenantBinding.CurrentTenantId);
    private static readonly SqlStatement ShareSqlServer = new("growth.share_gate_sql_server",
        Read + " WITH (HOLDLOCK)" + Scope, SqlDataScope.TenantRequired, SqlTenantBinding.CurrentTenantId);
    private static readonly SqlStatement LockSqlServer = new("growth.lock_gate_sql_server",
        Read + " WITH (XLOCK, HOLDLOCK)" + Scope, SqlDataScope.TenantRequired, SqlTenantBinding.CurrentTenantId);
    private static readonly SqlStatement Share = new("growth.share_gate", Read + Scope + " FOR SHARE", SqlDataScope.TenantRequired, SqlTenantBinding.CurrentTenantId);
    private static readonly SqlStatement Lock = new("growth.lock_gate", Read + Scope + " FOR UPDATE", SqlDataScope.TenantRequired, SqlTenantBinding.CurrentTenantId);
    private static readonly SqlStatement Seal = new("growth.seal_gate",
        "UPDATE fn_growth_gate SET ClosedVersion = @Version" + Scope + " AND ClosedVersion < @Version", SqlDataScope.TenantRequired, SqlTenantBinding.CurrentTenantId);

    // 同一天手动确认与进入凭证共用一个登录名额。只有同计划同用户的登录任务才能消除这一未决项。
    private static readonly SqlStatement Outstanding = new("growth.unsettled_rewards", """
        SELECT COUNT(*) FROM fn_growth_gate
        WHERE TenantId = @TenantId AND ProductCode = @ProductCode AND Id = @ProgramId AND (
            EXISTS (SELECT 1 FROM fn_growth_checkin
                WHERE TenantId = @TenantId AND ProductCode = @ProductCode AND ProgramId = @ProgramId
                  AND Status IN ('Submitted', 'Pending'))
            OR EXISTS (SELECT 1 FROM fn_growth_activation
                WHERE TenantId = @TenantId AND ProductCode = @ProductCode AND ProgramId = @ProgramId
                  AND Status IN ('Submitted', 'Pending'))
            OR EXISTS (SELECT 1 FROM fn_growth_task
                WHERE TenantId = @TenantId AND ProductCode = @ProductCode AND ProgramId = @ProgramId
                  AND Status IN ('Submitted', 'Pending'))
            OR EXISTS (SELECT 1 FROM fn_growth_contribution
                WHERE TenantId = @TenantId AND ProductCode = @ProductCode AND ProgramId = @ProgramId
                  AND Status IN ('Reviewing', 'Submitted', 'Pending'))
            OR EXISTS (SELECT 1 FROM fn_growth_entry e
                WHERE e.TenantId = @TenantId AND e.ProductCode = @ProductCode AND e.ProgramId = @ProgramId
                  AND NOT EXISTS (SELECT 1 FROM fn_growth_task t
                      WHERE t.TenantId = e.TenantId AND t.ProductCode = e.ProductCode AND t.ProgramId = e.ProgramId
                        AND t.UserId = e.UserId AND t.ActivityDate = e.ActivityDate AND t.Kind = 'Login'))
        )
        """, SqlDataScope.TenantRequired, SqlTenantBinding.CurrentTenantId);

    private static Dictionary<string, object?> Args(string product, Guid program) =>
        new() { ["ProductCode"] = product, ["ProgramId"] = program };

    /// <summary>初始化单独提交，避免首次并发写入时在业务事务内争抢不存在的键或吞掉其他唯一冲突。</summary>
    internal async Task PrepareAsync(string product, Guid program, CancellationToken token)
    {
        var args = Args(product, program);
        if (await queries.QuerySingleOrDefaultAsync<GateRow>(Find, args, token).ConfigureAwait(false) is not null)
            return;
        try
        {
            await transaction.ExecuteAsync(async ct =>
            {
                if (await commands.ExecuteAsync(Insert, args, ct).ConfigureAwait(false) != 1)
                    throw new InvalidOperationException("growth.gate.insert_failed");
                return true;
            }, token).ConfigureAwait(false);
        }
        catch (DataCommandException ex) when (ex.Kind == DataCommandFailureKind.UniqueConstraint)
        {
            if (await queries.QuerySingleOrDefaultAsync<GateRow>(Find, args, token).ConfigureAwait(false) is null)
                throw;
        }
    }

    /// <summary>只能在增长写事务中调用。Oracle 使用排他行锁，其余正式提供程序允许并发共享读。</summary>
    internal async Task<bool> EnterAsync(string product, Guid program, int version, CancellationToken token)
    {
        var sql = database.Value.Provider switch
        {
            DatabaseProvider.SqlServer => ShareSqlServer,
            DatabaseProvider.Oracle => Lock,
            DatabaseProvider.MySql or DatabaseProvider.PostgreSql => Share,
            _ => throw new NotSupportedException("growth.gate.provider")
        };
        var row = await queries.QuerySingleOrDefaultAsync<GateRow>(sql, Args(product, program), token).ConfigureAwait(false);
        return row is not null && row.ClosedVersion < version;
    }

    public async Task<bool> TrySealAsync(string productCode, Guid programId, int version, CancellationToken token)
    {
        if (programId == Guid.Empty || version <= 0)
            return false;
        await PrepareAsync(productCode, programId, token).ConfigureAwait(false);
        return await transaction.ExecuteAsync(async ct =>
        {
            var args = Args(productCode, programId);
            var sql = database.Value.Provider == DatabaseProvider.SqlServer ? LockSqlServer : Lock;
            var row = await queries.QuerySingleOrDefaultAsync<GateRow>(sql, args, ct).ConfigureAwait(false);
            if (row is null || row.ClosedVersion > version
                || await queries.QuerySingleOrDefaultAsync<long>(Outstanding, args, ct).ConfigureAwait(false) != 0)
                return false;
            if (row.ClosedVersion == version)
                return true;
            args.Add("Version", version);
            return await commands.ExecuteAsync(Seal, args, ct).ConfigureAwait(false) == 1;
        }, token).ConfigureAwait(false);
    }
}
