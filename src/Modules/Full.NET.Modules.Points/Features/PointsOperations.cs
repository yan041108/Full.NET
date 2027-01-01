using Full.NET.Abstractions.Results;
using Full.NET.Modules.Points.Contracts;
using Full.NET.Modules.Points.Domain;
using Full.NET.Modules.Points.Persistence;
using static Full.NET.Modules.Points.Persistence.PointsStore;

namespace Full.NET.Modules.Points.Features;

internal sealed partial class PointsService
{
    internal Task<Result<Receipt>> GrantAsync(Access access, Guid program, SubmitGrant input, CancellationToken token) =>
        PointsRules.TryAmount(input.Amount, out var amount)
            ? SubmitAsync(access, program, input.RequestId, input.UserId, amount, input.Reason, "Grant", null, token)
            : Task.FromResult(Invalid());

    internal Task<Result<Receipt>> AdjustAsync(Access access, Guid program, SubmitAdjustment input, CancellationToken token) =>
        SubmitAsync(access, program, input.RequestId, input.UserId, 0, input.Reason,
            input.OriginalId.HasValue ? "Reverse" : "Repair", input.OriginalId, token);

    /// <summary>不接受外部传入的操作类型。增长任务申请固定为原用户，须由独立复核人确认。</summary>
    internal static bool IsGrowth(string kind) => kind is "Checkin" or "Login" or "Workflow" or "Learning" or "Activation" or "Contribution";
    private static bool IsGrant(string kind) => kind is "Grant" or "Referral" or "ReferralAppeal" || IsGrowth(kind);

    internal static string GrowthReason(GrowthReward reward) =>
        FormattableString.Invariant($"{reward.TaskCode}/{reward.ActivityDate}/{reward.RewardId:D}");

    internal Task<Result<Receipt>> AcceptGrowthAsync(VerifiedGrowthReward verified, Func<bool> admitted, CancellationToken token)
    {
        var reward = verified.Original;
        var campaign = verified.Campaign;
        var daily = reward.TaskCode is "Login" or "Workflow" or "Learning";
        if (daily != (campaign is not null) || campaign?.CampaignId == Guid.Empty || campaign is { BudgetLimit: < 0 })
            return Task.FromResult(Invalid());
        // 仅处理来源已核实的存量请求。撤权后只可回写无奖结论，不能触碰预算或钱包。
        var allowed = admitted();
        return SubmitAsync(new(reward.TenantId, reward.ProductCode, reward.AdmissionVersion, reward.UserId,
                () => admitted() == allowed), reward.ProgramId, reward.RewardId, reward.UserId, reward.Amount,
            GrowthReason(reward), reward.TaskCode, null, token,
            unavailable: !allowed, activityDate: daily ? reward.ActivityDate : null, campaign: campaign);
    }

    private Task PublishGrowthAsync(RequestRow item, string status, CancellationToken token) =>
        growthWriters.Single().PublishAsync(item, status, token);

    /// <summary>预占、待生效流水、不可变申请同事务提交。重试先核对原申请，不再次消耗预算。</summary>
    private Task<Result<Receipt>> SubmitAsync(Access access, Guid program, Guid key, Guid user, long amount,
        string reason, string kind, Guid? original, CancellationToken token, bool unavailable = false,
        int? activityDate = null, CampaignApproval? campaign = null) =>
        AtomicAsync<Receipt>(access.StillAdmitted, async ct =>
        {
            if (key == Guid.Empty || user == Guid.Empty || original == Guid.Empty || string.IsNullOrWhiteSpace(reason)
                || reason.Length > 160 || reason.Any(char.IsControl))
                return Invalid();
            var existing = await store.OneAsync<RequestRow>(PointsSql.RequestByKey,
                Parameters(access.Product, ("ProgramId", program), ("RequestId", key)), ct).ConfigureAwait(false);
            if (existing is not null)
                return existing.UserId == user && existing.CreatedById == access.Actor && existing.OperationKind == kind
                    && existing.OriginalId == original && existing.Reason == reason
                    && (!IsGrant(kind) || existing.Amount == amount)
                    ? Done(existing.Id, existing.Status) : Conflict<Receipt>();

            var plan = await ProgramAsync(access, program, ct).ConfigureAwait(false);
            if (plan is null)
                return Missing<Receipt>();
            // 签到固定留出基础 3 分，连续奖励另算。日常任务共用剩余 9 分，原计划的待审和已发也占用名额。
            // 与预占共用计划版本条件写，并发读取相同余额时只有一笔能提交，另一笔重试重新核算。
            var overLimit = activityDate.HasValue && await store.OneAsync<long>(PointsSql.DailyTasks,
                Parameters(access.Product, ("UserId", user), ("ActivityDate", activityDate.Value)), ct).ConfigureAwait(false) > 9 - amount;
            // 活动额度是计划总预算内的独立上限。用同一个计划版本条件写串行裁决，不把试算视为预占。
            if (campaign is not null && !overLimit && !unavailable)
            {
                var used = await store.ReadAsync(access.Product, program, campaign, ct).ConfigureAwait(false);
                if (used.Conflicts != 0 || used.Issued < 0 || used.Reserved < 0)
                    return Conflict<Receipt>();
                overLimit = used.Issued > campaign.BudgetLimit || used.Reserved > campaign.BudgetLimit - used.Issued
                    || amount > campaign.BudgetLimit - used.Issued - used.Reserved;
            }
            // 已有增长任务是持久事实，计划暂停或预算耗尽时明确终止本次申请，重放不得改为发放。
            if (IsGrowth(kind) && (unavailable || overLimit || plan.AdmissionVersion != access.Version || !PointsRules.CanReserve(plan, amount)))
            {
                var outcome = !unavailable && plan.Status == "Active" && plan.AdmissionVersion == access.Version
                    ? "NoBudget" : "Unavailable";
                var rejected = new RequestRow(ids.NewId(), access.TenantId, access.Product, program, user, key, kind,
                    null, amount, reason, access.Actor, null, outcome, access.Version, clock.UtcNow, clock.UtcNow);
                await store.InsertAsync(rejected, ct, activityDate, campaign).ConfigureAwait(false);
                await PublishGrowthAsync(rejected, outcome, ct).ConfigureAwait(false);
                return Done(rejected.Id, outcome);
            }
            if (plan.AdmissionVersion != access.Version || plan.Status is "Draft" or "Archived")
                return Conflict<Receipt>();
            var requestId = ids.NewId();
            var account = await AccountAsync(access, program, user, ct).ConfigureAwait(false);
            if (IsGrant(kind))
            {
                if (account?.IsBlocked == 1 || !PointsRules.CanReserve(plan, amount))
                    return Conflict<Receipt>();
                plan = plan with { Reserved = checked(plan.Reserved + amount) };
            }
            else if (kind == "Reverse")
            {
                var batch = await BatchAsync(access, program, user, original!.Value, ct).ConfigureAwait(false);
                if (batch is null || account?.IsBlocked != 0)
                    return Conflict<Receipt>();
                amount = (await ReversalBasisAsync(batch, requestId, ct).ConfigureAwait(false)).Amount;
                if (amount <= 0)
                    return Conflict<Receipt>();
            }
            else if (account?.IsBlocked != 1)
                return Conflict<Receipt>();

            await SaveAsync(plan, ct).ConfigureAwait(false);
            var request = new RequestRow(requestId, access.TenantId, access.Product, program, user, key, kind,
                original, amount, reason, access.Actor, null, "Pending", access.Version, clock.UtcNow, null);
            await store.InsertAsync(request, ct, activityDate, campaign).ConfigureAwait(false);
            if (IsGrant(kind))
            {
                if (account is null)
                {
                    account = new AccountRow(ids.NewId(), access.TenantId, access.Product, program, user, 0, 0, 0, 0, 1);
                    await store.InsertAsync(account, ct).ConfigureAwait(false);
                }
                await PostAsync(account, request.Id, access.Actor, "Reserve", 0, amount, ct).ConfigureAwait(false);
            }
            if (IsGrowth(kind))
                await PublishGrowthAsync(request, "Pending", ct).ConfigureAwait(false);
            return Done(request.Id, "Pending");
        }, token);

    private Task<BatchRow?> BatchAsync(Access access, Guid program, Guid user, Guid grant, CancellationToken token) =>
        store.OneAsync<BatchRow>(PointsSql.Batch, Parameters(access.Product,
            ("ProgramId", program), ("UserId", user), ("GrantId", grant)), token);

    private Task CloseAsync(BatchRow row, CancellationToken token) =>
        store.WriteAsync(PointsSql.CloseBatch, Parameters(row.ProductCode, ("ProgramId", row.ProgramId),
            ("UserId", row.UserId), ("Id", row.Id), ("Remaining", row.Remaining)), token);

    /// <summary>复核人只能确认看到的原申请，不能替换受益人、类型、分值或原单。</summary>
    internal async Task<Result<Receipt>> ReviewAsync(Access access, Guid program, Guid id, ReviewRequest input,
        bool adjustment, CancellationToken token)
    {
        // 身份合并和凭证到期会暂停待审奖励。跨模块核验在本地事务外完成，事务内再次核对同一业务键。
        Guid? verified = null;
        if (input.Approve && !adjustment)
        {
            var original = await store.OneAsync<RequestRow>(PointsSql.RequestById,
                Parameters(access.Product, ("ProgramId", program), ("Id", id)), token).ConfigureAwait(false);
            if (original is { OperationKind: "Activation", Status: "Pending" }
                && original.UserId == input.UserId && original.RequestId == input.RequestId
                && activationApprovals.SingleOrDefault() is { } guard
                && await guard.CanApproveAsync(access.Product, program, original.RequestId, original.UserId, token).ConfigureAwait(false))
                verified = original.RequestId;
        }
        return await AtomicAsync<Receipt>(access.StillAdmitted, async ct =>
        {
            var item = await store.OneAsync<RequestRow>(PointsSql.RequestById,
                Parameters(access.Product, ("ProgramId", program), ("Id", id)), ct).ConfigureAwait(false);
            if (item is null)
                return Missing<Receipt>();
            // 有在途增长任务时不能提前卸载回执路由。禁止单独审批而让申请方永远停留在待审。
            if (IsGrowth(item.OperationKind) && !growthWriters.Any())
                return Conflict<Receipt>();
            if (item.CreatedById == access.Actor || item.UserId == access.Actor || adjustment == IsGrant(item.OperationKind))
                return Denied();
            if (item.RequestId != input.RequestId || item.UserId != input.UserId || Number(item.Amount) != input.Amount
                || item.OriginalId != input.OriginalId)
                return Conflict<Receipt>();
            var status = input.Approve ? "Approved" : "Rejected";
            if (item.Status != "Pending")
                return item.Status == status && item.ApprovedById == access.Actor ? Done(id, status) : Conflict<Receipt>();
            if (input.Approve && item.OperationKind == "Activation" && verified != item.RequestId)
                return Conflict<Receipt>();
            var plan = await ProgramAsync(access, program, ct).ConfigureAwait(false);
            var account = await AccountAsync(access, program, item.UserId, ct).ConfigureAwait(false);
            if (plan is null || account is null || plan.Status is "Draft" or "Archived"
                || (input.Approve && (item.AdmissionVersion > access.Version || plan.AdmissionVersion != access.Version)))
                return Conflict<Receipt>();
            var now = clock.UtcNow;
            if (!adjustment)
            {
                if (plan.Reserved < item.Amount || account.Pending < item.Amount || account.IsBlocked != 0)
                    return Conflict<Receipt>();
                plan = plan with
                {
                    Reserved = plan.Reserved - item.Amount,
                    Issued = checked(plan.Issued + (input.Approve ? item.Amount : 0))
                };
            }
            await SaveAsync(plan, ct).ConfigureAwait(false);
            await store.WriteAsync(PointsSql.Review, Parameters(access.Product,
                ("ProgramId", program), ("UserId", item.UserId), ("Id", id), ("Status", status),
                ("ApprovedById", access.Actor), ("DecisionAtUtc", now)), ct).ConfigureAwait(false);

            if (!adjustment)
            {
                account = await PostAsync(account, id, access.Actor, input.Approve ? "Grant" : "Reject",
                    input.Approve ? item.Amount : 0, -item.Amount, ct).ConfigureAwait(false);
                if (input.Approve)
                    await IssueAsync(account, new BatchRow(ids.NewId(), access.TenantId, access.Product, program,
                        item.UserId, id, item.Amount, now.AddDays(plan.ValidDays)), access.Actor, ct).ConfigureAwait(false);
            }
            else if (input.Approve && item.OperationKind == "Reverse" && item.OriginalId is Guid original)
            {
                var batch = await BatchAsync(access, program, item.UserId, original, ct).ConfigureAwait(false);
                if (batch is null || account.IsBlocked != 0)
                    return Conflict<Receipt>();
                var basis = await ReversalBasisAsync(batch, id, ct).ConfigureAwait(false);
                if (basis.Amount <= 0 || basis.Amount != item.Amount)
                    return Conflict<Receipt>();
                await ReverseAsync(account, batch, basis.Parts, id, access.Actor, ct).ConfigureAwait(false);
            }
            else if (input.Approve)
            {
                var check = await ReplayAsync(account, plan, ct).ConfigureAwait(false);
                if (account.IsBlocked != 1 || !check.Result.CanRepair)
                    return Conflict<Receipt>();
                // 已验证流水与批次一致时才重建损坏快照。零变动更正行记录复核，不重复改变重放总额。
                await PostAsync(account with { Available = check.Replay.Available, Frozen = check.Replay.Frozen, Pending = check.Replay.Pending,
                    SequenceNo = check.Replay.Sequence, IsBlocked = 0 }, id, access.Actor, "Repair", 0, 0, ct).ConfigureAwait(false);
            }
            if (IsGrowth(item.OperationKind))
                await PublishGrowthAsync(item, status, ct).ConfigureAwait(false);
            return Done(id, status);
        }, token).ConfigureAwait(false);
    }

    private async Task<AccountRow> PostAsync(AccountRow account, Guid action, Guid? actor, string kind,
        long available, long pending, CancellationToken token, long frozen = 0, long expired = 0, Recovery? recovery = null)
    {
        var next = account with { Frozen = checked(account.Frozen + frozen), Available = checked(account.Available + available),
            Pending = checked(account.Pending + pending), SequenceNo = checked(account.SequenceNo + 1) };
        if (next.Available < 0 || next.Pending < 0 || next.Frozen < 0 || expired < 0)
            throw new PointsConcurrencyException();
        await SaveAsync(next, token).ConfigureAwait(false);
        var ledgerId = ids.NewId();
        await store.InsertAsync(new LedgerRow(ledgerId, account.TenantId, account.ProductCode, account.ProgramId,
            account.UserId, account.Id, next.SequenceNo, action, actor, kind, available, pending, clock.UtcNow, frozen, expired), token).ConfigureAwait(false);
        if (recovery is not null)
            await AppendRecoveryAsync(account, ledgerId, recovery, token).ConfigureAwait(false);
        return next with { Version = checked(next.Version + 1) };
    }
}
