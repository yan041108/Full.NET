using Microsoft.Extensions.Configuration;

namespace Full.NET.Modules.Notifications.Domain;

/// <summary>登记和投递共享同一账号归属来源。每次从当前配置读取，撤销后不再信任历史登记。</summary>
internal static class NotificationVerifiedAccount
{
    internal static bool Matches(IConfiguration configuration, string scope, Guid versionId, Guid userId, string account)
    {
        var expected = configuration[$"Notifications:VerifiedAccounts:{scope}:{versionId:N}:{userId:N}"];
        return !string.IsNullOrWhiteSpace(expected) && string.Equals(expected, account, StringComparison.Ordinal);
    }
}
