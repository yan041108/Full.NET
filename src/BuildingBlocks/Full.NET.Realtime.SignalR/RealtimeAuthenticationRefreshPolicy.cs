using System.Security.Claims;

namespace Full.NET.Realtime.SignalR;

/// <summary>连接分组不能在续期时重新归属；仅允许同一权威会话的令牌轮换。</summary>
internal static class RealtimeAuthenticationRefreshPolicy
{
    private const string ApplicationSession = "fn:application_session_id";
    private const string CenterSession = "fn:center_session_id";

    internal static bool HasSameIdentity(ClaimsPrincipal previous, ClaimsPrincipal refreshed)
    {
        if (previous.Identity?.IsAuthenticated != true || refreshed.Identity?.IsAuthenticated != true
            || !FullNetNotificationHub.TryResolveGroups(previous, out var oldUser, out _, out var oldTenant, out _)
            || !FullNetNotificationHub.TryResolveGroups(refreshed, out var newUser, out _, out var newTenant, out _)
            || oldUser != newUser || oldTenant != newTenant) return false;
        if (!Matches(previous, refreshed, "fullnet_actor_scope")
            || !Matches(previous, refreshed, "fullnet_security_stamp")) return false;

        // OIDC 的 sid 属于 ID Token。资源令牌必须保留同一应用会话、中心会话和签发方，不能降级成密码会话比较。
        if (HasOidcSession(previous) || HasOidcSession(refreshed))
            return MatchesSessionId(previous, refreshed, ApplicationSession)
                && MatchesSessionId(previous, refreshed, CenterSession)
                && Matches(previous, refreshed, "client_id")
                && Matches(previous, refreshed, "iss");

        return MatchesSessionId(previous, refreshed, "sid");
    }

    private static bool HasOidcSession(ClaimsPrincipal principal)
        => principal.FindFirst(ApplicationSession) is not null || principal.FindFirst(CenterSession) is not null;

    private static bool MatchesSessionId(ClaimsPrincipal previous, ClaimsPrincipal refreshed, string type)
        => Matches(previous, refreshed, type)
            && Guid.TryParse(previous.FindFirstValue(type), out var session) && session != Guid.Empty;

    private static bool Matches(ClaimsPrincipal previous, ClaimsPrincipal refreshed, string type)
        => FullNetNotificationHub.TryGetSingleClaimValue(previous, type, out var oldValue)
            && !string.IsNullOrWhiteSpace(oldValue)
            && FullNetNotificationHub.TryGetSingleClaimValue(refreshed, type, out var newValue)
            && string.Equals(oldValue, newValue, StringComparison.Ordinal);
}
