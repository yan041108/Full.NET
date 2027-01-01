using Full.NET.Abstractions.Ids;
using Full.NET.Abstractions.Messaging;
using Full.NET.Abstractions.Time;
using Full.NET.Data.Abstractions;
using Full.NET.Modules.Identity.Contracts;
using Microsoft.Extensions.Options;

namespace Full.NET.Modules.Growth.Persistence;

internal sealed record ActivationIdentity(Guid UserId, Guid ParticipantId, Guid? SurvivorId);

/// <summary>保留最小资格关联。只有完整的旧组可以继续归并，旧凭证不得拆分已核实的关系。</summary>
internal sealed class ActivationIdentities(IQueryExecutor queries, ICommandExecutor commands,
    ICommandTransaction transaction, IIdGenerator ids, IClock clock, IOptions<DatabaseOptions> database)
{
    private const string Projection = "SELECT UserId, ParticipantId, SurvivorId FROM fn_growth_identity";
    private const string Scope = " WHERE TenantId = @TenantId AND ProductCode = @ProductCode";
    private const string Member = " AND (UserId = @UserId OR ParticipantId = @ParticipantId)";

    private static readonly SqlStatement Find = new("growth.activation_identity", Projection + Scope
        + " AND (UserId = @UserId OR ParticipantId = @ParticipantId OR SurvivorId = @ParticipantId)", SqlDataScope.TenantRequired, SqlTenantBinding.CurrentTenantId);
    private static readonly SqlStatement LockSqlServer = new("growth.lock_identity_sql_server",
        Projection + " WITH (UPDLOCK, ROWLOCK)" + Scope + Member, SqlDataScope.TenantRequired, SqlTenantBinding.CurrentTenantId);
    private static readonly SqlStatement Lock = new("growth.lock_identity", Projection + Scope + Member + " FOR UPDATE", SqlDataScope.TenantRequired, SqlTenantBinding.CurrentTenantId);

    private static readonly SqlStatement Insert = new("growth.insert_activation_identity", """
        INSERT INTO fn_growth_identity
            (Id, TenantId, ProductCode, UserId, ParticipantId, SurvivorId, CreatedAtUtc, MergedAtUtc)
        VALUES (@Id, @TenantId, @ProductCode, @UserId, @ParticipantId, @SurvivorId, @NowUtc, @MergedAtUtc)
        """, SqlDataScope.TenantRequired, SqlTenantBinding.CurrentTenantId);

    private static readonly SqlStatement Merge = new("growth.merge_activation_identity", """
        UPDATE fn_growth_identity SET SurvivorId = @SurvivorId, MergedAtUtc = @MergedAtUtc
        WHERE TenantId = @TenantId AND ProductCode = @ProductCode AND UserId = @UserId
          AND ParticipantId = @ParticipantId AND SurvivorId IS NULL
        """, SqlDataScope.TenantRequired, SqlTenantBinding.CurrentTenantId);

    // 调整组归属时保留每个账号首次合并的时间，不触碰原件、钱包或积分申请。
    private static readonly SqlStatement Move = new("growth.move_activation_identity", """
        UPDATE fn_growth_identity SET SurvivorId = @SurvivorId
        WHERE TenantId = @TenantId AND ProductCode = @ProductCode AND UserId = @UserId
          AND ParticipantId = @ParticipantId AND SurvivorId = @PreviousId
        """, SqlDataScope.TenantRequired, SqlTenantBinding.CurrentTenantId);

    private static Dictionary<string, object?> Args(string product, ProductIdentity identity) => new()
    {
        ["ProductCode"] = product, ["UserId"] = identity.UserId, ["ParticipantId"] = identity.ParticipantId
    };

    private Task<IReadOnlyList<ActivationIdentity>> ReadAsync(string product, ProductIdentity member, CancellationToken token) =>
        queries.QueryAsync<ActivationIdentity>(Find, Args(product, member), token);

    internal async Task<bool> MatchesAsync(string product, VerifiedParticipant evidence, CancellationToken token)
    {
        var rows = await ReadAsync(product, evidence.Current, token).ConfigureAwait(false);
        if (evidence.MergedFrom.Count == 0)
            return rows.All(x => x.SurvivorId is null);
        return rows.Count == evidence.MergedFrom.Count + 1
            && rows.All(x => x.SurvivorId == evidence.Current.ParticipantId)
            && rows.Select(x => new ProductIdentity(x.UserId, x.ParticipantId)).ToHashSet()
                .SetEquals(evidence.MergedFrom.Append(evidence.Current));
    }

    private Task<IReadOnlyList<ActivationIdentity>> LockAsync(string product, ProductIdentity member, CancellationToken token)
    {
        var sql = database.Value.Provider switch
        {
            DatabaseProvider.SqlServer => LockSqlServer,
            DatabaseProvider.MySql or DatabaseProvider.PostgreSql or DatabaseProvider.Oracle => Lock,
            _ => throw new NotSupportedException("growth.identity.provider")
        };
        return queries.QueryAsync<ActivationIdentity>(sql, Args(product, member), token);
    }

    /// <summary>在原单事务中锁定保留账号并重验整组。未归并的账号以唯一键和并发归并互斥。</summary>
    internal async Task<bool> ReserveAsync(string product, VerifiedParticipant evidence, CancellationToken token)
    {
        if (evidence.MergedFrom.Count == 0)
        {
            await WriteAsync(product, evidence.Current, null, null, clock.UtcNow, token).ConfigureAwait(false);
            return true;
        }
        var rows = await LockAsync(product, evidence.Current, token).ConfigureAwait(false);
        return rows.Count == 1 && rows[0].SurvivorId == evidence.Current.ParticipantId
            && await MatchesAsync(product, evidence, token).ConfigureAwait(false);
    }

    private async Task WriteAsync(string product, ProductIdentity member, ActivationIdentity? previous,
        Guid? survivor, DateTimeOffset now, CancellationToken token)
    {
        var args = Args(product, member);
        args.Add("SurvivorId", survivor);
        SqlStatement sql;
        if (previous?.SurvivorId is Guid prior)
        {
            if (prior == survivor)
                return;
            args.Add("PreviousId", prior);
            sql = Move;
        }
        else
        {
            args.Add("MergedAtUtc", survivor.HasValue ? now : null);
            sql = Merge;
            if (previous is null)
            {
                args.Add("Id", ids.NewId());
                args.Add("NowUtc", now);
                sql = Insert;
            }
        }
        if (await commands.ExecuteAsync(sql, args, token).ConfigureAwait(false) != 1)
            throw new InvalidOperationException("growth.activation.identity_changed");
    }

    /// <summary>成员只增不减。允许归并两个完整组，不允许通过更换保留人复活已退出的账号。</summary>
    internal async Task RecordMergeAsync(string product, VerifiedParticipant evidence, Func<bool> stillValid, CancellationToken token)
    {
        if (evidence.MergedFrom.Count == 0 || await MatchesAsync(product, evidence, token).ConfigureAwait(false))
            return;
        var members = evidence.MergedFrom.Append(evidence.Current).OrderBy(x => x.ParticipantId).ToArray();
        try
        {
            await transaction.ExecuteAsync(async ct =>
            {
                // 各实例都按参与者顺序取锁。交叠的两份证明必须串行重读原组，不能各自追加后拼成未经核验的组。
                var known = new Dictionary<Guid, ActivationIdentity>();
                foreach (var member in members)
                {
                    var rows = await LockAsync(product, member, ct).ConfigureAwait(false);
                    if (rows.Count == 0)
                        continue;
                    if (rows.Count != 1 || rows[0].UserId != member.UserId || rows[0].ParticipantId != member.ParticipantId)
                        return false;
                    known.Add(member.ParticipantId, rows[0]);
                }
                var survivor = evidence.Current.ParticipantId;
                if (known.GetValueOrDefault(survivor)?.SurvivorId is Guid current && current != survivor)
                    return false;
                foreach (var group in known.Values.Where(x => x.SurvivorId.HasValue).GroupBy(x => x.SurvivorId!.Value))
                {
                    if (!known.TryGetValue(group.Key, out var root) || root.SurvivorId != group.Key)
                        return false;
                    var complete = await ReadAsync(product, new(root.UserId, root.ParticipantId), ct).ConfigureAwait(false);
                    if (!group.ToHashSet().SetEquals(complete))
                        return false;
                }
                var now = clock.UtcNow;
                foreach (var member in members)
                    await WriteAsync(product, member, known.GetValueOrDefault(member.ParticipantId), survivor, now, ct)
                        .ConfigureAwait(false);
                if (!stillValid())
                    throw new InvalidOperationException("growth.activation.proof_changed");
                return true;
            }, token).ConfigureAwait(false);
        }
        catch (DataCommandException ex) when (ex.Kind == DataCommandFailureKind.UniqueConstraint)
        {
            // 两个实例首次遇到同一个新账号时，只有已提交的完整同组证明才算成功重放。
            if (!await MatchesAsync(product, evidence, token).ConfigureAwait(false))
                throw;
        }
    }
}
