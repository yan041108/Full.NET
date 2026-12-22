using Full.NET.Data.Abstractions;

namespace Full.NET.Modules.Tenancy.Persistence;

/// <summary>
/// 租户模块 Dapper 语句；Global 查询只服务准入、种子幂等与已授权切换，业务 CRUD 仍走租户或 Host 作用域。
/// </summary>
internal static class TenantSql
{
    /// <summary>仅供当前租户档案绑定；可信上下文覆盖参数，不允许读取其他租户。</summary>
    public static readonly SqlStatement FindCurrentPrintingProfile = new(
        "tenancy.printing.find_current_profile",
        """
        SELECT Id, Identifier, Name, Domain, IsActive, Version, DefaultLocale
        FROM fn_tenancy_tenant
        WHERE Id = @TenantId AND IsActive = 1
        """, SqlDataScope.TenantRequired, SqlTenantBinding.CurrentTenantId);

    public static readonly SqlStatement FindByIdentifier = new(
        "tenancy.find_by_identifier",
        """
        SELECT COUNT(*)
        FROM fn_tenancy_tenant
        WHERE Identifier = @Identifier
        """,
        SqlDataScope.Global);

    // Seeder 只在 Migrator 的可信宿主上下文使用该 Global 查询，并以自然键判断幂等状态。
    public static readonly SqlStatement FindSummaryByIdentifier = new(
        "tenancy.tenant.find_summary_by_identifier",
        """
        SELECT Id, Identifier, Name, Domain, IsActive, Version
        FROM fn_tenancy_tenant
        WHERE Identifier = @Identifier
        """,
        SqlDataScope.Global);

    public static readonly SqlStatement CountByDomain = new(
        "tenancy.count_by_domain",
        """
        SELECT COUNT(*)
        FROM fn_tenancy_tenant
        WHERE Domain = @Domain
        """,
        SqlDataScope.Global);

    public static readonly SqlStatement FindByDomain = new(
        "tenancy.find_by_domain",
        """
        SELECT Id, Identifier, Name, Domain, IsActive, Version, DefaultLocale
        FROM fn_tenancy_tenant
        WHERE Domain = @Domain
        """,
        SqlDataScope.Global);

    // 显式 ID 的全局权威查询用于建立租户准入上下文及已授权的上下文切换；不能用于绕过业务权限。
    public static readonly SqlStatement FindById = new(
        "tenancy.find_by_explicit_id",
        """
        SELECT Id, Identifier, Name, Domain, IsActive, Version, DefaultLocale
        FROM fn_tenancy_tenant
        WHERE Id = @TenantId
        """,
        SqlDataScope.Global);

    // 标量编码与 TenantActivityState 对齐；缺行使用默认的 Inactive，不能推断为 Closed。
    public static readonly SqlStatement FindActivityById = new(
        "tenancy.find_activity_by_id",
        """
        SELECT CASE WHEN LifecycleStatus = 'Closed' THEN 2 WHEN IsActive = 1 THEN 1 ELSE 0 END
        FROM fn_tenancy_tenant
        WHERE Id = @TenantId
        """,
        SqlDataScope.Global);

    public static readonly SqlStatement GetAvailable = new(
        "tenancy.get_available_for_host_administrator",
        """
        SELECT Id, Identifier, Name, Domain, IsActive, Version, DefaultLocale
        FROM fn_tenancy_tenant
        WHERE IsActive = 1
        ORDER BY Name, Identifier, Id
        """,
        SqlDataScope.Global);

    /// <summary>Migrator 种子在可信 Host 上下文枚举活动租户，不复用后台切换目录的排序。</summary>
    public static readonly SqlStatement ListActiveForIdentitySeed = new(
        "tenancy.list_active_tenants_for_identity_seed",
        """
        SELECT Id, Identifier, Name
        FROM fn_tenancy_tenant
        WHERE IsActive = 1
        ORDER BY Identifier, Id
        """,
        SqlDataScope.Global);

    /// <summary>安全关键批量准入只读取显式Id，不复用后台可用租户全目录。</summary>
    public static readonly SqlStatement FindActiveByIds = new("tenancy.find_active_by_explicit_ids", """
        SELECT Id, Identifier, Name, Domain, IsActive, Version, DefaultLocale
        FROM fn_tenancy_tenant WHERE Id IN @TenantIds AND IsActive=1
        """, SqlDataScope.Global);

    public static readonly SqlStatement Insert = new(
        "tenancy.insert",
        """
        INSERT INTO fn_tenancy_tenant
            (Id, Identifier, Name, Domain, IsActive, CreatedAtUtc, Version, DefaultLocale, TenantPackageId,
             LifecycleStatus, ProvisioningStatus, ProvisioningStep)
        VALUES
            (@Id, @Identifier, @Name, @Domain, @IsActive, @CreatedAtUtc, @Version, @DefaultLocale, @TenantPackageId,
             @LifecycleStatus, @ProvisioningStatus, @ProvisioningStep)
        """,
        SqlDataScope.HostOnly);

    public static readonly SqlStatement GetCurrent = new(
        "tenancy.get_current",
        """
        SELECT Id, Identifier, Name, Domain, IsActive, Version, DefaultLocale
        FROM fn_tenancy_tenant
        WHERE Id = @TenantId AND IsActive = 1
        """,
        SqlDataScope.TenantRequired,
        SqlTenantBinding.CurrentTenantId);

    public static readonly SqlStatement CountHostTenants = new(
        "tenancy.count_host_tenants",
        """
        SELECT COUNT(1)
        FROM fn_tenancy_tenant
        """,
        SqlDataScope.HostOnly);

    public static readonly SqlStatement ListHostTenantsSqlServer = new(
        "tenancy.list_host_tenants.sql_server",
        """
        SELECT tenant.Id,
               tenant.Identifier,
               tenant.Name,
               tenant.Domain,
               tenant.IsActive,
               tenant.Version,
               tenant.DefaultLocale,
               tenant.TenantPackageId,
               package.Code AS TenantPackageCode,
               package.Name AS TenantPackageName,
               tenant.LifecycleStatus,
               tenant.OwnerUserId,
               tenant.ProvisioningStatus,
               tenant.ProvisioningStep
        FROM fn_tenancy_tenant AS tenant
        LEFT JOIN fn_tenancy_tenant_package AS package
            ON package.Id = tenant.TenantPackageId
        ORDER BY tenant.Name, tenant.Identifier, tenant.Id
        OFFSET @Offset ROWS FETCH NEXT @PageSize ROWS ONLY
        """,
        SqlDataScope.HostOnly);

    public static readonly SqlStatement ListHostTenantsMySql = new(
        "tenancy.list_host_tenants.mysql",
        """
        SELECT tenant.Id,
               tenant.Identifier,
               tenant.Name,
               tenant.Domain,
               tenant.IsActive,
               tenant.Version,
               tenant.DefaultLocale,
               tenant.TenantPackageId,
               package.Code AS TenantPackageCode,
               package.Name AS TenantPackageName,
               tenant.LifecycleStatus,
               tenant.OwnerUserId,
               tenant.ProvisioningStatus,
               tenant.ProvisioningStep
        FROM fn_tenancy_tenant AS tenant
        LEFT JOIN fn_tenancy_tenant_package AS package
            ON package.Id = tenant.TenantPackageId
        ORDER BY tenant.Name, tenant.Identifier, tenant.Id
        LIMIT @PageSize OFFSET @Offset
        """,
        SqlDataScope.HostOnly);

    public static readonly SqlStatement FindHostTenantById = new(
        "tenancy.find_host_tenant_by_id",
        """
        SELECT tenant.Id,
               tenant.Identifier,
               tenant.Name,
               tenant.Domain,
               tenant.IsActive,
               tenant.Version,
               tenant.DefaultLocale,
               tenant.TenantPackageId,
               package.Code AS TenantPackageCode,
               package.Name AS TenantPackageName,
               tenant.LifecycleStatus,
               tenant.OwnerUserId,
               tenant.ProvisioningStatus,
               tenant.ProvisioningStep
        FROM fn_tenancy_tenant AS tenant
        LEFT JOIN fn_tenancy_tenant_package AS package
            ON package.Id = tenant.TenantPackageId
        WHERE tenant.Id = @TenantId
        """,
        SqlDataScope.HostOnly);

    public static readonly SqlStatement AssignHostTenantPackage = new(
        "tenancy.assign_host_tenant_package",
        """
        UPDATE fn_tenancy_tenant
        SET TenantPackageId = @TenantPackageId,
            UpdatedAtUtc = @UpdatedAtUtc,
            Version = Version + 1
        WHERE Id = @TenantId
          AND Version = @Version
        """,
        SqlDataScope.HostOnly);

    public static readonly SqlStatement CountActiveTenants = new(
        "tenancy.count_active_tenants",
        """
        SELECT COUNT(1)
        FROM fn_tenancy_tenant
        WHERE IsActive = 1
        """,
        SqlDataScope.HostOnly);

    public static readonly SqlStatement UpdateHostTenantName = new(
        "tenancy.update_host_tenant_name",
        """
        UPDATE fn_tenancy_tenant
        SET Name = @Name,
            UpdatedAtUtc = @UpdatedAtUtc,
            Version = Version + 1
        WHERE Id = @TenantId
          AND Version = @Version
        """,
        SqlDataScope.HostOnly);

    public static readonly SqlStatement DisableHostTenant = new(
        "tenancy.disable_host_tenant",
        """
        UPDATE fn_tenancy_tenant
        SET IsActive = 0,
            UpdatedAtUtc = @UpdatedAtUtc,
            Version = Version + 1
        WHERE Id = @TenantId
          AND IsActive = 1
        """,
        SqlDataScope.HostOnly);

    public static readonly SqlStatement EnableHostTenant = new(
        "tenancy.enable_host_tenant",
        """
        UPDATE fn_tenancy_tenant
        SET IsActive = 1,
            UpdatedAtUtc = @UpdatedAtUtc,
            Version = Version + 1
        WHERE Id = @TenantId
          AND IsActive = 0
          AND LifecycleStatus = 'Active'
          AND ProvisioningStatus = 'Completed'
        """,
        SqlDataScope.HostOnly);

    public static readonly SqlStatement FindTenantBrandingById = new(
        "tenancy.tenant_branding.find_by_id",
        """
        SELECT Id AS TenantId,
               SystemTitle,
               LogoFileId,
               ContactPhone,
               ContactEmail,
               ContactAddress,
               Copyright,
               Version,
               LogoClaimKey
        FROM fn_tenancy_tenant
        WHERE Id = @TenantId
        """,
        SqlDataScope.HostOnly);

    /// <summary>Host 后台按有限主体集合一次权威读取 Logo 绑定，避免代际对账逐条跨模块调用。</summary>
    public static readonly SqlStatement FindTenantBrandingByIds = new(
        "tenancy.tenant_branding.find_by_ids",
        """
        SELECT Id AS TenantId, SystemTitle, LogoFileId, ContactPhone, ContactEmail,
               ContactAddress, Copyright, Version, LogoClaimKey
        FROM fn_tenancy_tenant
        WHERE Id IN @TenantIds
        """,
        SqlDataScope.HostOnly);

    public static readonly SqlStatement FindTenantBrandingCurrent = new(
        "tenancy.tenant_branding.find_current",
        """
        SELECT Id AS TenantId,
               SystemTitle,
               LogoFileId,
               ContactPhone,
               ContactEmail,
               ContactAddress,
               Copyright,
               Version,
               LogoClaimKey
        FROM fn_tenancy_tenant
        WHERE Id = @TenantId
        """,
        SqlDataScope.TenantRequired,
        SqlTenantBinding.CurrentTenantId);

    public static readonly SqlStatement UpdateTenantBranding = new(
        "tenancy.tenant_branding.update",
        """
        UPDATE fn_tenancy_tenant
        SET SystemTitle = @SystemTitle,
            ContactPhone = @ContactPhone,
            ContactEmail = @ContactEmail,
            ContactAddress = @ContactAddress,
            Copyright = @Copyright,
            UpdatedAtUtc = @UpdatedAtUtc,
            Version = Version + 1
        WHERE Id = @TenantId
          AND Version = @Version
        """,
        SqlDataScope.HostOnly);

    public static readonly SqlStatement UpdateTenantBrandingCurrent = new(
        "tenancy.tenant_branding.update_current",
        """
        UPDATE fn_tenancy_tenant
        SET SystemTitle = @SystemTitle,
            ContactPhone = @ContactPhone,
            ContactEmail = @ContactEmail,
            ContactAddress = @ContactAddress,
            Copyright = @Copyright,
            UpdatedAtUtc = @UpdatedAtUtc,
            Version = Version + 1
        WHERE Id = @TenantId
          AND Version = @Version
        """,
        SqlDataScope.TenantRequired,
        SqlTenantBinding.CurrentTenantId);

    public static readonly SqlStatement UpdateTenantLogo = new(
        "tenancy.tenant_branding.update_logo",
        """
        UPDATE fn_tenancy_tenant
        SET LogoFileId = @LogoFileId,
            LogoClaimKey = @ClaimKey,
            UpdatedAtUtc = @UpdatedAtUtc,
            Version = Version + 1
        WHERE Id = @TenantId
          AND Version = @Version
        """,
        SqlDataScope.HostOnly);

    public static readonly SqlStatement UpdateTenantLogoCurrent = new(
        "tenancy.tenant_branding.update_logo_current",
        """
        UPDATE fn_tenancy_tenant
        SET LogoFileId = @LogoFileId,
            LogoClaimKey = @ClaimKey,
            UpdatedAtUtc = @UpdatedAtUtc,
            Version = Version + 1
        WHERE Id = @TenantId
          AND Version = @Version
        """,
        SqlDataScope.TenantRequired,
        SqlTenantBinding.CurrentTenantId);

    public static readonly SqlStatement ClearTenantLogo = new(
        "tenancy.tenant_branding.clear_logo",
        """
        UPDATE fn_tenancy_tenant
        SET LogoFileId = NULL,
            LogoClaimKey = NULL,
            UpdatedAtUtc = @UpdatedAtUtc,
            Version = Version + 1
        WHERE Id = @TenantId
          AND LogoFileId = @FileId
          AND Version = @Version
        """,
        SqlDataScope.HostOnly);

    public static readonly SqlStatement ClearTenantLogoCurrent = new(
        "tenancy.tenant_branding.clear_logo_current",
        """
        UPDATE fn_tenancy_tenant
        SET LogoFileId = NULL,
            LogoClaimKey = NULL,
            UpdatedAtUtc = @UpdatedAtUtc,
            Version = Version + 1
        WHERE Id = @TenantId
          AND LogoFileId = @FileId
          AND Version = @Version
        """,
        SqlDataScope.TenantRequired,
        SqlTenantBinding.CurrentTenantId);

    public static readonly SqlStatement TenantLogoExists = new(
        "tenancy.tenant_branding.logo_exists",
        """
        SELECT CASE
            WHEN EXISTS (
                SELECT 1
                FROM fn_tenancy_tenant
                WHERE Id = @TenantId
                  AND LogoFileId = @FileId)
            THEN 1
            ELSE 0
        END
        """,
        SqlDataScope.Global);

    public static readonly SqlStatement IsTenantLogoReferenced = new(
        "tenancy.tenant_branding.is_logo_referenced",
        """
        SELECT CASE
            WHEN EXISTS (
                SELECT 1
                FROM fn_tenancy_tenant
                WHERE LogoFileId = @FileId)
            THEN 1
            ELSE 0
        END
        """,
        SqlDataScope.Global);

    public static readonly SqlStatement CompleteIdentityProvisioning = new(
        "tenancy.complete_identity_provisioning",
        """
        UPDATE fn_tenancy_tenant
        SET ProvisioningStatus = 'Completed',
            ProvisioningStep = NULL,
            IsActive = 1,
            UpdatedAtUtc = @UpdatedAtUtc,
            Version = Version + 1
        WHERE Id = @TenantId AND IsActive = 0 AND LifecycleStatus = 'Active'
          AND ProvisioningStatus = 'InProgress' AND ProvisioningStep = 'InitializingIdentity'
        """,
        SqlDataScope.HostOnly);

    public static readonly SqlStatement UpdateLifecycleStatus = new(
        "tenancy.update_lifecycle_status",
        """
        UPDATE fn_tenancy_tenant
        SET LifecycleStatus = @LifecycleStatus,
            IsActive = @IsActive,
            UpdatedAtUtc = @UpdatedAtUtc,
            Version = Version + 1
        WHERE Id = @TenantId
          AND Version = @Version
        """,
        SqlDataScope.HostOnly);

    public static readonly SqlStatement CountHostTenantsFiltered = new(
        "tenancy.counthosttenants.filtered",
        CountHostTenants.Text + " WHERE (@Identifier IS NULL OR Identifier LIKE @Identifier ESCAPE '!') AND (@Name IS NULL OR Name LIKE @Name ESCAPE '!') AND (@Domain IS NULL OR Domain LIKE @Domain ESCAPE '!') AND (@Status IS NULL OR (@Status = 'active' AND IsActive = 1) OR (@Status = 'inactive' AND IsActive = 0))", CountHostTenants.Scope, CountHostTenants.TenantBinding);
    public static readonly SqlStatement ListHostTenantsSqlServerFiltered = new(
        "tenancy.listhosttenantssqlserver.filtered",
        ListHostTenantsSqlServer.Text.Replace("ORDER BY", " WHERE (@Identifier IS NULL OR tenant.Identifier LIKE @Identifier ESCAPE '!') AND (@Name IS NULL OR tenant.Name LIKE @Name ESCAPE '!') AND (@Domain IS NULL OR tenant.Domain LIKE @Domain ESCAPE '!') AND (@Status IS NULL OR (@Status = 'active' AND tenant.IsActive = 1) OR (@Status = 'inactive' AND tenant.IsActive = 0)) ORDER BY", StringComparison.Ordinal),
        ListHostTenantsSqlServer.Scope, ListHostTenantsSqlServer.TenantBinding);
    public static readonly SqlStatement ListHostTenantsMySqlFiltered = new(
        "tenancy.listhosttenantsmysql.filtered",
        ListHostTenantsMySql.Text.Replace("ORDER BY", " WHERE (@Identifier IS NULL OR tenant.Identifier LIKE @Identifier ESCAPE '!') AND (@Name IS NULL OR tenant.Name LIKE @Name ESCAPE '!') AND (@Domain IS NULL OR tenant.Domain LIKE @Domain ESCAPE '!') AND (@Status IS NULL OR (@Status = 'active' AND tenant.IsActive = 1) OR (@Status = 'inactive' AND tenant.IsActive = 0)) ORDER BY", StringComparison.Ordinal),
        ListHostTenantsMySql.Scope, ListHostTenantsMySql.TenantBinding);
}
