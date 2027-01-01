using System.Globalization;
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
using static Full.NET.Modules.Points.Persistence.PointsStore;

namespace Full.NET.Modules.Points.Features;

/// <summary>读取积分权威结果时要求完整原申请匹配，不返回其他绑定的结果。</summary>
internal sealed class ReferralBudgetReader(PointsStore store, ICurrentTenant tenant) : IReferralBudgetReader
{
    internal static Dictionary<string, object?> Scope(ReferralCommitment item) =>
        Parameters(item.ProductCode, ("Id", item.Id), ("ProgramId", item.ProgramId), ("CampaignId", item.CampaignId),
            ("InviterId", item.InviterId), ("RecipientId", item.RecipientId), ("InviterParticipantId", item.InviterParticipantId),
            ("AdmissionVersion", item.AdmissionVersion), ("ActivityDay", item.ActivityDay), ("HoldUntilUtc", item.HoldUntilUtc),
            ("InviterPoints", item.InviterPoints), ("RecipientPoints", item.RecipientPoints), ("InviterBudget", item.InviterBudget),
            ("RecipientBudget", item.RecipientBudget));

    public Task<string?> StatusAsync(ReferralCommitment commitment, CancellationToken token) =>
        tenant.Id == commitment.TenantId
            ? store.OneAsync<string>(ReferralBudgetSql.Status, Scope(commitment), token) : Task.FromResult<string?>("Conflict");

    internal static Dictionary<string, object?> InstallmentKey(ReferralCommitment item) =>
        Parameters(item.ProductCode, ("ProgramId", item.ProgramId), ("BindingId", item.Id));

    public async Task<ReferralInstallmentProgress?> InstallmentsAsync(ReferralCommitment commitment, CancellationToken token)
    {
        if (await StatusAsync(commitment, token).ConfigureAwait(false) is not ("Reserved" or "Settled" or "Released"))
            return null;
        var totals = await store.OneAsync<ReferralInstallmentTotals>(ReferralInstallmentSql.Totals,
            InstallmentKey(commitment), token).ConfigureAwait(false);
        return totals?.Progress();
    }

    public async Task<ReferralSettlementReceipt?> SettlementAsync(ReferralCommitment commitment, CancellationToken token)
    {
        if (await StatusAsync(commitment, token).ConfigureAwait(false) is not ("Settled" or "Released"))
            return null;
        var row = await store.OneAsync<ReferralSettlementRow>(ReferralSettlementSql.Find,
            Parameters(commitment.ProductCode, ("Id", commitment.Id)), token).ConfigureAwait(false);
        return row?.Receipt();
    }
}

internal sealed partial class PointsService
{
    private static bool ValidCommitment(ReferralCommitment item) =>
        item.Id != Guid.Empty && item.TenantId != Guid.Empty && item.ProgramId != Guid.Empty && item.CampaignId != Guid.Empty
        && item.InviterId != Guid.Empty && item.RecipientId != Guid.Empty && item.InviterId != item.RecipientId
        && item.InviterParticipantId != Guid.Empty && item.AdmissionVersion > 0
        && item.InviterPoints is > 0 and <= 100 && item.RecipientPoints is > 0 and <= 30
        && item.InviterBudget >= item.InviterPoints && item.RecipientBudget >= item.RecipientPoints
        && DateOnly.TryParseExact(item.ActivityDay.ToString(CultureInfo.InvariantCulture), "yyyyMMdd",
            CultureInfo.InvariantCulture, DateTimeStyles.None, out var day)
        && DateOnly.FromDateTime(item.HoldUntilUtc.UtcDateTime).DayNumber == day.DayNumber + 10;

    /// <summary>按计划版本串行裁决总预算、活动双边预算及推广人日月上限。只预占，不生成发放流水。</summary>
    internal Task<Result<string>> ReserveReferralAsync(ReferralCommitment item, Func<bool> stillAdmitted,
        bool membersActive, CancellationToken token)
    {
        var admitted = membersActive && stillAdmitted();
        return AtomicAsync<string>(() => !admitted || stillAdmitted(), async ct =>
        {
            if (!ValidCommitment(item))
                return Conflict<string>();
            var key = ReferralBudgetReader.Scope(item);
            var existing = await store.OneAsync<string>(ReferralBudgetSql.Status, key, ct).ConfigureAwait(false);
            if (existing is not null)
                return existing == "Conflict" ? Conflict<string>() : Result<string>.Success(existing);

            var access = new Access(item.TenantId, item.ProductCode, item.AdmissionVersion, item.RecipientId, stillAdmitted);
            var plan = await ProgramAsync(access, item.ProgramId, ct).ConfigureAwait(false);
            var status = "Unavailable";
            if (admitted && item.HoldUntilUtc > clock.UtcNow && plan is { Status: "Active" }
                && plan.TenantId == item.TenantId && plan.AdmissionVersion == item.AdmissionVersion)
            {
                var inviter = await AccountAsync(access, plan.Id, item.InviterId, ct).ConfigureAwait(false);
                var recipient = await AccountAsync(access, plan.Id, item.RecipientId, ct).ConfigureAwait(false);
                if (inviter is not { IsBlocked: not 0 } && recipient is not { IsBlocked: not 0 })
                {
                    status = await DecideReferralBudgetAsync(plan, item, ct).ConfigureAwait(false);
                    if (status == "Reserved")
                        plan = plan with { Reserved = checked(plan.Reserved + item.InviterPoints + item.RecipientPoints) };
                    // 失败结论也参加同一计划版本竞争，避免将过期试算误当作当前余额。
                    await SaveAsync(plan, ct).ConfigureAwait(false);
                }
            }
            key.Add("Status", status);
            await store.WriteAsync(ReferralBudgetSql.Insert, key, ct).ConfigureAwait(false);
            return Result<string>.Success(status);
        }, token);
    }

    private async Task<string> DecideReferralBudgetAsync(ProgramRow plan, ReferralCommitment item, CancellationToken token)
    {
        if (await store.OneAsync<long>(ReferralAppealSql.Backlog,
            FundKey(item.ProductCode, item.ProgramId, item.CampaignId), token).ConfigureAwait(false) != 0)
            return "NoBudget";
        var month = item.ActivityDay / 100 * 100;
        var quota = await store.OneAsync<ReferralQuota>(ReferralBudgetSql.Quota, Parameters(item.ProductCode,
            ("InviterParticipantId", item.InviterParticipantId), ("ActivityDay", item.ActivityDay),
            ("MonthStart", month), ("MonthEnd", month + 31)), token).ConfigureAwait(false);
        if (quota is null || quota.Daily < 0 || quota.Monthly < quota.Daily)
            return "Unavailable";
        if (quota.Daily >= 10 || quota.Monthly >= 100)
            return "NoQuota";
        var totals = await store.OneAsync<ReferralBudgetTotals>(ReferralBudgetSql.Campaign, Parameters(item.ProductCode,
            ("CampaignId", item.CampaignId), ("ProgramId", item.ProgramId), ("InviterPoints", item.InviterPoints),
            ("RecipientPoints", item.RecipientPoints), ("InviterBudget", item.InviterBudget), ("RecipientBudget", item.RecipientBudget)), token)
            .ConfigureAwait(false);
        if (totals is null || totals.Conflicts != 0 || totals.Inviter < 0 || totals.Recipient < 0)
            return "Unavailable";

        return totals.Inviter <= item.InviterBudget - item.InviterPoints
            && totals.Recipient <= item.RecipientBudget - item.RecipientPoints
            && PointsRules.CanReserve(plan, item.InviterPoints + item.RecipientPoints) ? "Reserved" : "NoBudget";
    }
}

/// <summary>消息只定位原单，金额以 Growth 保存的完整申请为准。</summary>
internal sealed class ReferralBudgetHandler(IIntegrationEventSerializer serializer, ICurrentTenant tenant, IProductAdmission products,
    ITenantMemberSelectionDirectory members, IReferralCommitmentSource source, PointsService service) : IIntegrationEventHandler
{
    public string EventType => ReferralBudgetRequested.Type;
    public int SchemaVersion => 1;
    public IntegrationEventIdempotencyStrategy IdempotencyStrategy => IntegrationEventIdempotencyStrategy.NaturallyIdempotent;

    public async Task HandleAsync(IntegrationEventContext context, ReadOnlyMemory<byte> payload, CancellationToken cancellationToken)
    {
        var message = serializer.Deserialize<ReferralBudgetRequested>(payload);
        if (context.MessageType != EventType || context.SchemaVersion != SchemaVersion || context.MessageId == Guid.Empty
            || message.TenantId == Guid.Empty || message.TenantId != tenant.Id || message.TenantId != context.TenantId
            || message.BindingId == Guid.Empty || message.ProductCode is not { Length: > 0 and <= 48 }
            || await source.ReadAsync(message.ProductCode, message.BindingId, cancellationToken).ConfigureAwait(false) is not { } item
            || item.Id != message.BindingId || item.TenantId != message.TenantId || item.ProductCode != message.ProductCode)
            throw new InvalidOperationException("points.referral_budget.invalid_source");

        bool Admitted() => products.MaintenanceScopes().Any(x => x.TenantId == item.TenantId
            && x.ProductCode == item.ProductCode && x.Version == item.AdmissionVersion
            && x.Users.Contains(item.InviterId) && x.Users.Contains(item.RecipientId));
        var active = Admitted()
            && await members.FindActiveTenantMemberAsync(item.InviterId, cancellationToken).ConfigureAwait(false) is not null
            && await members.FindActiveTenantMemberAsync(item.RecipientId, cancellationToken).ConfigureAwait(false) is not null;
        var result = await service.ReserveReferralAsync(item, Admitted, active, cancellationToken).ConfigureAwait(false);
        if (!result.IsSuccess)
            throw new InvalidOperationException("points.referral_budget.retry_required");
    }

    public Task HandleAsync(ReadOnlyMemory<byte> payload, CancellationToken cancellationToken) =>
        throw new InvalidOperationException("points.referral_budget.context_required");
}
