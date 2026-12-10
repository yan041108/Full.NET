namespace Full.NET.Modules.Identity.Persistence;

/// <summary>
/// 当前用户资料查询只加载响应和登录后账号状态检查所需的字段。
/// </summary>
internal sealed class IdentityProfileRecord
{
    public string Username { get; set; } = string.Empty;

    public string DisplayName { get; set; } = string.Empty;

    public bool IsActive { get; set; }

    public string PreferredLocale { get; set; } = string.Empty;

    public int ProfileVersion { get; set; }

    public bool MustChangePassword { get; set; }

    public DateTimeOffset? PasswordChangedAtUtc { get; set; }
}
