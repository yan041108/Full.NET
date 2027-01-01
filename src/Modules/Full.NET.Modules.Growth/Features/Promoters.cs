using Full.NET.Abstractions.Ids;
using Full.NET.Abstractions.Messaging;
using Full.NET.Abstractions.Results;
using Full.NET.Abstractions.Time;
using Full.NET.Data.Abstractions;
using Full.NET.Modules.Growth.Persistence;
using Full.NET.Modules.Identity.Contracts;
using Full.NET.Modules.Tenancy.Contracts;
using Microsoft.Extensions.Configuration;
using static Full.NET.Modules.Growth.Persistence.PromoterStore;

namespace Full.NET.Modules.Growth.Features;

internal sealed record PromoterTerms(int Version, string Text);
internal sealed record ApplyPromoter(Guid RequestId, int TermsVersion);
internal sealed record DecidePromoter(int Version, string Status, string Note);
internal sealed record PromoterItem(Guid Id, Guid UserId, int TermsVersion, string Status, int Version, DateTimeOffset CreatedAtUtc);
internal sealed record MyPromoter(PromoterTerms? Terms, PromoterItem? Application, PromoterActionItem[] History, Guid? RequestId);

/// <summary>申请和复核仅改变推广资格。提交条款、换版、身份归并或撤权均不能隐式授予推广资格。</summary>
internal sealed class Promoters(PromoterStore store, IConfiguration configuration,
    IProductParticipantDirectory identities, IProductAdmission admissions, ITenantMemberSelectionDirectory members,
    ICommandTransaction transaction, IIdGenerator ids, IClock clock)
{
    private static Result<T> Invalid<T>() => Result<T>.Failure(new("growth.promoter.invalid", "Invalid promoter request.", ErrorType.Validation));
    private static Result<T> Changed<T>() => Result<T>.Failure(new("growth.promoter.changed", "Refresh the promoter application.", ErrorType.Conflict));
    internal static Result<T> Denied<T>() => Result<T>.Failure(new("growth.promoter.denied", "Access denied.", ErrorType.Forbidden));
    private static Result<T> Missing<T>() => Result<T>.Failure(new("growth.promoter.missing", "Application not found.", ErrorType.NotFound));
    private static PromoterItem Item(PromoterRow row) =>
        new(row.Id, row.UserId, row.TermsVersion, row.Status, row.Version, row.CreatedAtUtc);

    private PromoterTerms? Terms(ProductAdmission access)
    {
        var rows = configuration.GetSection("FullNet:Growth:Promoters").GetChildren().Where(x =>
            Guid.TryParse(x["TenantId"], out var tenant) && tenant == access.TenantId
            && x["ProductCode"] == access.ProductCode).Take(2).ToArray();
        return rows is [var row] && bool.TryParse(row["Enabled"], out var enabled) && enabled
            && int.TryParse(row["TermsVersion"], out var version) && version > 0
            && row["Terms"] is { Length: > 0 and <= 1200 } terms && !string.IsNullOrWhiteSpace(terms)
            ? new(version, terms) : null;
    }

    internal ProductIdentity? Identity(string product, Guid user) =>
        identities.Verified(product).TryGetValue(user, out var proof) && proof.MergedFrom.Count == 0
            && proof.Current.UserId == user && proof.Current.ParticipantId != Guid.Empty ? proof.Current : null;

    private Task<PromoterRow?> CurrentAsync(string product, Guid participant, CancellationToken token) =>
        store.FindAsync<PromoterRow>(PromoterSql.Mine, Args(product, ("ParticipantId", participant)), token);

    private Task<PromoterRow?> FindAsync(string product, Guid id, CancellationToken token) =>
        store.FindAsync<PromoterRow>(PromoterSql.ById, Args(product, ("Id", id)), token);

    private static bool CanReapply(PromoterRow? row) => row is null or { Status: "Rejected" };

    internal async Task<Result<MyPromoter>> MineAsync(ProductActor actor, CancellationToken token)
    {
        var product = actor.Access.ProductCode;
        var terms = Terms(actor.Access);
        var person = Identity(product, actor.Binding.UserId);
        var row = person is null ? null : await CurrentAsync(product, person.ParticipantId, token).ConfigureAwait(false);
        var sameOwner = row is null || row.UserId == actor.Binding.UserId;
        if (!sameOwner)
            row = null;
        IReadOnlyList<PromoterActionItem> history = row is null ? [] : await store.ListAsync<PromoterActionItem>(
            store.Fetch ? PromoterSql.HistoryFetch : PromoterSql.HistoryLimit,
            Args(product, ("ApplicationId", row.Id)), token).ConfigureAwait(false);
        return actor.StillAdmitted() && person == Identity(product, actor.Binding.UserId) && terms == Terms(actor.Access)
            ? Result<MyPromoter>.Success(new(terms, row is null ? null : Item(row), history.ToArray(),
                terms is not null && person is not null && sameOwner && CanReapply(row) ? ids.NewId() : null))
            : Denied<MyPromoter>();
    }

    internal async Task<Result<PromoterItem>> ApplyAsync(ProductActor actor, ApplyPromoter input, CancellationToken token)
    {
        if (input.RequestId == Guid.Empty || input.TermsVersion <= 0)
            return Invalid<PromoterItem>();
        var product = actor.Access.ProductCode;
        var person = Identity(product, actor.Binding.UserId);
        if (person is null || !actor.StillAdmitted())
            return Denied<PromoterItem>();
        var terms = Terms(actor.Access);
        Task<PromoterRow?> ReplayAsync(CancellationToken ct) => store.FindAsync<PromoterRow>(PromoterSql.ByKey,
            Args(product, ("RequestId", input.RequestId)), ct);
        Result<PromoterItem> Replay(PromoterRow? row) => row is not null && row.UserId == person.UserId
            && row.ParticipantId == person.ParticipantId && row.TermsVersion == input.TermsVersion
            && actor.StillAdmitted() && person == Identity(product, person.UserId)
            ? Result<PromoterItem>.Success(Item(row)) : Changed<PromoterItem>();

        // 申请序号唯一，两个不同请求同时提交时最多一笔成功。提交失败后只按原请求键重查。
        try
        {
            return await transaction.ExecuteResultAsync(async ct =>
            {
                var existing = await ReplayAsync(ct).ConfigureAwait(false);
                if (existing is not null)
                    return Replay(existing);
                if (terms is null || terms.Version != input.TermsVersion)
                    return Changed<PromoterItem>();
                var last = await CurrentAsync(product, person.ParticipantId, ct).ConfigureAwait(false);
                if (!CanReapply(last) || last?.ApplicationNo == int.MaxValue || (last is not null && last.UserId != person.UserId))
                    return Changed<PromoterItem>();
                var row = new PromoterRow(ids.NewId(), person.UserId, person.ParticipantId, input.RequestId,
                    (last?.ApplicationNo ?? 0) + 1, terms.Version, actor.Access.Version, "Pending", 1, clock.UtcNow);
                var written = await store.WriteAsync(PromoterSql.Insert, Args(product, ("Id", row.Id), ("UserId", row.UserId),
                    ("ParticipantId", row.ParticipantId), ("RequestId", row.RequestId), ("ApplicationNo", row.ApplicationNo),
                    ("TermsVersion", row.TermsVersion), ("AdmissionVersion", row.AdmissionVersion), ("CreatedAtUtc", row.CreatedAtUtc)), ct)
                    .ConfigureAwait(false);
                return written && actor.StillAdmitted() && person == Identity(product, person.UserId) && terms == Terms(actor.Access)
                    ? Result<PromoterItem>.Success(Item(row)) : Changed<PromoterItem>();
            }, token).ConfigureAwait(false);
        }
        catch (DataCommandException ex) when (ex.Kind is DataCommandFailureKind.UniqueConstraint or DataCommandFailureKind.Deadlock)
        {
            return Replay(await ReplayAsync(token).ConfigureAwait(false));
        }
    }

    private static bool Status(string? value) => value is "Pending" or "Approved" or "Rejected" or "Paused" or "Revoked";
    internal static bool CanTransition(string current, string next) => (current, next) switch
    {
        ("Pending", "Approved" or "Rejected") => true,
        ("Approved", "Paused" or "Revoked") => true,
        ("Paused", "Approved" or "Revoked") => true,
        _ => false
    };

    internal async Task<Result<PromoterItem[]>> ListAsync(ProductActor actor, string status, int page, CancellationToken token)
    {
        if (!Status(status) || page is < 1 or > 100000000)
            return Invalid<PromoterItem[]>();
        var rows = await store.ListAsync<PromoterRow>(store.Fetch ? PromoterSql.ListFetch : PromoterSql.ListLimit,
            Args(actor.Access.ProductCode, ("Status", status), ("Skip", (page - 1) * 20)), token).ConfigureAwait(false);
        return actor.StillAdmitted() ? Result<PromoterItem[]>.Success(rows.Select(Item).ToArray()) : Denied<PromoterItem[]>();
    }

    internal async Task<PromoterRow?> OwnApplicationAsync(ProductActor actor, CancellationToken token)
    {
        var proof = Identity(actor.Access.ProductCode, actor.Binding.UserId);
        var row = proof is null ? null : await CurrentAsync(actor.Access.ProductCode, proof.ParticipantId, token).ConfigureAwait(false);
        return row?.UserId == actor.Binding.UserId && actor.StillAdmitted()
            && proof == Identity(actor.Access.ProductCode, actor.Binding.UserId) ? row : null;
    }

    internal bool IsApproved(ProductAdmission access, PromoterRow row) =>
        row.Status == "Approved" && Eligible(access, row);

    internal Task<PromoterRow?> FindApprovalAsync(string product, Guid id, CancellationToken token) => FindAsync(product, id, token);

    private bool Eligible(ProductAdmission access, PromoterRow row) =>
        Terms(access)?.Version == row.TermsVersion && access.Version == row.AdmissionVersion
        && Identity(access.ProductCode, row.UserId)?.ParticipantId == row.ParticipantId
        && admissions.MaintenanceScopes().Any(x => x.TenantId == access.TenantId
            && x.ProductCode == access.ProductCode && x.Version == row.AdmissionVersion && x.Users.Contains(row.UserId));

    internal async Task<Result<PromoterItem>> DecideAsync(ProductActor actor, Guid id, DecidePromoter input, CancellationToken token)
    {
        if (id == Guid.Empty || input.Version is <= 0 or int.MaxValue || !Status(input.Status) || input.Status == "Pending"
            || string.IsNullOrWhiteSpace(input.Note) || input.Note.Length > 240 || input.Note.Trim() != input.Note
            || input.Note.Any(char.IsControl))
            return Invalid<PromoterItem>();
        var product = actor.Access.ProductCode;
        var reviewer = actor.Binding.UserId;
        var row = await FindAsync(product, id, token).ConfigureAwait(false);
        if (!actor.StillAdmitted())
            return Denied<PromoterItem>();
        if (row is null)
            return Missing<PromoterItem>();
        if (row.UserId == reviewer)
            return Denied<PromoterItem>();
        var nextVersion = input.Version + 1;
        async Task<Result<PromoterItem>> ReplayAsync()
        {
            var latest = await FindAsync(product, id, token).ConfigureAwait(false);
            var previous = await store.FindAsync<PromoterDecisionRow>(PromoterSql.Decision,
                Args(product, ("ApplicationId", id), ("Version", nextVersion)), token).ConfigureAwait(false);
            return actor.StillAdmitted() && latest?.Version == nextVersion && latest.Status == input.Status
                && previous == new PromoterDecisionRow(reviewer, input.Status, input.Note)
                ? Result<PromoterItem>.Success(Item(latest)) : Changed<PromoterItem>();
        }
        if (row.Version != input.Version)
            return await ReplayAsync().ConfigureAwait(false);
        if (!CanTransition(row.Status, input.Status))
            return Changed<PromoterItem>();
        var activate = input.Status == "Approved";
        if (activate && (!Eligible(actor.Access, row) ||
            await members.FindActiveTenantMemberAsync(row.UserId, token).ConfigureAwait(false) is null))
            return Changed<PromoterItem>();

        // 先竞争原申请状态版本，再追加处置依据。两者随撤权或条件冲突一起回滚。
        var result = await transaction.ExecuteResultAsync(async ct =>
        {
            if (!await store.WriteAsync(PromoterSql.Update, Args(product, ("Id", id), ("Status", row.Status),
                ("NextStatus", input.Status), ("Version", input.Version), ("ActorId", reviewer)), ct).ConfigureAwait(false))
                return Changed<PromoterItem>();
            var recorded = await store.WriteAsync(PromoterSql.Append, Args(product, ("Id", ids.NewId()), ("ApplicationId", id),
                ("Version", nextVersion), ("ActorId", reviewer), ("Status", input.Status), ("Note", input.Note),
                ("CreatedAtUtc", clock.UtcNow)), ct).ConfigureAwait(false);
            return recorded && actor.StillAdmitted() && (!activate || Eligible(actor.Access, row))
                ? Result<PromoterItem>.Success(Item(row with { Status = input.Status, Version = nextVersion }))
                : Changed<PromoterItem>();
        }, token).ConfigureAwait(false);
        return result.IsSuccess ? result : await ReplayAsync().ConfigureAwait(false);
    }
}
