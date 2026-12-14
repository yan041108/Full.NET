using Full.NET.Data.Abstractions;

namespace Full.NET.Modules.Notifications.Features.SendIdentityChallenge;

/// <summary>为身份挑战邮件读取 Host 启用的 SMTP 配置的最新已发布版本，不选取租户配置或草稿版本。</summary>
/// <remarks>有多个符合条件的配置时，按创建时间和标识选取第一条，避免选择随查询计划变化。</remarks>
internal static class IdentityChallengeDeliverySql
{
    /// <summary>SQL Server 使用 TOP 限制结果数量。</summary>
    public static readonly SqlStatement FindFirstHostSmtpProfileVersionSqlServer = new(
        "notifications.identity_challenge.find_first_host_smtp_profile_version.sql_server",
        """
        SELECT TOP (1) pv.Id, pv.ProfileId, pv.VersionNumber, pv.ProviderTypeKey, pv.AdapterVersion,
               pv.NonSecretConfigJson, pv.SecretReference, pv.ContentHash, pv.PublishedById, pv.PublishedAtUtc
        FROM fn_notifications_provider_profile AS profile
        INNER JOIN fn_notifications_provider_profile_version AS pv
            ON pv.Id = profile.LatestPublishedVersionId
        WHERE profile.TenantScopeKey = 'host'
          AND profile.ProviderTypeKey = 'email.smtp'
          AND profile.IsEnabled = 1
        ORDER BY profile.CreatedAtUtc, profile.Id
        """,
        SqlDataScope.Global);

    /// <summary>MySQL 使用 LIMIT 限制结果数量，保持与 SQL Server 相同的选择顺序。</summary>
    public static readonly SqlStatement FindFirstHostSmtpProfileVersionMySql = new(
        "notifications.identity_challenge.find_first_host_smtp_profile_version.mysql",
        """
        SELECT pv.Id, pv.ProfileId, pv.VersionNumber, pv.ProviderTypeKey, pv.AdapterVersion,
               pv.NonSecretConfigJson, pv.SecretReference, pv.ContentHash, pv.PublishedById, pv.PublishedAtUtc
        FROM fn_notifications_provider_profile AS profile
        INNER JOIN fn_notifications_provider_profile_version AS pv
            ON pv.Id = profile.LatestPublishedVersionId
        WHERE profile.TenantScopeKey = 'host'
          AND profile.ProviderTypeKey = 'email.smtp'
          AND profile.IsEnabled = 1
        ORDER BY profile.CreatedAtUtc, profile.Id
        LIMIT 1
        """,
        SqlDataScope.Global);
}
