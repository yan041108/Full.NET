using Full.NET.Modules.Growth.Persistence;
using Full.NET.Modules.Tenancy.Contracts;
using static Full.NET.Modules.Tenancy.Contracts.ProductReferralMilestoneKind;

namespace Full.NET.Modules.Growth.Features;

internal sealed record ReferralObservationProof(Guid Id, string Kind, DateTimeOffset OccurredAtUtc, DateTimeOffset ReceivedAtUtc);
internal sealed record ReferralObservationEvidence(DateTimeOffset CompleteThroughUtc, ReferralObservationProof[] Facts);
internal sealed record ReferralMilestoneEvaluation(bool Qualified, int Flags, int ActiveDays, int InviterPoints,
    int RecipientPoints, ReferralObservationProof[] Evidence);

/// <summary>固定试点使用 UTC 活跃日和注册后七个完整的 24 小时。候选金额受双方原申请额度约束。</summary>
internal static class ReferralObservationRules
{
    private const int RequiredActiveDays = 3;
    internal static DateTimeOffset ObserveUntil(ReferralObservationBinding row) => row.RegisteredAtUtc.AddDays(7);
    private static int Flag(ProductReferralMilestoneKind kind) => 1 << ((int)kind - 1);

    internal static string[] Milestones(int flags) => Enum.GetValues<ProductReferralMilestoneKind>()
        .Where(kind => (flags & Flag(kind)) != 0).Select(kind => kind.ToString()).ToArray();

    internal static ReferralMilestoneEvaluation Evaluate(ReferralObservationBinding row,
        IEnumerable<ProductReferralMilestone> facts, DateTimeOffset now)
    {
        var until = ObserveUntil(row);
        var evidence = facts.Where(fact => fact.UserId == row.RecipientId && fact.ParticipantId == row.ParticipantId
            && fact.Id != Guid.Empty && Enum.IsDefined(fact.Kind)
            && fact.OccurredAtUtc >= row.RegisteredAtUtc && fact.OccurredAtUtc < until
            && fact.ReceivedAtUtc >= fact.OccurredAtUtc && fact.ReceivedAtUtc < row.HoldUntilUtc && fact.ReceivedAtUtc <= now)
            .OrderBy(fact => fact.OccurredAtUtc).ThenBy(fact => fact.Id)
            .DistinctBy(fact => (fact.Kind, fact.Kind == ActiveDay ? DateOnly.FromDateTime(fact.OccurredAtUtc.UtcDateTime) : default))
            .ToArray();

        var activeDays = evidence.Count(fact => fact.Kind == ActiveDay);
        var flags = evidence.Where(fact => fact.Kind != ActiveDay || activeDays >= RequiredActiveDays)
            .Aggregate(0, (bits, fact) => bits | Flag(fact.Kind));
        bool Has(ProductReferralMilestoneKind kind) => (flags & Flag(kind)) != 0;
        var qualified = Has(ContactVerified) && Has(CoreTask) && Has(ActiveDay);
        var inviter = qualified ? 70 + (Has(BasicSetup) ? 10 : 0) + (Has(AdvancedTask) ? 20 : 0) : 0;
        var recipient = qualified ? 30 : 0;
        return new(qualified, flags, activeDays, (int)Math.Clamp(row.InviterCap, 0, inviter),
            (int)Math.Clamp(row.RecipientCap, 0, recipient),
            evidence.Select(fact => new ReferralObservationProof(fact.Id, fact.Kind.ToString(), fact.OccurredAtUtc, fact.ReceivedAtUtc)).ToArray());
    }
}
