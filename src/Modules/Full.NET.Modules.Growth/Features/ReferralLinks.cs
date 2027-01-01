using System.Security.Cryptography;
using System.Text;
using Full.NET.Abstractions.Ids;
using Full.NET.Abstractions.Messaging;
using Full.NET.Abstractions.Results;
using Full.NET.Abstractions.Tenancy;
using Full.NET.Abstractions.Time;
using Full.NET.Data.Abstractions;
using Full.NET.Modules.Growth.Persistence;
using Full.NET.Modules.Identity.Contracts;
using Full.NET.Modules.Tenancy.Contracts;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.Extensions.Configuration;
using static Full.NET.Modules.Growth.Persistence.PromoterStore;

namespace Full.NET.Modules.Growth.Features;

internal sealed record ReferralLink(Guid Id, int ChannelNo, int Version, string Status, string? ShareUrl, DateTimeOffset ExpiresAtUtc);
internal sealed record ReferralLinkPage(ReferralLink[] Items, Guid? RequestId);
internal sealed record IssueReferralLink(Guid RequestId, int ChannelNo, Guid? PreviousId);
internal sealed record PreviewReferralLink(string ProductCode, string Code);
internal sealed record ReferralLinkPreview(int ChannelNo);
internal sealed record ReferralLinkEvidence(Guid Id, Guid ApplicationId, Guid UserId, Guid ParticipantId, int ChannelNo);

/// <summary>签发仅面向已审核成员。公开预览在当前租户和站点内查摘要，不写归属或预算。</summary>
internal sealed class ReferralLinks(ICurrentTenant tenant, IConfiguration configuration, PromoterStore store,
    Promoters promoters, IProductAdmission products, ITenantMemberSelectionDirectory members, IDataProtectionProvider protection,
    ICommandTransaction transaction, IIdGenerator ids, IClock clock)
{
    private const int CodeLength = 32;
    private readonly IDataProtector _codes = protection.CreateProtector("Full.NET.Growth.ReferralLinks.v1");
    private static Result<T> Invalid<T>() => Result<T>.Failure(new("growth.referral.invalid", "Invalid referral request.", ErrorType.Validation));
    private static Result<T> Changed<T>() => Result<T>.Failure(new("growth.referral.changed", "Refresh referral links.", ErrorType.Conflict));
    private static Result<T> Missing<T>() => Result<T>.Failure(new("growth.referral.missing", "Referral link unavailable.", ErrorType.NotFound));

    private sealed record Site(string Authority, string EntryUrl);

    private Site? SiteFor(Guid tenantId, string product)
    {
        var matches = configuration.GetSection("FullNet:Growth:ReferralLinks").GetChildren().Where(x =>
            Guid.TryParse(x["TenantId"], out var id) && id == tenantId && x["ProductCode"] == product).Take(2).ToArray();
        if (matches is not [var rule] || !bool.TryParse(rule["Enabled"], out var enabled) || !enabled
            || !Uri.TryCreate(rule["EntryUrl"], UriKind.Absolute, out var entry)
            || entry.Scheme != Uri.UriSchemeHttps || entry.Host.Length == 0 || entry.UserInfo.Length != 0
            || entry.Query.Length != 0 || entry.Fragment.Length != 0 || entry.AbsoluteUri.Length > 500)
            return null;
        return new(entry.Authority, entry.AbsoluteUri);
    }

    internal bool IsOpen(Guid tenantId, string product) => SiteFor(tenantId, product) is not null;

    private static bool CodeValid(string? text) => text is { Length: CodeLength }
        && text.All(c => char.IsAsciiDigit(c) || c is >= 'a' and <= 'f');

    private static string Hash(string code) => Convert.ToHexStringLower(SHA256.HashData(Encoding.ASCII.GetBytes(code)));

    private Task<IReadOnlyList<ReferralLinkRow>> LatestAsync(string product, PromoterRow owner, CancellationToken token) =>
        store.ListAsync<ReferralLinkRow>(ReferralLinkSql.Latest,
            Args(product, ("ApplicationId", owner.Id), ("UserId", owner.UserId)), token);

    private string? ReadUrl(ReferralLinkRow row, Site site, string product)
    {
        try
        {
            var code = _codes.CreateProtector(row.Id.ToString("D")).Unprotect(row.ProtectedCode);
            return CodeValid(code) ? $"{site.EntryUrl}#referralCode={code}&product={product}" : null;
        }
        catch (CryptographicException)
        {
            // 显示密钥不可用时保留历史，允许按原链接轮换。
            return null;
        }
    }

    private ReferralLink Map(ReferralLinkRow row, PromoterRow owner, Site? site, string product)
    {
        var status = row.RevokedAtUtc is not null ? "Revoked" : row.ExpiresAtUtc <= clock.UtcNow ? "Expired"
            : site is not null && row.ApprovalVersion == owner.Version ? "Active" : "Unavailable";
        var url = status == "Active" && site is not null ? ReadUrl(row, site, product) : null;
        return new(row.Id, row.ChannelNo, row.Version, status == "Active" && url is null ? "Unavailable" : status,
            url, row.ExpiresAtUtc);
    }

    internal async Task<Result<ReferralLinkPage>> MineAsync(ProductActor actor, CancellationToken token)
    {
        var product = actor.Access.ProductCode;
        var owner = await promoters.OwnApplicationAsync(actor, token).ConfigureAwait(false);
        if (owner is null)
            return actor.StillAdmitted() ? Result<ReferralLinkPage>.Success(new([], null)) : Promoters.Denied<ReferralLinkPage>();
        var rows = await LatestAsync(product, owner, token).ConfigureAwait(false);
        var current = await promoters.OwnApplicationAsync(actor, token).ConfigureAwait(false);
        if (!actor.StillAdmitted() || current is null || current.Id != owner.Id)
            return Promoters.Denied<ReferralLinkPage>();
        var site = promoters.IsApproved(actor.Access, current) ? SiteFor(actor.Access.TenantId, product) : null;
        return Result<ReferralLinkPage>.Success(new(rows.Select(row => Map(row, current, site, product)).ToArray(),
            site is not null ? ids.NewId() : null));
    }

    internal async Task<Result<ReferralLink>> IssueAsync(ProductActor actor, IssueReferralLink input, CancellationToken token)
    {
        if (input.RequestId == Guid.Empty || input.PreviousId == Guid.Empty || input.ChannelNo is < 1 or > 10)
            return Invalid<ReferralLink>();
        var access = actor.Access;
        var product = access.ProductCode;
        var site = SiteFor(access.TenantId, product);
        var owner = await promoters.OwnApplicationAsync(actor, token).ConfigureAwait(false);
        if (owner is null || site is null || !promoters.IsApproved(access, owner))
            return Promoters.Denied<ReferralLink>();

        Task<ReferralLinkRow?> FindRequestAsync(CancellationToken ct) => store.FindAsync<ReferralLinkRow>(ReferralLinkSql.ByKey,
            Args(product, ("RequestId", input.RequestId)), ct);
        async Task<Result<ReferralLink>> ReplayAsync(ReferralLinkRow row, CancellationToken ct)
        {
            if (row.ApplicationId != owner.Id || row.UserId != owner.UserId || row.ChannelNo != input.ChannelNo
                || (row.Version == 1) != (input.PreviousId is null))
                return Changed<ReferralLink>();

            if (input.PreviousId is Guid previous)
            {
                var prior = await store.FindAsync<ReferralLinkRow>(ReferralLinkSql.ById,
                    Args(product, ("Id", previous), ("UserId", owner.UserId)), ct).ConfigureAwait(false);
                if (prior is null || prior.ApplicationId != owner.Id || prior.ChannelNo != row.ChannelNo || prior.Version != row.Version - 1)
                    return Changed<ReferralLink>();
            }

            var latest = (await LatestAsync(product, owner, ct).ConfigureAwait(false)).SingleOrDefault(x => x.ChannelNo == row.ChannelNo);
            var current = await promoters.OwnApplicationAsync(actor, ct).ConfigureAwait(false);
            return latest is not null && latest.Id == row.Id && current is not null && current.Id == owner.Id
                && actor.StillAdmitted() && SiteFor(access.TenantId, product) == site && promoters.IsApproved(access, current)
                ? Result<ReferralLink>.Success(Map(latest, current, site, product)) : Changed<ReferralLink>();
        }

        try
        {
            return await transaction.ExecuteResultAsync(async ct =>
            {
                var existing = await FindRequestAsync(ct).ConfigureAwait(false);
                if (existing is not null)
                    return await ReplayAsync(existing, ct).ConfigureAwait(false);
                var last = (await LatestAsync(product, owner, ct).ConfigureAwait(false)).SingleOrDefault(x => x.ChannelNo == input.ChannelNo);
                if (input.PreviousId != last?.Id || last?.Version == int.MaxValue)
                    return Changed<ReferralLink>();

                var id = ids.NewId();
                var code = RandomNumberGenerator.GetHexString(CodeLength, lowercase: true);
                var now = clock.UtcNow;
                var row = new ReferralLinkRow(id, owner.Id, owner.UserId, input.ChannelNo, (last?.Version ?? 0) + 1, owner.Version,
                    input.RequestId, _codes.CreateProtector(id.ToString("D")).Protect(code), now, now.AddDays(30), null);
                var saved = await store.WriteAsync(ReferralLinkSql.Insert, Args(product, ("Id", row.Id), ("UserId", row.UserId),
                    ("ApplicationId", row.ApplicationId), ("ChannelNo", row.ChannelNo), ("Version", row.Version),
                    ("ApprovalVersion", row.ApprovalVersion), ("RequestId", row.RequestId), ("CodeHash", Hash(code)),
                    ("ProtectedCode", row.ProtectedCode), ("CreatedAtUtc", row.CreatedAtUtc), ("ExpiresAtUtc", row.ExpiresAtUtc)), ct)
                    .ConfigureAwait(false);
                return saved && actor.StillAdmitted() && SiteFor(access.TenantId, product) == site && promoters.IsApproved(access, owner)
                    ? Result<ReferralLink>.Success(Map(row, owner, site, product)) : Changed<ReferralLink>();
            }, token).ConfigureAwait(false);
        }
        catch (DataCommandException ex) when (ex.Kind is DataCommandFailureKind.UniqueConstraint or DataCommandFailureKind.Deadlock)
        {
            var existing = await FindRequestAsync(token).ConfigureAwait(false);
            return existing is null ? Changed<ReferralLink>() : await ReplayAsync(existing, token).ConfigureAwait(false);
        }
    }

    internal async Task<Result<ReferralLink>> RevokeAsync(ProductActor actor, Guid id, CancellationToken token)
    {
        if (id == Guid.Empty)
            return Invalid<ReferralLink>();
        var product = actor.Access.ProductCode;
        var owner = await promoters.OwnApplicationAsync(actor, token).ConfigureAwait(false);
        if (owner is null)
            return Missing<ReferralLink>();
        return await transaction.ExecuteResultAsync(async ct =>
        {
            // 旧版本撤销只作用于原链接，不影响并发签发的新版本。
            await store.WriteAsync(ReferralLinkSql.Revoke, Args(product, ("Id", id), ("UserId", owner.UserId), ("NowUtc", clock.UtcNow)), ct)
                .ConfigureAwait(false);
            var row = await store.FindAsync<ReferralLinkRow>(ReferralLinkSql.ById,
                Args(product, ("Id", id), ("UserId", owner.UserId)), ct).ConfigureAwait(false);
            return row is not null && row.ApplicationId == owner.Id && row.RevokedAtUtc is not null && actor.StillAdmitted()
                ? Result<ReferralLink>.Success(Map(row, owner, null, product)) : Missing<ReferralLink>();
        }, token).ConfigureAwait(false);
    }

    internal async Task<Result<ReferralLinkPreview>> PreviewAsync(string authority, PreviewReferralLink input, CancellationToken token)
    {
        var link = await ResolveVisitAsync(authority, input, token).ConfigureAwait(false);
        return link is null ? Missing<ReferralLinkPreview>() : Result<ReferralLinkPreview>.Success(new(link.ChannelNo));
    }

    internal Task<ReferralLinkEvidence?> ResolveVisitAsync(string authority, PreviewReferralLink input, CancellationToken token)
    {
        if (!CodeValid(input.Code) || input.ProductCode is not { Length: > 0 and <= 48 }
            || input.ProductCode.Any(c => !char.IsAsciiLetterLower(c) && !char.IsAsciiDigit(c) && c != '-')
            || tenant.Id is not Guid tenantId)
            return Task.FromResult<ReferralLinkEvidence?>(null);
        var site = SiteFor(tenantId, input.ProductCode);
        if (site is null || !site.Authority.Equals(authority, StringComparison.OrdinalIgnoreCase))
            return Task.FromResult<ReferralLinkEvidence?>(null);
        return ResolveAsync(tenantId, input.ProductCode, site, ReferralLinkSql.Resolve,
            Args(input.ProductCode, ("CodeHash", Hash(input.Code)), ("NowUtc", clock.UtcNow)), token);
    }

    internal Task<ReferralLinkEvidence?> ResolveLinkAsync(string product, Guid id, CancellationToken token)
    {
        if (tenant.Id is not Guid tenantId || SiteFor(tenantId, product) is not { } site)
            return Task.FromResult<ReferralLinkEvidence?>(null);
        return ResolveAsync(tenantId, product, site, ReferralLinkSql.ResolveId,
            Args(product, ("Id", id), ("NowUtc", clock.UtcNow)), token);
    }

    private async Task<ReferralLinkEvidence?> ResolveAsync(Guid tenantId, string product, Site site, SqlStatement sql,
        Dictionary<string, object?> args, CancellationToken token)
    {
        var row = await store.FindAsync<ReferralLookup>(sql, args, token).ConfigureAwait(false);
        if (row is null)
            return null;
        var scopes = products.MaintenanceScopes().Where(x => x.TenantId == tenantId && x.ProductCode == product).Take(2).ToArray();
        if (scopes is not [var access] || !access.Users.Contains(row.UserId)
            || await members.FindActiveTenantMemberAsync(row.UserId, token).ConfigureAwait(false) is null)
            return null;
        var approval = await promoters.FindApprovalAsync(product, row.ApplicationId, token).ConfigureAwait(false);
        if (approval is null || approval.Version != row.ApprovalVersion || approval.UserId != row.UserId
            || !promoters.IsApproved(access, approval) || site != SiteFor(tenantId, product))
            return null;

        // 资格与成员验证期间可能发生轮换。用途变更前重新读取当前链接版本。
        args["NowUtc"] = clock.UtcNow;
        var latest = await store.FindAsync<ReferralLookup>(sql, args, token).ConfigureAwait(false);
        return latest?.Id == row.Id ? new(row.Id, row.ApplicationId, row.UserId, approval.ParticipantId, row.ChannelNo) : null;
    }
}
