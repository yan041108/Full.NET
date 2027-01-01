namespace Full.NET.Modules.Identity.Persistence;

/// <summary>仅在写入和使用凭据时读取包含密文的完整记录。</summary>
internal sealed class OAuthProviderRecord : OAuthProviderRow
{
    public string ClientSecretProtected { get; set; } = string.Empty;
}

/// <summary>管理列表与详情共用的无凭据投影。</summary>
internal class OAuthProviderRow
{
    public Guid Id { get; set; }

    public string ProviderKey { get; set; } = string.Empty;

    public string DisplayName { get; set; } = string.Empty;

    public string Authority { get; set; } = string.Empty;

    public string ClientId { get; set; } = string.Empty;

    public string Scopes { get; set; } = string.Empty;

    public string RedirectPath { get; set; } = string.Empty;

    public bool IsEnabled { get; set; }

    public DateTimeOffset CreatedAtUtc { get; set; }

    public DateTimeOffset? UpdatedAtUtc { get; set; }

    public int Version { get; set; }
}
