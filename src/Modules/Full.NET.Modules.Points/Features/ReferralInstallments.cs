using System.Diagnostics.CodeAnalysis;
using Full.NET.Abstractions.Messaging;
using Full.NET.Abstractions.Results;
using Full.NET.Abstractions.Tenancy;
using Full.NET.Data.Abstractions;
using Full.NET.Messaging.Abstractions;
using Full.NET.Modules.Identity.Contracts;
using Full.NET.Modules.Points.Contracts;
using Full.NET.Modules.Points.Persistence;
using Full.NET.Modules.Tenancy.Contracts;
using static Full.NET.Modules.Points.Persistence.PointsStore;

namespace Full.NET.Modules.Points.Features;

internal sealed partial class PointsService
{
    private static bool ValidProgress(ReferralCommitment item, ReferralInstallmentTotals prior) =>
        prior.InviterIssued >= 0 && prior.InviterIssued <= item.InviterPoints
        && prior.RecipientIssued >= 0 && prior.RecipientIssued <= item.RecipientPoints;

    private async Task<ReferralInstallmentTotals> ReferralTotalsAsync(ReferralCommitment item, CancellationToken token) =>
        await store.OneAsync<ReferralInstallmentTotals>(ReferralInstallmentSql.Totals, ReferralBudgetReader.InstallmentKey(item), token)
            .ConfigureAwait(false) ?? throw new InvalidOperationException("points.referral_installment.totals_missing");

    private static bool ValidOriginalReserve([NotNullWhen(true)] ProgramRow? plan, ReferralCommitment item, long held) =>
        plan is not null && plan.TenantId == item.TenantId && plan.Status is "Active" or "Paused"
        && plan.AdmissionVersion >= item.AdmissionVersion && plan.Issued >= 0 && plan.Reserved >= held
        && plan.BudgetLimit >= plan.Issued && plan.BudgetLimit - plan.Issued >= plan.Reserved;

    private async Task<(AccountRow? Inviter, AccountRow? Recipient)> ReferralAccountsAsync(Access access, Guid program,
        ReferralCommitment item, long inviterDelta, long recipientDelta, CancellationToken token) =>
        (inviterDelta > 0 ? await AccountAsync(access, program, item.InviterId, token).ConfigureAwait(false) : null,
         recipientDelta > 0 ? await AccountAsync(access, program, item.RecipientId, token).ConfigureAwait(false) : null);

    /// <summary>按原计划和绑定核销一次正差额。提前发放保留未用预占，最终结算统一释放。</summary>
    internal Task<Result<string>> PayReferralInstallmentAsync(ReferralInstallment installment, Func<bool> admitted,
        bool membersActive, CancellationToken token)
    {
        var item = installment.Commitment;
        var changed = false;
        return AtomicAsync<string>(() => !changed || admitted(), async ct =>
        {
            var now = clock.UtcNow;
            if (!ValidCommitment(item) || installment.CheckpointId == Guid.Empty || installment.VerifiedAtUtc >= item.HoldUntilUtc
                || installment.VerifiedAtUtc > now || installment.InviterTarget <= 0 || installment.InviterTarget > item.InviterPoints
                || installment.RecipientTarget <= 0 || installment.RecipientTarget > item.RecipientPoints)
                return Conflict<string>();

            // 先取得计划版本，再读取分次核销累计。并发写入改变计划版本时必须重新核对原件。
            var access = new Access(item.TenantId, item.ProductCode, item.AdmissionVersion, item.RecipientId, admitted);
            var plan = await ProgramAsync(access, item.ProgramId, ct).ConfigureAwait(false);
            var status = await store.OneAsync<string>(ReferralBudgetSql.Status, ReferralBudgetReader.Scope(item), ct).ConfigureAwait(false);
            if (status is "Settled" or "Released" or "Unavailable" or "NoQuota" or "NoBudget")
                return Result<string>.Success(status);
            if (status != "Reserved")
                return Conflict<string>();
            var key = ReferralBudgetReader.InstallmentKey(item);
            key.Add("Id", installment.CheckpointId);
            if (await store.OneAsync<ReferralInstallmentRow>(ReferralInstallmentSql.Read, key, ct).ConfigureAwait(false) is { } receipt)
                return receipt.InviterTarget == installment.InviterTarget && receipt.RecipientTarget == installment.RecipientTarget
                    && receipt.VerifiedAtUtc == installment.VerifiedAtUtc ? Result<string>.Success("Paid") : Conflict<string>();

            if (installment.ReviewStatus == "Rejected")
                return Result<string>.Success("Blocked");
            if (installment.ReviewStatus is not ("Open" or "Automatic" or "Approved") || !admitted())
                return Conflict<string>();

            var prior = await ReferralTotalsAsync(item, ct).ConfigureAwait(false);
            if (!ValidProgress(item, prior))
                return Conflict<string>();
            var inviterDelta = Math.Max(0, installment.InviterTarget - prior.InviterIssued);
            var recipientDelta = Math.Max(0, installment.RecipientTarget - prior.RecipientIssued);
            var delta = inviterDelta + recipientDelta;
            if (delta == 0)
                return Result<string>.Success("AlreadyCovered");
            if (!membersActive)
                return Conflict<string>();
            var held = item.InviterPoints + item.RecipientPoints - prior.InviterIssued - prior.RecipientIssued;
            if (!ValidOriginalReserve(plan, item, held))
                return Conflict<string>();
            var accounts = await ReferralAccountsAsync(access, item.ProgramId, item, inviterDelta, recipientDelta, ct).ConfigureAwait(false);
            if (accounts.Inviter is { IsBlocked: not 0 } || accounts.Recipient is { IsBlocked: not 0 })
                return Conflict<string>();

            changed = true;
            await SaveAsync(plan with { Reserved = plan.Reserved - delta, Issued = checked(plan.Issued + delta) }, ct).ConfigureAwait(false);
            Guid? inviterGrant = inviterDelta == 0 ? null
                : await IssueReferralGrantAsync(item, plan, accounts.Inviter, item.InviterId, inviterDelta, now, ct).ConfigureAwait(false);
            Guid? recipientGrant = recipientDelta == 0 ? null
                : await IssueReferralGrantAsync(item, plan, accounts.Recipient, item.RecipientId, recipientDelta, now, ct).ConfigureAwait(false);
            key.Add("InviterTarget", installment.InviterTarget);
            key.Add("RecipientTarget", installment.RecipientTarget);
            key.Add("InviterPaid", inviterDelta);
            key.Add("RecipientPaid", recipientDelta);
            key.Add("InviterGrantId", inviterGrant);
            key.Add("RecipientGrantId", recipientGrant);
            key.Add("VerifiedAtUtc", installment.VerifiedAtUtc);
            key.Add("PaidAtUtc", now);
            await store.WriteAsync(ReferralInstallmentSql.Insert, key, ct).ConfigureAwait(false);
            return Result<string>.Success("Paid");
        }, token);
    }
}

/// <summary>发放前重读累计候选原件与复核状态。暂缓单可由最终结算按最新证据接续。</summary>
internal sealed class ReferralInstallmentHandler(IIntegrationEventSerializer serializer, ICurrentTenant tenant,
    IReferralInstallmentSource source, ReferralPaymentAdmission admission, PointsService points) : IIntegrationEventHandler
{
    public string EventType => ReferralInstallmentRequested.Type;
    public int SchemaVersion => 1;
    public IntegrationEventIdempotencyStrategy IdempotencyStrategy => IntegrationEventIdempotencyStrategy.NaturallyIdempotent;

    public async Task HandleAsync(IntegrationEventContext context, ReadOnlyMemory<byte> payload, CancellationToken cancellationToken)
    {
        var message = serializer.Deserialize<ReferralInstallmentRequested>(payload);
        if (context.MessageType != EventType || context.SchemaVersion != SchemaVersion || context.MessageId == Guid.Empty
            || message.TenantId == Guid.Empty || message.TenantId != tenant.Id || message.TenantId != context.TenantId
            || message.BindingId == Guid.Empty || message.CheckpointId == Guid.Empty || message.ProductCode is not { Length: > 0 and <= 48 }
            || await source.ReadInstallmentAsync(message.ProductCode, message.BindingId, message.CheckpointId, cancellationToken)
                .ConfigureAwait(false) is not { } award || award.CheckpointId != message.CheckpointId
            || award.Commitment.Id != message.BindingId || award.Commitment.TenantId != message.TenantId
            || award.Commitment.ProductCode != message.ProductCode)
            throw new InvalidOperationException("points.referral_installment.invalid_source");

        var access = await admission.CheckAsync(award.Commitment, award.InviterTarget, award.RecipientTarget, cancellationToken).ConfigureAwait(false);
        if (!(await points.PayReferralInstallmentAsync(award, access.StillAdmitted, access.MembersActive, cancellationToken)
            .ConfigureAwait(false)).IsSuccess)
            throw new InvalidOperationException("points.referral_installment.retry_required");
    }

    public Task HandleAsync(ReadOnlyMemory<byte> payload, CancellationToken cancellationToken) =>
        throw new InvalidOperationException("points.referral_installment.context_required");
}

internal sealed class ReferralPaymentAdmission(IProductAdmission products, ITenantMemberSelectionDirectory members, IReferralBudgetReader budgets)
{
    internal async Task<(Func<bool> StillAdmitted, bool MembersActive)> CheckAsync(ReferralCommitment item,
        long inviterTarget, long recipientTarget, CancellationToken token)
    {
        var prior = await budgets.InstallmentsAsync(item, token).ConfigureAwait(false);
        var inviterNeedsPayment = inviterTarget > (prior?.InviterIssued ?? 0);
        var recipientNeedsPayment = recipientTarget > (prior?.RecipientIssued ?? 0);
        bool StillAdmitted() => products.MaintenanceScopes().Any(scope => scope.TenantId == item.TenantId
            && scope.ProductCode == item.ProductCode && scope.Version >= item.AdmissionVersion
            && (!inviterNeedsPayment || scope.Users.Contains(item.InviterId)) && (!recipientNeedsPayment || scope.Users.Contains(item.RecipientId)));
        var active = StillAdmitted()
            && (!inviterNeedsPayment || await members.FindActiveTenantMemberAsync(item.InviterId, token).ConfigureAwait(false) is not null)
            && (!recipientNeedsPayment || await members.FindActiveTenantMemberAsync(item.RecipientId, token).ConfigureAwait(false) is not null);
        return (StillAdmitted, active);
    }
}
