using System.Globalization;
using Full.NET.Abstractions.Ids;
using Full.NET.Abstractions.Messaging;
using Full.NET.Abstractions.Results;
using Full.NET.Abstractions.Time;
using Full.NET.Data.Abstractions;
using Full.NET.Modules.Points.Contracts;
using Full.NET.Modules.Points.Domain;
using Full.NET.Modules.Points.Persistence;
using static Full.NET.Modules.Points.Persistence.PointsStore;

namespace Full.NET.Modules.Points.Features;

/// <summary>积分写入只在本地事务执行，调用前已经解析产品和成员。条件写入失败时整笔回滚。</summary>
internal sealed partial class PointsService(PointsStore store, ICommandTransaction transaction, IIdGenerator ids, IClock clock,
    IEnumerable<GrowthReceiptWriter> growthWriters, IEnumerable<IActivationApproval> activationApprovals,
    IEnumerable<IGrowthSettlement> settlements, IEnumerable<IReferralAppealSource> referralAppeals)
{
    private static string Number(long value) => value.ToString(CultureInfo.InvariantCulture);
    private static Result<T> Missing<T>() => Result<T>.Failure(new("points.resource.not_found", "Resource not found.", ErrorType.NotFound));
    private static Result<T> Conflict<T>() => Result<T>.Failure(new("points.operation.conflict", "Operation conflicts with current state.", ErrorType.Conflict));
    private static Result<Receipt> Invalid() => Result<Receipt>.Failure(new("points.request.invalid", "Invalid points request.", ErrorType.Validation));
    private static Result<Receipt> Denied() => Result<Receipt>.Failure(new("points.review.denied", "Independent review required.", ErrorType.Forbidden));
    private static Result<Receipt> Done(Guid id, string status) => Result<Receipt>.Success(new(id, status));

    private async Task<Result<T>> AtomicAsync<T>(Func<bool> admitted, Func<CancellationToken, Task<Result<T>>> operation, CancellationToken token)
    {
        try
        {
            return await transaction.ExecuteResultAsync(async ct =>
            {
                var result = await operation(ct).ConfigureAwait(false);
                // 撤权时返回失败，由事务边界撤销本次写入的预算、快照和流水。
                return result.IsSuccess && !admitted()
                    ? Result<T>.Failure(new("points.product.denied", "Product access denied.", ErrorType.Forbidden))
                    : result;
            }, token).ConfigureAwait(false);
        }
        catch (PointsConcurrencyException)
        {
            return Conflict<T>();
        }
        catch (DataCommandException ex) when (ex.Kind == DataCommandFailureKind.UniqueConstraint)
        {
            return Conflict<T>();
        }
    }

    private Task<ProgramRow?> ProgramAsync(Access access, Guid program, CancellationToken token) =>
        store.OneAsync<ProgramRow>(PointsSql.ProgramById, Parameters(access.Product, ("ProgramId", program)), token);

    private Task<AccountRow?> AccountAsync(Access access, Guid program, Guid user, CancellationToken token) =>
        store.OneAsync<AccountRow>(PointsSql.Account, Parameters(access.Product, ("ProgramId", program), ("UserId", user)), token);

    private Task SaveAsync(ProgramRow plan, CancellationToken token) =>
        store.WriteAsync(PointsSql.SaveProgram, Parameters(plan.ProductCode, ("ProgramId", plan.Id),
            ("Version", plan.Version), ("Status", plan.Status), ("SlotId", plan.SlotId), ("ApprovedById", plan.ApprovedById),
            ("Reserved", plan.Reserved), ("Issued", plan.Issued), ("AdmissionVersion", plan.AdmissionVersion)), token);

    private Task SaveAsync(AccountRow account, CancellationToken token) =>
        store.WriteAsync(PointsSql.SaveAccount, Parameters(account.ProductCode, ("ProgramId", account.ProgramId),
            ("UserId", account.UserId), ("AccountId", account.Id), ("Version", account.Version),
            ("Available", account.Available), ("Frozen", account.Frozen), ("Pending", account.Pending), ("SequenceNo", account.SequenceNo),
            ("IsBlocked", account.IsBlocked)), token);

    internal Task<Result<Receipt>> OpenAsync(Access access, OpenProgram input, CancellationToken token) =>
        AtomicAsync<Receipt>(access.StillAdmitted, async ct =>
        {
            if (input.RequestId == Guid.Empty || !PointsRules.TryAmount(input.BudgetLimit, out var limit)
                || input.ValidDays is < 1 or > 3650)
                return Invalid();
            var prior = await store.OneAsync<ProgramRow>(PointsSql.ProgramByKey,
                Parameters(access.Product, ("RequestId", input.RequestId)), ct).ConfigureAwait(false);
            if (prior is not null)
                return prior.CreatedById == access.Actor && prior.BudgetLimit == limit && prior.ValidDays == input.ValidDays
                    ? Done(prior.Id, "Draft") : Conflict<Receipt>();
            var id = ids.NewId();
            await store.InsertAsync(new ProgramRow(id, access.TenantId, access.Product, id, input.RequestId,
                access.Actor, null, limit, 0, 0, input.ValidDays, "Draft", access.Version, 1, clock.UtcNow), ct).ConfigureAwait(false);
            return Done(id, "Draft");
        }, token);

    internal async Task<Result<Receipt>> ChangeAsync(Access access, Guid program, int version, string next, CancellationToken token)
    {
        if (next == "Archived" && (!access.StillAdmitted()
            || !await CanArchiveReferralAppealsAsync(access, program, token).ConfigureAwait(false)))
            return Conflict<Receipt>();
        if (next is "Clearing" or "Archived"
            && await PrepareSettlementAsync(access, program, version, next, token).ConfigureAwait(false) is { } failure)
            return failure;
        return await AtomicAsync(access.StillAdmitted, ct => TransitionAsync(access, program, version, next, ct), token)
            .ConfigureAwait(false);
    }

    /// <summary>先核清旧计划，再在积分本地事务中切换。计划版本不符时，已封闭的版本不再接单，恢复启用将产生更高版本。</summary>
    internal async Task<Result<Receipt>> SwitchAsync(Access access, Guid program, ProgramSwitch input, CancellationToken token)
    {
        if (program == input.PreviousId || input.PreviousId == Guid.Empty)
            return Invalid();
        if (await PrepareSettlementAsync(access, input.PreviousId, input.PreviousVersion, "Clearing", token)
            .ConfigureAwait(false) is { } failure)
            return failure;
        return await AtomicAsync<Receipt>(access.StillAdmitted, async ct =>
        {
            var previous = await TransitionAsync(access, input.PreviousId, input.PreviousVersion, "Clearing", ct).ConfigureAwait(false);
            if (!previous.IsSuccess)
                return previous;
            return await TransitionAsync(access, program, input.Version, "Active", ct).ConfigureAwait(false);
        }, token).ConfigureAwait(false);
    }

    // 不在积分事务中调用增长模块。禁止客户端提交超前版本来封闭仍在发放的计划。
    private async Task<Result<Receipt>?> PrepareSettlementAsync(Access access, Guid program, int version, string next,
        CancellationToken token)
    {
        if (!growthWriters.Any() && !settlements.Any())
            return null;
        var plan = await ProgramAsync(access, program, token).ConfigureAwait(false);
        if (plan is null)
            return Missing<Receipt>();
        if (plan.Version != version || plan.AdmissionVersion > access.Version || !PointsRules.Allows(plan, access.Actor, next)
            || !access.StillAdmitted())
            return Conflict<Receipt>();
        if (settlements.SingleOrDefault() is not { } guard
            || !await guard.TrySealAsync(access.Product, program, version, token).ConfigureAwait(false))
            return Result<Receipt>.Failure(new("points.growth.unsettled", "Growth settlement is incomplete.", ErrorType.Conflict));
        return null;
    }

    private async Task<Result<Receipt>> TransitionAsync(Access access, Guid program, int version, string next, CancellationToken ct)
    {
        var plan = await ProgramAsync(access, program, ct).ConfigureAwait(false);
        if (plan is null)
            return Missing<Receipt>();
        if (next == "Active" && plan.CreatedById == access.Actor)
            return Denied();
        // 开通版本升级后旧计划只能先暂停再独立复核，不能借旧版本恢复发放。
        if (plan.Version != version || plan.AdmissionVersion > access.Version || !PointsRules.Allows(plan, access.Actor, next))
            return Conflict<Receipt>();
        if (next is "Clearing" or "Archived")
        {
            var key = Parameters(access.Product, ("ProgramId", program));
            // 原预占可能已分次全额核销，仍须等待宽限结束并保存最终原单回执。
            if (plan.Reserved != 0 || await store.OneAsync<long>(ReferralBudgetSql.Unsettled, key, ct).ConfigureAwait(false) != 0
                || await store.OneAsync<long>(PointsSql.Outstanding, key, ct).ConfigureAwait(false) != 0
                || await store.OneAsync<long>(PointsSql.PendingRequests, key, ct).ConfigureAwait(false) != 0)
                return Conflict<Receipt>();
        }
        // 唯一槽位保证即使两个草稿同时获批，同一产品也只能存在一个当前计划。
        await SaveAsync(plan with
        {
            Status = next,
            SlotId = next is "Active" or "Paused" ? access.TenantId : plan.Id,
            AdmissionVersion = next == "Active" ? access.Version : plan.AdmissionVersion,
            ApprovedById = next == "Active" ? access.Actor : plan.ApprovedById
        }, ct).ConfigureAwait(false);
        return Done(program, next);
    }

    internal async Task<Result<ProgramSummary[]>> ProgramsAsync(Access access, CancellationToken token)
    {
        var rows = await store.ListAsync<ProgramRow>(store.UsesFetch ? PointsSql.ProgramsSqlServer : PointsSql.ProgramsMySql,
            Parameters(access.Product), token).ConfigureAwait(false);
        return Result<ProgramSummary[]>.Success(rows.Select(x => new ProgramSummary(x.Id, x.ProductCode, x.Status,
            Number(x.BudgetLimit), Number(x.Reserved), Number(x.Issued), x.ValidDays, x.Version, x.CreatedById)).ToArray());
    }

    internal async Task<Result<ReviewItem[]>> ReviewsAsync(Access access, Guid program, CancellationToken token)
    {
        var rows = await store.ListAsync<RequestRow>(store.UsesFetch ? PointsSql.RequestsSqlServer : PointsSql.RequestsMySql,
            Parameters(access.Product, ("ProgramId", program)), token).ConfigureAwait(false);
        return Result<ReviewItem[]>.Success(rows.Select(x => new ReviewItem(x.Id, x.RequestId, x.UserId, x.OperationKind,
            x.OriginalId, Number(x.Amount), x.Reason, x.CreatedById)).ToArray());
    }
}
