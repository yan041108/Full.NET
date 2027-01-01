using Full.NET.Abstractions.Messaging;
using Full.NET.Abstractions.Results;
using Full.NET.Abstractions.Tenancy;
using Full.NET.Data.Abstractions;
using Full.NET.Messaging.Abstractions;
using Full.NET.Modules.Identity.Contracts;
using Full.NET.Modules.Points.Contracts;
using Full.NET.Modules.Points.Domain;
using Full.NET.Modules.Points.Persistence;
using Full.NET.Modules.Tenancy.Contracts;
using Microsoft.Extensions.Logging;
using static Full.NET.Modules.Points.Persistence.PointsStore;

namespace Full.NET.Modules.Points.Features;

internal sealed record ReferralAppealFundInput(string BudgetLimit);
internal sealed record ReferralAppealFundDetail(Guid ProgramId, Guid CampaignId, string BudgetLimit,
    string Issued, string PendingCount, bool Balanced);

internal sealed class ReferralAppealReader(PointsStore store, ICurrentTenant tenant) : IReferralAppealReader
{
    internal static Dictionary<string, object?> PaymentKey(ReferralCommitment item, Guid appealId) =>
        Parameters(item.ProductCode, ("Id", appealId), ("BindingId", item.Id),
            ("ProgramId", item.ProgramId), ("CampaignId", item.CampaignId));

    public async Task<ReferralAppealPayment?> ReadPaymentAsync(ReferralCommitment commitment, Guid appealId, CancellationToken token)
    {
        if (tenant.Id != commitment.TenantId)
            return null;
        var row = await store.OneAsync<ReferralAppealPaymentRow>(ReferralAppealSql.Payment,
            PaymentKey(commitment, appealId), token).ConfigureAwait(false);
        return row is null ? null : new(row.Status, row.Status == "Paid" ? row.InviterPoints : 0,
            row.Status == "Paid" ? row.RecipientPoints : 0, row.PaidAtUtc);
    }
}

internal sealed partial class PointsService
{
    private static Dictionary<string, object?> FundKey(string product, Guid program, Guid campaign) =>
        Parameters(product, ("ProgramId", program), ("CampaignId", campaign));

    private Task<ReferralAppealFundRow?> FindAppealFundAsync(string product, Guid program, Guid campaign, CancellationToken token) =>
        store.OneAsync<ReferralAppealFundRow>(ReferralAppealSql.Fund, FundKey(product, program, campaign), token);

    internal async Task<Result<ReferralAppealFundDetail>> AppealFundAsync(Access access, Guid program, Guid campaign, CancellationToken token)
    {
        var key = FundKey(access.Product, program, campaign);
        if (!access.StillAdmitted() || program == Guid.Empty || campaign == Guid.Empty
            || await store.OneAsync<long>(ReferralAppealSql.BaseCampaign, key, token).ConfigureAwait(false) == 0)
            return Missing<ReferralAppealFundDetail>();
        var pending = await store.OneAsync<long>(ReferralAppealSql.Backlog, key, token).ConfigureAwait(false);
        var fund = await FindAppealFundAsync(access.Product, program, campaign, token).ConfigureAwait(false);
        var issued = await store.OneAsync<long>(ReferralAppealSql.FundIssued, key, token).ConfigureAwait(false);
        var ledger = await store.OneAsync<long>(ReferralAppealSql.LedgerIssued, key, token).ConfigureAwait(false);
        return access.StillAdmitted() ? Result<ReferralAppealFundDetail>.Success(new(program, campaign,
            Number(fund?.BudgetLimit ?? 0), Number(fund?.Issued ?? 0), Number(pending), issued == ledger && issued == (fund?.Issued ?? 0)))
            : Missing<ReferralAppealFundDetail>();
    }

    /// <summary>专户限额只能提高。用原计划版本与核销串行，普通预算不参与专户入账。</summary>
    internal async Task<Result<ReferralAppealFundDetail>> IncreaseAppealFundAsync(Access access, Guid program, Guid campaign,
        ReferralAppealFundInput input, CancellationToken token)
    {
        if (!PointsRules.TryAmount(input.BudgetLimit, out var limit) || program == Guid.Empty || campaign == Guid.Empty)
            return Result<ReferralAppealFundDetail>.Failure(new("points.referral_appeal_fund.invalid", "Invalid appeal budget.", ErrorType.Validation));
        var result = await AtomicAsync<bool>(access.StillAdmitted, async ct =>
        {
            if (await ProgramAsync(access, program, ct).ConfigureAwait(false) is not { } plan
                || plan.TenantId != access.TenantId || plan.Status is not ("Active" or "Paused" or "Clearing")
                || plan.AdmissionVersion > access.Version)
                return Conflict<bool>();
            var key = FundKey(access.Product, program, campaign);
            if (await store.OneAsync<long>(ReferralAppealSql.BaseCampaign, key, ct).ConfigureAwait(false) == 0)
                return Missing<bool>();
            var existing = await FindAppealFundAsync(access.Product, program, campaign, ct).ConfigureAwait(false);
            if (existing is not null && existing.BudgetLimit >= limit)
                return existing.BudgetLimit == limit ? Result<bool>.Success(true) : Conflict<bool>();

            await SaveAsync(plan, ct).ConfigureAwait(false);
            key.Add("BudgetLimit", limit);
            key.Add("ActorId", access.Actor);
            key.Add("Now", clock.UtcNow);
            if (existing is null)
                key.Add("Id", ids.NewId());
            else
                key.Add("PreviousLimit", existing.BudgetLimit);
            await store.WriteAsync(existing is null ? ReferralAppealSql.OpenFund : ReferralAppealSql.IncreaseFund, key, ct).ConfigureAwait(false);
            return Result<bool>.Success(true);
        }, token).ConfigureAwait(false);
        if (!result.IsSuccess)
            return Result<ReferralAppealFundDetail>.Failure(result.Error!);
        return await AppealFundAsync(access, program, campaign, token).ConfigureAwait(false);
    }

    private async Task<bool> CanArchiveReferralAppealsAsync(Access access, Guid program, CancellationToken token)
    {
        var cutoff = Parameters(access.Product, ("ProgramId", program), ("AppealCutoff", clock.UtcNow.AddDays(-14)));
        if (await store.OneAsync<long>(ReferralAppealSql.OpenWindows, cutoff, token).ConfigureAwait(false) != 0)
            return false;
        if (referralAppeals.SingleOrDefault() is not { } source)
            return true;
        Guid? after = null;
        while (true)
        {
            var cases = await source.ReadArchiveAppealsAsync(access.Product, program, after, token).ConfigureAwait(false);
            if (cases.Count == 0)
                return true;
            if (await store.OneAsync<long>(ReferralAppealSql.ClosedAppeals,
                Parameters(access.Product, ("ProgramId", program), ("AppealIds", cases.ToArray())), token).ConfigureAwait(false) != cases.Count)
                return false;
            if (cases.Count < 100)
                return true;
            after = cases[^1];
        }
    }

    internal Task<IReadOnlyList<Guid>> ReadyReferralAppealsAsync(string product, CancellationToken token) =>
        store.ListAsync<Guid>(store.UsesFetch ? ReferralAppealSql.ReadyFetch : ReferralAppealSql.ReadyLimit,
            Parameters(product, ("Now", clock.UtcNow)), token);

    internal async Task DeferReferralAppealAsync(string product, Guid id, CancellationToken token)
    {
        var now = clock.UtcNow;
        try
        {
            await store.WriteAsync(ReferralAppealSql.Defer, Parameters(product, ("Id", id), ("Now", now),
                ("RetryAfterUtc", now.AddMinutes(15))), token).ConfigureAwait(false);
        }
        catch (PointsConcurrencyException) { }
    }

    internal Task<Result<string>> PayReferralAppealAsync(ReferralAppealAward award, Func<bool> admitted, bool membersActive,
        CancellationToken token)
    {
        var item = award.Commitment;
        var changed = false;
        return AtomicAsync<string>(() => !changed || admitted(), async ct =>
        {
            var now = clock.UtcNow;
            if (!ValidCommitment(item) || award.AppealId == Guid.Empty || award.DecidedAtUtc < item.HoldUntilUtc
                || award.DecidedAtUtc > now || award.InviterEntitled < 0 || award.InviterEntitled > item.InviterPoints
                || award.RecipientEntitled < 0 || award.RecipientEntitled > item.RecipientPoints)
                return Conflict<string>();
            if (await store.OneAsync<string>(ReferralBudgetSql.Status, ReferralBudgetReader.Scope(item), ct).ConfigureAwait(false)
                is not ("Settled" or "Released") || await store.OneAsync<ReferralSettlementRow>(ReferralSettlementSql.Find,
                    Parameters(item.ProductCode, ("Id", item.Id)), ct).ConfigureAwait(false) is not { } original
                || award.DecidedAtUtc < original.SettledAtUtc || original.InviterIssued > award.InviterEntitled
                || original.RecipientIssued > award.RecipientEntitled)
                return Conflict<string>();

            var inviter = checked(award.InviterEntitled - (int)original.InviterIssued);
            var recipient = checked(award.RecipientEntitled - (int)original.RecipientIssued);
            var amount = inviter + recipient;
            var key = ReferralAppealReader.PaymentKey(item, award.AppealId);
            var prior = await store.OneAsync<ReferralAppealPaymentRow>(ReferralAppealSql.Payment, key, ct).ConfigureAwait(false);
            if (prior is not null)
            {
                if (prior.InviterEntitled != award.InviterEntitled || prior.RecipientEntitled != award.RecipientEntitled
                    || prior.InviterPoints != inviter || prior.RecipientPoints != recipient)
                    return Conflict<string>();
                if (prior.Status is "Paid" or "NoDifference")
                    return Result<string>.Success(prior.Status);
                if (prior.Status != "PendingBudget")
                    return Conflict<string>();
            }

            var access = new Access(item.TenantId, item.ProductCode, item.AdmissionVersion, item.RecipientId, admitted);
            if (!admitted() || await ProgramAsync(access, item.ProgramId, ct).ConfigureAwait(false) is not { } plan
                || plan.TenantId != item.TenantId || plan.Status is not ("Active" or "Paused" or "Clearing")
                || plan.AdmissionVersion < item.AdmissionVersion)
                return Conflict<string>();

            var fund = await FindAppealFundAsync(item.ProductCode, item.ProgramId, item.CampaignId, ct).ConfigureAwait(false);
            var funded = amount == 0 || fund is not null && fund.Issued >= 0
                && fund.BudgetLimit >= fund.Issued && fund.BudgetLimit - fund.Issued >= amount;
            if (!funded && prior is not null)
                return Result<string>.Success("PendingBudget");

            AccountRow? inviterAccount = null;
            AccountRow? recipientAccount = null;
            if (funded && amount > 0)
            {
                if (!membersActive)
                    return Conflict<string>();
                if (inviter > 0)
                    inviterAccount = await AccountAsync(access, plan.Id, item.InviterId, ct).ConfigureAwait(false);
                if (recipient > 0)
                    recipientAccount = await AccountAsync(access, plan.Id, item.RecipientId, ct).ConfigureAwait(false);
                if (inviterAccount is { IsBlocked: not 0 } || recipientAccount is { IsBlocked: not 0 })
                    return Conflict<string>();
            }

            changed = true;
            await SaveAsync(plan, ct).ConfigureAwait(false);
            if (prior is null)
            {
                key.Add("InviterEntitled", award.InviterEntitled);
                key.Add("RecipientEntitled", award.RecipientEntitled);
                key.Add("InviterPoints", inviter);
                key.Add("RecipientPoints", recipient);
                key.Add("DecidedAtUtc", award.DecidedAtUtc);
                await store.WriteAsync(ReferralAppealSql.Record, key, ct).ConfigureAwait(false);
            }
            if (!funded)
                return Result<string>.Success("PendingBudget");

            if (amount > 0)
            {
                var spend = FundKey(item.ProductCode, item.ProgramId, item.CampaignId);
                spend.Add("PreviousIssued", fund!.Issued);
                spend.Add("Amount", amount);
                await store.WriteAsync(ReferralAppealSql.Spend, spend, ct).ConfigureAwait(false);
            }
            if (inviter > 0)
                await IssueReferralGrantAsync(item, plan, inviterAccount, item.InviterId, inviter, now, ct,
                    "ReferralAppeal", award.AppealId).ConfigureAwait(false);
            if (recipient > 0)
                await IssueReferralGrantAsync(item, plan, recipientAccount, item.RecipientId, recipient, now, ct,
                    "ReferralAppeal", award.AppealId).ConfigureAwait(false);

            var status = amount > 0 ? "Paid" : "NoDifference";
            key.Add("Status", status);
            key.Add("PaidAtUtc", now);
            await store.WriteAsync(ReferralAppealSql.Paid, key, ct).ConfigureAwait(false);
            return Result<string>.Success(status);
        }, token);
    }
}

/// <summary>事件及专户补足后的扫描共用权威裁决和账本事务。</summary>
internal sealed partial class ReferralAppealProcessor(ICurrentTenant tenant, IProductAdmission products,
    ITenantMemberSelectionDirectory members, IReferralAppealSource source, IReferralBudgetReader budgets,
    PointsService points, ILogger<ReferralAppealProcessor> logger)
{
    internal async Task<bool> ProcessAsync(string product, Guid id, CancellationToken token)
    {
        if (await source.ReadApprovedAsync(product, id, token).ConfigureAwait(false) is not { } award
            || award.AppealId != id || award.Commitment.TenantId != tenant.Id || award.Commitment.ProductCode != product)
            return false;
        var item = award.Commitment;
        var original = await budgets.SettlementAsync(item, token).ConfigureAwait(false);
        if (original is null)
            return false;
        var needsInviter = award.InviterEntitled > original.InviterIssued;
        var needsRecipient = award.RecipientEntitled > original.RecipientIssued;
        bool Admitted() => products.MaintenanceScopes().Any(scope => scope.TenantId == item.TenantId && scope.ProductCode == product
            && scope.Version >= item.AdmissionVersion && (!needsInviter || scope.Users.Contains(item.InviterId))
            && (!needsRecipient || scope.Users.Contains(item.RecipientId)));
        var membersActive = Admitted()
            && (!needsInviter || await members.FindActiveTenantMemberAsync(item.InviterId, token).ConfigureAwait(false) is not null)
            && (!needsRecipient || await members.FindActiveTenantMemberAsync(item.RecipientId, token).ConfigureAwait(false) is not null);
        var result = await points.PayReferralAppealAsync(award, Admitted, membersActive, token).ConfigureAwait(false);
        if (result.Value == "PendingBudget")
            AwaitingBudget(logger);
        return result.IsSuccess;
    }

    internal async Task RetryFundedAsync(string product, CancellationToken token)
    {
        foreach (var id in await points.ReadyReferralAppealsAsync(product, token).ConfigureAwait(false))
        {
            try
            {
                if (await ProcessAsync(product, id, token).ConfigureAwait(false))
                    continue;
                Pending(logger);
            }
            catch (Exception ex) when (!token.IsCancellationRequested)
            {
                Failed(logger, ex.GetType().Name);
            }
            // 到账条件异常的原单稍后再试，让其他已获资金的工单继续推进。
            await points.DeferReferralAppealAsync(product, id, token).ConfigureAwait(false);
        }
    }

    [LoggerMessage(1, LogLevel.Warning, "推广申诉补差专户额度不足，已保留待补足记录。")]
    private static partial void AwaitingBudget(ILogger logger);
    [LoggerMessage(2, LogLevel.Warning, "推广申诉补差仍待处理，请核查权威裁决与成员状态。")]
    private static partial void Pending(ILogger logger);
    [LoggerMessage(3, LogLevel.Error, "推广申诉补差重试失败。错误类别 {ErrorType}")]
    private static partial void Failed(ILogger logger, string errorType);
}

internal sealed class ReferralAppealHandler(IIntegrationEventSerializer serializer, ICurrentTenant tenant,
    ReferralAppealProcessor processor) : IIntegrationEventHandler
{
    public string EventType => ReferralAppealApproved.Type;
    public int SchemaVersion => 1;
    public IntegrationEventIdempotencyStrategy IdempotencyStrategy => IntegrationEventIdempotencyStrategy.NaturallyIdempotent;

    public async Task HandleAsync(IntegrationEventContext context, ReadOnlyMemory<byte> payload, CancellationToken cancellationToken)
    {
        var message = serializer.Deserialize<ReferralAppealApproved>(payload);
        if (context.MessageType != EventType || context.SchemaVersion != SchemaVersion || context.MessageId == Guid.Empty
            || message.TenantId == Guid.Empty || message.TenantId != tenant.Id || message.TenantId != context.TenantId
            || message.AppealId == Guid.Empty || message.ProductCode is not { Length: > 0 and <= 48 }
            || !await processor.ProcessAsync(message.ProductCode, message.AppealId, cancellationToken).ConfigureAwait(false))
            throw new InvalidOperationException("points.referral_appeal.retry_required");
    }

    public Task HandleAsync(ReadOnlyMemory<byte> payload, CancellationToken cancellationToken) =>
        throw new InvalidOperationException("points.referral_appeal.context_required");
}
