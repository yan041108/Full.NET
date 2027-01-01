using Full.NET.Data.Abstractions;

namespace Full.NET.Modules.Tenancy.Persistence;

/// <summary>Host 套餐目录及租户分配数量的参数化 SQL。</summary>
/// <remarks>分配数量统计套餐关联的租户，不表示当前有多少订阅处于有效账期。</remarks>
internal static class TenantPackageSql
{
    public static readonly SqlStatement InsertReceipt = new(
        "tenancy.tenant_package.insert_receipt",
        """
        INSERT INTO fn_tenancy_package_receipt
            (Id, ActorId, RequestId, PackageId, Code, Name, Description, IsActive, Version, AssignedTenantCount, CreatedAtUtc)
        VALUES
            (@Id, @ActorId, @RequestId, @PackageId, @Code, @Name, @Description, @IsActive, @Version, @AssignedTenantCount, @CreatedAtUtc)
        """,
        SqlDataScope.HostOnly);

    public static readonly SqlStatement FindReceipt = new(
        "tenancy.tenant_package.find_receipt",
        """
        SELECT PackageId AS Id, Code, Name, Description, IsActive, Version, AssignedTenantCount
        FROM fn_tenancy_package_receipt
        WHERE ActorId = @ActorId AND RequestId = @RequestId
        """,
        SqlDataScope.HostOnly);

    public static readonly SqlStatement CountCommittedReceipt = new(
        "tenancy.tenant_package.count_committed_receipt",
        """
        SELECT COUNT(1) FROM fn_tenancy_package_receipt
        WHERE Id = @Id AND RequestId = @RequestId
          AND PackageId = @PackageId AND Version = @Version
        """,
        SqlDataScope.HostOnly);

    public static readonly SqlStatement CountHostPackages = new(
        "tenancy.count_host_tenant_packages",
        """
        SELECT COUNT(1)
        FROM fn_tenancy_tenant_package
        """,
        SqlDataScope.HostOnly);

    public static readonly SqlStatement ListHostPackagesSqlServer = new(
        "tenancy.list_host_tenant_packages.sql_server",
        """
        SELECT package.Id,
               package.Code,
               package.Name,
               package.Description,
               package.IsActive,
               package.Version,
               CAST((
                   SELECT COUNT(1)
                   FROM fn_tenancy_tenant tenant
                   WHERE tenant.TenantPackageId = package.Id
               ) AS BIGINT) AS AssignedTenantCount
        FROM fn_tenancy_tenant_package package
        ORDER BY package.Name, package.Code, package.Id
        OFFSET @Offset ROWS FETCH NEXT @PageSize ROWS ONLY
        """,
        SqlDataScope.HostOnly);

    // 显式指定 64 位计数，避免 Oracle 将无精度的 COUNT 返回为 decimal 而无法匹配记录构造函数。
    public static readonly SqlStatement ListHostPackagesMySql = new(
        "tenancy.list_host_tenant_packages.mysql",
        """
        SELECT package.Id,
               package.Code,
               package.Name,
               package.Description,
               package.IsActive,
               package.Version,
               CAST((
                   SELECT COUNT(1)
                   FROM fn_tenancy_tenant tenant
                   WHERE tenant.TenantPackageId = package.Id
               ) AS SIGNED) AS AssignedTenantCount
        FROM fn_tenancy_tenant_package package
        ORDER BY package.Name, package.Code, package.Id
        LIMIT @PageSize OFFSET @Offset
        """,
        SqlDataScope.HostOnly);

    public static readonly SqlStatement FindPackageById = new(
        "tenancy.tenant_package.find_package_by_id",
        """
        SELECT Id, Code, Name, Description, IsActive, Version
        FROM fn_tenancy_tenant_package
        WHERE Id = @PackageId
        """,
        SqlDataScope.HostOnly);

    public static readonly SqlStatement FindByIdSqlServer = new(
        "tenancy.tenant_package.find_by_id.sql_server",
        """
        SELECT package.Id,
               package.Code,
               package.Name,
               package.Description,
               package.IsActive,
               package.Version,
               CAST((
                   SELECT COUNT(1)
                   FROM fn_tenancy_tenant tenant
                   WHERE tenant.TenantPackageId = package.Id
               ) AS BIGINT) AS AssignedTenantCount
        FROM fn_tenancy_tenant_package package
        WHERE package.Id = @PackageId
        """,
        SqlDataScope.HostOnly);

    public static readonly SqlStatement FindByIdMySql = new(
        "tenancy.tenant_package.find_by_id.mysql",
        """
        SELECT package.Id,
               package.Code,
               package.Name,
               package.Description,
               package.IsActive,
               package.Version,
               CAST((
                   SELECT COUNT(1)
                   FROM fn_tenancy_tenant tenant
                   WHERE tenant.TenantPackageId = package.Id
               ) AS SIGNED) AS AssignedTenantCount
        FROM fn_tenancy_tenant_package package
        WHERE package.Id = @PackageId
        """,
        SqlDataScope.HostOnly);

    public static readonly SqlStatement FindByCode = new(
        "tenancy.tenant_package.find_by_code",
        """
        SELECT Id, Code, Name, Description, IsActive, Version
        FROM fn_tenancy_tenant_package
        WHERE Code = @Code
        """,
        SqlDataScope.HostOnly);

    public static readonly SqlStatement Insert = new(
        "tenancy.tenant_package.insert",
        """
        INSERT INTO fn_tenancy_tenant_package
            (Id, Code, Name, Description, IsActive, CreatedAtUtc, Version)
        VALUES
            (@Id, @Code, @Name, @Description, @IsActive, @CreatedAtUtc, @Version)
        """,
        SqlDataScope.HostOnly);

    public static readonly SqlStatement UpdateHostPackage = new(
        "tenancy.tenant_package.update",
        """
        UPDATE fn_tenancy_tenant_package
        SET Name = @Name,
            Description = @Description,
            UpdatedAtUtc = @UpdatedAtUtc,
            Version = Version + 1
        WHERE Id = @PackageId
          AND Version = @Version
        """,
        SqlDataScope.HostOnly);

    public static readonly SqlStatement DisableHostPackage = new(
        "tenancy.tenant_package.disable",
        """
        UPDATE fn_tenancy_tenant_package
        SET IsActive = 0,
            UpdatedAtUtc = @UpdatedAtUtc,
            Version = Version + 1
        WHERE Id = @PackageId
          AND IsActive = 1
        """,
        SqlDataScope.HostOnly);

    public static readonly SqlStatement CountAssignedTenants = new(
        "tenancy.tenant_package.count_assigned_tenants",
        """
        SELECT COUNT(1)
        FROM fn_tenancy_tenant
        WHERE TenantPackageId = @PackageId
        """,
        SqlDataScope.HostOnly);    public static readonly SqlStatement CountHostPackagesFiltered = new(
        "tenancy.counthostpackages.filtered",
        CountHostPackages.Text + " WHERE (@Code IS NULL OR Code LIKE @Code ESCAPE '!') AND (@Name IS NULL OR Name LIKE @Name ESCAPE '!') AND (@Status IS NULL OR (@Status = 'active' AND IsActive = 1) OR (@Status = 'inactive' AND IsActive = 0))", CountHostPackages.Scope, CountHostPackages.TenantBinding);
    public static readonly SqlStatement ListHostPackagesSqlServerFiltered = new(
        "tenancy.listhostpackagessqlserver.filtered",
        ListHostPackagesSqlServer.Text.Replace("ORDER BY", " WHERE (@Code IS NULL OR package.Code LIKE @Code ESCAPE '!') AND (@Name IS NULL OR package.Name LIKE @Name ESCAPE '!') AND (@Status IS NULL OR (@Status = 'active' AND package.IsActive = 1) OR (@Status = 'inactive' AND package.IsActive = 0)) ORDER BY", StringComparison.Ordinal),
        ListHostPackagesSqlServer.Scope, ListHostPackagesSqlServer.TenantBinding);
    public static readonly SqlStatement ListHostPackagesMySqlFiltered = new(
        "tenancy.listhostpackagesmysql.filtered",
        ListHostPackagesMySql.Text.Replace("ORDER BY", " WHERE (@Code IS NULL OR package.Code LIKE @Code ESCAPE '!') AND (@Name IS NULL OR package.Name LIKE @Name ESCAPE '!') AND (@Status IS NULL OR (@Status = 'active' AND package.IsActive = 1) OR (@Status = 'inactive' AND package.IsActive = 0)) ORDER BY", StringComparison.Ordinal),
        ListHostPackagesMySql.Scope, ListHostPackagesMySql.TenantBinding);

}
