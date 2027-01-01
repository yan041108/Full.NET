using System.Security.Cryptography;
using System.Text;
using Full.NET.Abstractions.Ids;
using Full.NET.Abstractions.Messaging;
using Full.NET.Abstractions.Results;
using Full.NET.Abstractions.Time;
using Full.NET.Data.Abstractions;
using Full.NET.Modules.Growth.Persistence;
using Full.NET.Modules.Tenancy.Contracts;
using static Full.NET.Modules.Growth.Persistence.PromoterStore;

namespace Full.NET.Modules.Growth.Features;

internal sealed record ReferralSourceReceipt(string Reference, DateTimeOffset ExpiresAtUtc);
internal sealed record ConfirmReferralSource(string Reference);
internal sealed record ReferralSourceConfirmation(DateTimeOffset ReceivedAtUtc);
internal sealed record MyReferralAttribution(string Status, int ConfirmedSources, int? ChannelNo, DateTimeOffset? BoundAtUtc,
    string BudgetStatus, Guid? BindingId);

/// <summary>只依赖产品首次注册及已核实的参与者。访问、本人确认与冻结归属是三个独立步骤。</summary>
internal sealed class ReferralAttribution(ReferralLinks links, Promoters promoters, PromoterStore store,
    IProductRegistrationSource registrations, ICommandTransaction transaction, IIdGenerator ids, IClock clock, ReferralCommitments commitments)
{
    internal const int SourceValidityDays = 30;
    private const int ReferenceLength = 40;
    private const int ConfirmationLimit = 32;
    private static string Digest(string text) => Convert.ToHexStringLower(SHA256.HashData(Encoding.ASCII.GetBytes(text)));
    private static Result<T> Changed<T>() => Result<T>.Failure(new("growth.referral.source_changed", "Refresh confirmed sources.", ErrorType.Conflict));
    private static Result<T> Missing<T>() => Result<T>.Failure(new("growth.referral.source_missing", "Referral source unavailable.", ErrorType.NotFound));

    // 各提供程序按微秒保存时间，截断后再计算期限及 UTC 活动日。
    internal static DateTimeOffset ToUtcPrecision(DateTimeOffset instant)
    {
        var utc = instant.ToUniversalTime();
        return utc.AddTicks(-(utc.Ticks % TimeSpan.TicksPerMicrosecond));
    }

    internal async Task<Result<ReferralSourceReceipt>> CaptureAsync(string authority, PreviewReferralLink input, CancellationToken token)
    {
        var link = await links.ResolveVisitAsync(authority, input, token).ConfigureAwait(false);
        if (link is null)
            return Missing<ReferralSourceReceipt>();
        var reference = RandomNumberGenerator.GetHexString(ReferenceLength, lowercase: true);
        var now = ToUtcPrecision(clock.UtcNow);
        var id = ids.NewId();
        var expires = now.AddDays(SourceValidityDays);
        return await store.WriteAsync(ReferralAttributionSql.Capture, Args(input.ProductCode, ("Id", id), ("LinkId", link.Id),
            ("ReferenceHash", Digest(reference)), ("SequenceKey", id.ToString("N")), ("ReceivedAtUtc", now), ("ExpiresAtUtc", expires)), token)
            .ConfigureAwait(false)
            ? Result<ReferralSourceReceipt>.Success(new(reference, expires)) : Changed<ReferralSourceReceipt>();
    }

    private ProductRegistration? Registration(ProductActor actor)
    {
        var product = actor.Access.ProductCode;
        var user = actor.Binding.UserId;
        var identity = promoters.Identity(product, user);
        var fact = identity is null ? null : registrations.Find(product, identity.ParticipantId);
        return fact is not null && fact.UserId == user && fact.TenantId == actor.Access.TenantId
            && fact.ParticipantId == identity?.ParticipantId && fact.ProductCode == product && actor.StillAdmitted() ? fact : null;
    }

    private bool Open(ProductRegistration fact)
    {
        var elapsed = clock.UtcNow - fact.RegisteredAtUtc;
        return elapsed >= TimeSpan.Zero && elapsed < TimeSpan.FromHours(24);
    }

    private Task<ReferralAttributionRow?> FindAsync(ProductRegistration fact, CancellationToken token) =>
        store.FindAsync<ReferralAttributionRow>(ReferralAttributionSql.Own,
            Args(fact.ProductCode, ("ParticipantId", fact.ParticipantId)), token);

    private Task<IReadOnlyList<ReferralSourceRow>> ConfirmedAsync(ProductRegistration fact, CancellationToken token) =>
        store.ListAsync<ReferralSourceRow>(ReferralAttributionSql.Confirmed, Args(fact.ProductCode,
            ("UserId", fact.UserId), ("ParticipantId", fact.ParticipantId), ("NowUtc", clock.UtcNow)), token);

    private static bool SameRegistration(ReferralAttributionRow row, ProductRegistration fact) =>
        row.UserId == fact.UserId && row.ParticipantId == fact.ParticipantId && row.RegistrationId == fact.Id
        && row.RegisteredAtUtc == fact.RegisteredAtUtc;

    private bool ValidTime(ReferralSourceRow source, ProductRegistration fact)
    {
        var offset = source.ReceivedAtUtc - fact.RegisteredAtUtc;
        var now = clock.UtcNow;
        return offset >= TimeSpan.FromDays(-SourceValidityDays) && offset < TimeSpan.FromHours(24)
            && source.ReceivedAtUtc <= now && source.ExpiresAtUtc > now;
    }

    private async Task<ReferralLinkEvidence?> EligibleLinkAsync(ReferralSourceRow source, ProductRegistration recipient, CancellationToken token)
    {
        if (!ValidTime(source, recipient))
            return null;
        var link = await links.ResolveLinkAsync(recipient.ProductCode, source.LinkId, token).ConfigureAwait(false);
        if (link is null || link.UserId == recipient.UserId || link.ParticipantId == recipient.ParticipantId)
            return null;
        var inviter = registrations.Find(recipient.ProductCode, link.ParticipantId);
        // 每条邀请边只能指向更晚注册的人。由此排除自邀、双向邀请和更长的环。
        return inviter is not null && inviter.UserId == link.UserId && inviter.TenantId == recipient.TenantId
            && inviter.ProductCode == recipient.ProductCode && inviter.ParticipantId == link.ParticipantId
            && inviter.RegisteredAtUtc < recipient.RegisteredAtUtc && inviter.RegisteredAtUtc <= source.ReceivedAtUtc ? link : null;
    }

    private async Task<ReferralAttributionRow?> ClaimAsync(ProductRegistration fact, bool create, CancellationToken token)
    {
        var row = await FindAsync(fact, token).ConfigureAwait(false);
        if (row is null && create)
        {
            row = new(ids.NewId(), fact.UserId, fact.ParticipantId, fact.Id, fact.RegisteredAtUtc, 1, null, null, null);
            if (!await store.WriteAsync(ReferralAttributionSql.Open, Args(fact.ProductCode, ("Id", row.Id),
                ("UserId", fact.UserId), ("ParticipantId", fact.ParticipantId), ("RegistrationId", fact.Id), ("RegisteredAtUtc", fact.RegisteredAtUtc)), token).ConfigureAwait(false))
                return null;
        }
        if (row is null || row.SourceId is not null || !SameRegistration(row, fact) || row.Version == int.MaxValue)
            return null;
        return await store.WriteAsync(ReferralAttributionSql.Claim,
            Args(fact.ProductCode, ("Id", row.Id), ("UserId", fact.UserId), ("Version", row.Version)), token).ConfigureAwait(false)
            ? row with { Version = row.Version + 1 } : null;
    }

    internal async Task<Result<MyReferralAttribution>> MineAsync(ProductActor actor, CancellationToken token)
    {
        var fact = Registration(actor);
        if (fact is null)
            return actor.StillAdmitted() ? Result<MyReferralAttribution>.Success(new("Unavailable", 0, null, null, "NotOffered", null))
                : Promoters.Denied<MyReferralAttribution>();
        var row = await FindAsync(fact, token).ConfigureAwait(false);
        if (row is not null && !SameRegistration(row, fact))
            return Changed<MyReferralAttribution>();
        var enabled = links.IsOpen(fact.TenantId, fact.ProductCode);
        var count = row?.SourceId is null && enabled && Open(fact)
            ? (await ConfirmedAsync(fact, token).ConfigureAwait(false)).Count : 0;
        var budget = row?.SourceId is not null
            ? await commitments.MineAsync(fact.ProductCode, row.Id, token).ConfigureAwait(false) : "NotOffered";
        return Registration(actor) != fact ? Promoters.Denied<MyReferralAttribution>()
            : Result<MyReferralAttribution>.Success(row?.SourceId is not null
                ? new("Attributed", 0, row.ChannelNo, row.BoundAtUtc, budget, row.Id)
                : new(!enabled ? "Unavailable" : Open(fact) ? "Open" : "WindowClosed", count, null, null, budget, null));
    }

    internal async Task<Result<ReferralSourceConfirmation>> ConfirmAsync(
        ProductActor actor, ConfirmReferralSource input, CancellationToken token)
    {
        if (input.Reference is not { Length: ReferenceLength }
            || input.Reference.Any(c => !char.IsAsciiDigit(c) && c is not (>= 'a' and <= 'f'))
            || Registration(actor) is not { } fact)
            return Missing<ReferralSourceConfirmation>();
        Task<ReferralSourceRow?> ReadAsync(CancellationToken ct) => store.FindAsync<ReferralSourceRow>(ReferralAttributionSql.ByReference,
            Args(fact.ProductCode, ("ReferenceHash", Digest(input.Reference))), ct);
        bool Mine(ReferralSourceRow? row) => row is not null && row.ReceiverId == fact.UserId && row.ParticipantId == fact.ParticipantId
            && row.ConfirmedAtUtc is not null && row.ExpiresAtUtc > clock.UtcNow && Registration(actor) == fact;
        Result<ReferralSourceConfirmation> Replay(ReferralSourceRow? row) => Mine(row) && row is not null
            ? Result<ReferralSourceConfirmation>.Success(new(row.ReceivedAtUtc)) : Missing<ReferralSourceConfirmation>();
        var source = await ReadAsync(token).ConfigureAwait(false);
        if (source is null || source.ConfirmedAtUtc is not null)
            return Replay(source);
        if (!Open(fact) || await EligibleLinkAsync(source, fact, token).ConfigureAwait(false) is null)
            return Missing<ReferralSourceConfirmation>();

        try
        {
            var result = await transaction.ExecuteResultAsync(async ct =>
            {
                if (await ClaimAsync(fact, create: true, ct).ConfigureAwait(false) is null)
                    return Changed<ReferralSourceConfirmation>();
                if ((await ConfirmedAsync(fact, ct).ConfigureAwait(false)).Count >= ConfirmationLimit)
                    return Changed<ReferralSourceConfirmation>();
                if (!await store.WriteAsync(ReferralAttributionSql.Confirm, Args(fact.ProductCode, ("Id", source.Id), ("UserId", fact.UserId),
                    ("ParticipantId", fact.ParticipantId), ("NowUtc", clock.UtcNow)), ct).ConfigureAwait(false))
                    return Missing<ReferralSourceConfirmation>();
                return Registration(actor) == fact && Open(fact)
                    ? Result<ReferralSourceConfirmation>.Success(new(source.ReceivedAtUtc)) : Changed<ReferralSourceConfirmation>();
            }, token).ConfigureAwait(false);
            var latest = result.IsSuccess ? null : await ReadAsync(token).ConfigureAwait(false);
            return Mine(latest) ? Replay(latest) : result;
        }
        catch (DataCommandException ex) when (ex.Kind is DataCommandFailureKind.UniqueConstraint or DataCommandFailureKind.Deadlock)
        {
            var latest = await ReadAsync(token).ConfigureAwait(false);
            return Mine(latest) ? Replay(latest) : Changed<ReferralSourceConfirmation>();
        }
    }

    internal async Task<Result<MyReferralAttribution>> BindAsync(ProductActor actor, CancellationToken token)
    {
        if (Registration(actor) is not { } fact)
            return Promoters.Denied<MyReferralAttribution>();
        var existing = await FindAsync(fact, token).ConfigureAwait(false);
        if (existing?.SourceId is not null && SameRegistration(existing, fact))
            return await MineAsync(actor, token).ConfigureAwait(false);
        if (!Open(fact))
            return Changed<MyReferralAttribution>();

        // 事务外核实推广人的成员资格。事务内只使用 Growth 原件和不访问数据库的产品证明快照。
        var snapshot = await ConfirmedAsync(fact, token).ConfigureAwait(false);
        ReferralSourceRow? selected = null;
        ReferralLinkEvidence? link = null;
        foreach (var candidate in snapshot)
        {
            link = await EligibleLinkAsync(candidate, fact, token).ConfigureAwait(false);
            if (link is not null)
            {
                selected = candidate;
                break;
            }
        }
        if (selected is null || link is null)
            return Missing<MyReferralAttribution>();

        var policy = await commitments.PrepareAsync(actor, token).ConfigureAwait(false);
        Result<MyReferralAttribution> result;
        try
        {
            result = await transaction.ExecuteResultAsync(async ct =>
            {
                var row = await ClaimAsync(fact, create: false, ct).ConfigureAwait(false);
                if (row is null)
                    return Changed<MyReferralAttribution>();

                // 取得版本写入权后，任何新增或到期导致的确认集合变化都要求重新裁决。
                var current = await ConfirmedAsync(fact, ct).ConfigureAwait(false);
                var approval = await promoters.FindApprovalAsync(fact.ProductCode, link.ApplicationId, ct).ConfigureAwait(false);
                if (!snapshot.SequenceEqual(current) || approval is null || approval.ParticipantId != link.ParticipantId
                    || !promoters.IsApproved(actor.Access, approval))
                    return Changed<MyReferralAttribution>();

                var now = ToUtcPrecision(clock.UtcNow);
                var saved = await store.WriteAsync(ReferralAttributionSql.Bind, Args(fact.ProductCode,
                    ("Id", row.Id), ("UserId", fact.UserId), ("ParticipantId", fact.ParticipantId),
                    ("Version", row.Version), ("SourceId", selected.Id),
                    ("LinkId", link.Id), ("InviterId", link.UserId), ("InviterParticipantId", link.ParticipantId),
                    ("ChannelNo", link.ChannelNo), ("NowUtc", now)), ct).ConfigureAwait(false);
                if (!saved || Registration(actor) != fact || !Open(fact) || !links.IsOpen(fact.TenantId, fact.ProductCode))
                    return Changed<MyReferralAttribution>();
                var requested = await commitments.AppendAsync(actor, policy, row.Id, link, now, ct).ConfigureAwait(false);
                return Registration(actor) == fact
                    ? Result<MyReferralAttribution>.Success(new("Attributed", 0, link.ChannelNo, now, requested ? "Pending" : "NotOffered", row.Id))
                    : Changed<MyReferralAttribution>();
            }, token).ConfigureAwait(false);
        }
        catch (DataCommandException ex) when (ex.Kind == DataCommandFailureKind.Deadlock)
        {
            result = Changed<MyReferralAttribution>();
        }
        if (result.IsSuccess)
            return result;
        var winner = await FindAsync(fact, token).ConfigureAwait(false);
        return winner?.SourceId is not null && SameRegistration(winner, fact)
            ? await MineAsync(actor, token).ConfigureAwait(false) : result;
    }
}
