using System.Security.Claims;

namespace Full.NET.Realtime.SignalR;

/// <summary>连接分组不能在续期时重新归属；仅允许同一权威会话的令牌轮换。</summary>
internal static class RealtimeAuthenticationRefreshPolicy
{
    internal static bool HasSameIdentity(ClaimsPrincipal previous, ClaimsPrincipal refreshed)
    {
        if (previous.Identity?.IsAuthenticated != true || refreshed.Identity?.IsAuthenticated != true
            || !FullNetNotificationHub.TryResolveGroups(previous, out var oldUser, out _, out var oldTenant, out _)
            || !FullNetNotificationHub.TryResolveGroups(refreshed, out var newUser, out _, out var newTenant, out _)
            || oldUser != newUser || oldTenant != newTenant) return false;
        // 与 Identity 的已签名 Claim 契约一致；不在基础设施反向引用业务模块。
        foreach (var type in new[] { "sid", "fullnet_actor_scope", "fullnet_security_stamp" })
        {
            var oldValues = previous.FindAll(type).ToArray();
            var newValues = refreshed.FindAll(type).ToArray();
            if (oldValues.Length != 1 || newValues.Length != 1 || string.IsNullOrWhiteSpace(oldValues[0].Value)
                || !string.Equals(oldValues[0].Value, newValues[0].Value, StringComparison.Ordinal)) return false;
        }
        return Guid.TryParse(previous.FindFirstValue("sid"), out var session) && session != Guid.Empty;
    }
}
