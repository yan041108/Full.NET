namespace Full.NET.Modules.Identity.Persistence;

/// <summary>仅在写入和使用凭据时读取包含密文的完整记录。</summary>
internal sealed class LdapConnectionRecord : LdapConnectionRow
{
    public string BindPasswordProtected { get; set; } = string.Empty;
}

/// <summary>管理列表与详情共用的无凭据投影。</summary>
internal class LdapConnectionRow
{
    public Guid Id { get; set; }

    public Guid? TenantId { get; set; }

    public string Name { get; set; } = string.Empty;

    public string Host { get; set; } = string.Empty;

    public int Port { get; set; }

    public bool UseTls { get; set; }

    public string BaseDn { get; set; } = string.Empty;

    public string BindDn { get; set; } = string.Empty;

    public string UserSearchFilter { get; set; } = string.Empty;

    public string UserAccountAttribute { get; set; } = string.Empty;

    public string? EmployeeIdAttribute { get; set; }

    public string? DepartmentCodeAttribute { get; set; }

    public string SyncSearchBaseDn { get; set; } = string.Empty;

    public bool IsEnabled { get; set; }

    public DateTimeOffset CreatedAtUtc { get; set; }

    public DateTimeOffset? UpdatedAtUtc { get; set; }

    public int Version { get; set; }
}
