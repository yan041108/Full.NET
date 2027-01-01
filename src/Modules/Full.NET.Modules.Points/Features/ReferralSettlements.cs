using Full.NET.Abstractions.Messaging;
using Full.NET.Abstractions.Results;
using Full.NET.Abstractions.Tenancy;
using Full.NET.Data.Abstractions;
using Full.NET.Messaging.Abstractions;
using Full.NET.Modules.Points.Contracts;
using Full.NET.Modules.Points.Persistence;
using static Full.NET.Modules.Points.Persistence.PointsStore;

namespace Full.NET.Modules.Points.Features;

internal sealed partial class PointsService
{
    /// <summary>最终核验只补发剩余正差额，并在同一事务释放未用预占和保存原单回执。</summary>
    internal Task<Result<string>> SettleReferralAsync(ReferralSettlement settlement, Func<bool> admitted,
        bool membersActive, CancellationToken token)
    {
        var item = settlement.Commitment;
        var changed = false;
        return AtomicAsync<string>(() => !changed || admitted(), async ct =>
        {
            var now = clock.UtcNow;
            if (!ValidCommitment(item) || settlement.VerifiedAtUtc < item.HoldUntilUtc || settlement.VerifiedAtUtc > now
                || !ValidReferralAwards(settlement))
                return Conflict<string>();

            // 先取得计划版本，再读取分次核销累计。并发写入改变计划版本时必须重新核对原件。
            var access = new Access(item.TenantId, item.ProductCode, item.AdmissionVersion, item.RecipientId, admitted);
            var plan = await ProgramAsync(access, item.ProgramId, ct).ConfigureAwait(false);
            var status = await store.OneAsync<string>(ReferralBudgetSql.Status, ReferralBudgetReader.Scope(item), ct).ConfigureAwait(false);
            if (status is "Unavailable" or "NoQuota" or "NoBudget")
                return Result<string>.Success(status);
            if (status is not ("Reserved" or "Settled" or "Released"))
                return Conflict<string>();

            var paidEarlier = await ReferralTotalsAsync(item, ct).ConfigureAwait(false);
            if (!ValidProgress(item, paidEarlier))
                return Conflict<string>();
            var inviterIssued = Math.Max(settlement.InviterPoints, paidEarlier.InviterIssued);
            var recipientIssued = Math.Max(settlement.RecipientPoints, paidEarlier.RecipientIssued);
            if (status is "Settled" or "Released")
            {
                var prior = await store.OneAsync<ReferralSettlementRow>(ReferralSettlementSql.Find,
                    Parameters(item.ProductCode, ("Id", item.Id)), ct).ConfigureAwait(false);
                if (prior is null)
                    return status == "Released" ? Result<string>.Success(status) : Conflict<string>();
                return prior.Qualified == (settlement.Qualified ? 1 : 0) && prior.InviterIssued == inviterIssued
                    && prior.RecipientIssued == recipientIssued && prior.VerifiedAtUtc == settlement.VerifiedAtUtc
                    ? Result<string>.Success(status) : Conflict<string>();
            }
            var inviterDelta = inviterIssued - paidEarlier.InviterIssued;
            var recipientDelta = recipientIssued - paidEarlier.RecipientIssued;
            var delta = inviterDelta + recipientDelta;
            if (!admitted() || (delta > 0 && !membersActive))
                return Conflict<string>();

            var held = item.InviterPoints + item.RecipientPoints - paidEarlier.InviterIssued - paidEarlier.RecipientIssued;
            if (!ValidOriginalReserve(plan, item, held))
                return Conflict<string>();
            var accounts = await ReferralAccountsAsync(access, item.ProgramId, item, inviterDelta, recipientDelta, ct).ConfigureAwait(false);
            if (accounts.Inviter is { IsBlocked: not 0 } || accounts.Recipient is { IsBlocked: not 0 })
                return Conflict<string>();

            changed = true;
            // 与分次发放按同一计划版本竞争。原已发保持可追溯，最终只释放尚未用的预占。
            await SaveAsync(plan with { Reserved = plan.Reserved - held, Issued = checked(plan.Issued + delta) }, ct).ConfigureAwait(false);
            Guid? inviterGrant = inviterDelta == 0 ? null
                : await IssueReferralGrantAsync(item, plan, accounts.Inviter, item.InviterId, inviterDelta, now, ct).ConfigureAwait(false);
            Guid? recipientGrant = recipientDelta == 0 ? null
                : await IssueReferralGrantAsync(item, plan, accounts.Recipient, item.RecipientId, recipientDelta, now, ct).ConfigureAwait(false);

            status = inviterIssued + recipientIssued > 0 ? "Settled" : "Released";
            await store.WriteAsync(ReferralSettlementSql.Close, Parameters(item.ProductCode, ("Id", item.Id),
                ("ProgramId", item.ProgramId), ("Status", status), ("VerifiedAtUtc", settlement.VerifiedAtUtc),
                ("SettledAtUtc", now), ("InviterIssued", inviterIssued), ("RecipientIssued", recipientIssued)),
                ct).ConfigureAwait(false);
            await store.WriteAsync(ReferralSettlementSql.Insert, Parameters(item.ProductCode, ("Id", item.Id),
                ("Qualified", settlement.Qualified ? 1 : 0), ("InviterIssued", inviterIssued),
                ("RecipientIssued", recipientIssued), ("InviterGrantId", inviterGrant),
                ("RecipientGrantId", recipientGrant), ("VerifiedAtUtc", settlement.VerifiedAtUtc),
                ("SettledAtUtc", now)), ct).ConfigureAwait(false);
            return Result<string>.Success(status);
        }, token);
    }

    private static bool ValidReferralAwards(ReferralSettlement value) => value.Qualified
        ? value.InviterPoints > 0 && value.InviterPoints <= value.Commitment.InviterPoints
            && value.RecipientPoints > 0 && value.RecipientPoints <= value.Commitment.RecipientPoints
        : value.InviterPoints == 0 && value.RecipientPoints == 0;

    private async Task<Guid> IssueReferralGrantAsync(ReferralCommitment commitment, ProgramRow plan,
        AccountRow? account, Guid user, long amount, DateTimeOffset now, CancellationToken token,
        string operation = "Referral", Guid? appealId = null)
    {
        if (account is null)
        {
            account = new(ids.NewId(), commitment.TenantId, commitment.ProductCode, plan.Id, user, 0, 0, 0, 0, 1);
            await store.InsertAsync(account, token).ConfigureAwait(false);
        }

        var id = ids.NewId();
        // 与增长奖励申请一致，申请归属于受益账号。实际入账由系统执行，流水无经办人。
        await store.InsertAsync(new RequestRow(id, commitment.TenantId, commitment.ProductCode, plan.Id, user, id,
            operation, appealId ?? commitment.Id, amount, "Referral settlement", user, null, "Approved",
            commitment.AdmissionVersion, now, now), token, activityDate: commitment.ActivityDay).ConfigureAwait(false);
        account = await PostAsync(account, id, null, "Grant", amount, 0, token).ConfigureAwait(false);
        await IssueAsync(account, new BatchRow(ids.NewId(), commitment.TenantId, commitment.ProductCode, plan.Id,
            user, id, amount, now.AddDays(plan.ValidDays)), null, token).ConfigureAwait(false);
        return id;
    }
}

/// <summary>先核对增长封存与当前成员，后进入积分事务。失去发放许可时保留原预占并重试。</summary>
internal sealed class ReferralSettlementHandler(IIntegrationEventSerializer serializer, ICurrentTenant tenant,
    IReferralSettlementSource source, ReferralPaymentAdmission admission, PointsService service) : IIntegrationEventHandler
{
    public string EventType => ReferralSettlementRequested.Type;
    public int SchemaVersion => 1;
    public IntegrationEventIdempotencyStrategy IdempotencyStrategy => IntegrationEventIdempotencyStrategy.NaturallyIdempotent;

    public async Task HandleAsync(IntegrationEventContext context, ReadOnlyMemory<byte> payload, CancellationToken cancellationToken)
    {
        var message = serializer.Deserialize<ReferralSettlementRequested>(payload);
        if (context.MessageType != EventType || context.SchemaVersion != SchemaVersion || context.MessageId == Guid.Empty
            || message.TenantId == Guid.Empty || message.TenantId != tenant.Id || message.TenantId != context.TenantId
            || message.BindingId == Guid.Empty || message.ProductCode is not { Length: > 0 and <= 48 }
            || await source.ReadSettlementAsync(message.ProductCode, message.BindingId, cancellationToken).ConfigureAwait(false) is not { } seal
            || seal.Commitment.Id != message.BindingId || seal.Commitment.TenantId != message.TenantId
            || seal.Commitment.ProductCode != message.ProductCode)
            throw new InvalidOperationException("points.referral_settlement.invalid_source");

        var access = await admission.CheckAsync(seal.Commitment, seal.InviterPoints, seal.RecipientPoints, cancellationToken).ConfigureAwait(false);
        var result = await service.SettleReferralAsync(seal, access.StillAdmitted, access.MembersActive, cancellationToken).ConfigureAwait(false);
        if (!result.IsSuccess)
            throw new InvalidOperationException("points.referral_settlement.retry_required");
    }

    public Task HandleAsync(ReadOnlyMemory<byte> payload, CancellationToken cancellationToken) =>
        throw new InvalidOperationException("points.referral_settlement.context_required");
}
