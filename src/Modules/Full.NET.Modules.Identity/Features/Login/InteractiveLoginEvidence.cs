using Full.NET.Abstractions.Tenancy;
using Full.NET.Abstractions.Time;
using Full.NET.Data.Abstractions;
using Full.NET.Modules.Identity.Contracts;

namespace Full.NET.Modules.Identity.Features.Login;

/// <summary>认证发生在 Host，只有当前激活租户与已认证用户匹配时才允许读取最小凭证。</summary>
internal sealed class InteractiveLoginEvidence(IQueryExecutor queries, ICurrentTenant tenant, IClock clock)
    : IInteractiveLoginEvidence
{
    private static readonly SqlStatement Find = new("identity.find_interactive_login", """
        SELECT InteractiveLoginId AS Id, CreatedAtUtc AS OccurredAtUtc
        FROM fn_identity_refresh_session
        WHERE Id = @SessionId AND UserId = @UserId AND ActiveTenantId = @ActiveTenantId
          AND ClientId = @ClientId AND ExpiresAtUtc > @NowUtc
          AND ConsumedAtUtc IS NULL AND RevokedAtUtc IS NULL AND InteractiveLoginId IS NOT NULL
          AND CreatedAtUtc >= @FromUtc AND CreatedAtUtc <= @NowUtc
        """, SqlDataScope.Global);

    public Task<InteractiveLogin?> FindAsync(SessionBindingSnapshot binding, string clientId, CancellationToken token)
    {
        if (tenant.Id is not Guid id || id != binding.TenantId || binding.SessionKind != SessionBindingKinds.Refresh
            || string.IsNullOrWhiteSpace(clientId))
            return Task.FromResult<InteractiveLogin?>(null);
        var now = clock.UtcNow;
        return queries.QuerySingleOrDefaultAsync<InteractiveLogin>(Find, new Dictionary<string, object?>
        {
            ["SessionId"] = binding.SessionId, ["UserId"] = binding.UserId, ["ActiveTenantId"] = id,
            ["ClientId"] = clientId, ["NowUtc"] = now, ["FromUtc"] = now.AddMinutes(-10)
        }, token);
    }
}
