using Full.NET.Data.Abstractions;

namespace Full.NET.Modules.Organization.Features.ManageTenantUserUnits.Queries;

/// <summary>后台用户机构隶属查询；Host 用户条件、租户和计数筛选必须与列表一致。</summary>
/// <remarks>展示当前用户名；停用用户仍可展示，失效用户关联在分页前排除。唯一关系 Id 保证同排序值下分页稳定。</remarks>
internal static class TenantUserUnitListSql
{
    public static readonly SqlStatement CountSqlServer = new(
        "organization.count_user_units.admin.sql_server",
        """
        SELECT COUNT(1)
        FROM fn_organization_user_unit AS assignment
        INNER JOIN fn_organization_unit AS objectRow
            ON objectRow.Id = assignment.UnitId
           AND objectRow.TenantId = assignment.TenantId
        INNER JOIN fn_identity_user AS hostUser
            ON hostUser.Id = assignment.UserId
           AND hostUser.ScopeKey = 'host'
           AND hostUser.TenantId IS NULL
        WHERE assignment.TenantId = @TenantId
          AND (@UserId IS NULL OR assignment.UserId = @UserId)
          AND (@UnitId IS NULL OR assignment.UnitId = @UnitId)
          AND (@IsActive IS NULL OR assignment.IsActive = @IsActive)
          AND (@UserSearch IS NULL OR LOWER(hostUser.Username) LIKE LOWER(@UserSearch) ESCAPE '!' OR LOWER(hostUser.DisplayName) LIKE LOWER(@UserSearch) ESCAPE '!')
          AND (@UnitSearch IS NULL OR LOWER(objectRow.Code) LIKE LOWER(@UnitSearch) ESCAPE '!' OR LOWER(objectRow.Name) LIKE LOWER(@UnitSearch) ESCAPE '!')
          AND (@Unrestricted = 1 OR EXISTS (
              SELECT 1 FROM OPENJSON(@VisibleUnitIds) WITH (Id uniqueidentifier '$') AS visibleUnit
              WHERE visibleUnit.Id = assignment.UnitId))
        """,
        SqlDataScope.TenantRequired,
        SqlTenantBinding.CurrentTenantId);

    public static readonly SqlStatement ListSqlServer = new(
        "organization.list_user_units.admin.sql_server",
        """
        SELECT assignment.Id, assignment.UserId, hostUser.Username, hostUser.DisplayName,
               assignment.UnitId, objectRow.Code AS UnitCode, objectRow.Name AS UnitName,
               assignment.IsPrimary, assignment.IsActive,
               assignment.CreatedAtUtc, assignment.UpdatedAtUtc, assignment.Version
        FROM fn_organization_user_unit AS assignment
        INNER JOIN fn_organization_unit AS objectRow
            ON objectRow.Id = assignment.UnitId
           AND objectRow.TenantId = assignment.TenantId
        INNER JOIN fn_identity_user AS hostUser
            ON hostUser.Id = assignment.UserId
           AND hostUser.ScopeKey = 'host'
           AND hostUser.TenantId IS NULL
        WHERE assignment.TenantId = @TenantId
          AND (@UserId IS NULL OR assignment.UserId = @UserId)
          AND (@UnitId IS NULL OR assignment.UnitId = @UnitId)
          AND (@IsActive IS NULL OR assignment.IsActive = @IsActive)
          AND (@UserSearch IS NULL OR LOWER(hostUser.Username) LIKE LOWER(@UserSearch) ESCAPE '!' OR LOWER(hostUser.DisplayName) LIKE LOWER(@UserSearch) ESCAPE '!')
          AND (@UnitSearch IS NULL OR LOWER(objectRow.Code) LIKE LOWER(@UnitSearch) ESCAPE '!' OR LOWER(objectRow.Name) LIKE LOWER(@UnitSearch) ESCAPE '!')
          AND (@Unrestricted = 1 OR EXISTS (
              SELECT 1 FROM OPENJSON(@VisibleUnitIds) WITH (Id uniqueidentifier '$') AS visibleUnit
              WHERE visibleUnit.Id = assignment.UnitId))
        ORDER BY assignment.IsPrimary DESC, objectRow.DisplayOrder, objectRow.Code, assignment.Id
        OFFSET @Offset ROWS FETCH NEXT @PageSize ROWS ONLY
        """,
        SqlDataScope.TenantRequired,
        SqlTenantBinding.CurrentTenantId);

    public static readonly SqlStatement CountMySql = new(
        "organization.count_user_units.admin.mysql",
        """
        SELECT COUNT(1)
        FROM fn_organization_user_unit AS assignment
        INNER JOIN fn_organization_unit AS objectRow
            ON objectRow.Id = assignment.UnitId
           AND objectRow.TenantId = assignment.TenantId
        INNER JOIN fn_identity_user AS hostUser
            ON hostUser.Id = assignment.UserId
           AND hostUser.ScopeKey = 'host'
           AND hostUser.TenantId IS NULL
        WHERE assignment.TenantId = @TenantId
          AND (@UserId IS NULL OR assignment.UserId = @UserId)
          AND (@UnitId IS NULL OR assignment.UnitId = @UnitId)
          AND (@IsActive IS NULL OR assignment.IsActive = @IsActive)
          AND (@UserSearch IS NULL OR LOWER(hostUser.Username) LIKE LOWER(@UserSearch) ESCAPE '!' OR LOWER(hostUser.DisplayName) LIKE LOWER(@UserSearch) ESCAPE '!')
          AND (@UnitSearch IS NULL OR LOWER(objectRow.Code) LIKE LOWER(@UnitSearch) ESCAPE '!' OR LOWER(objectRow.Name) LIKE LOWER(@UnitSearch) ESCAPE '!')
          AND (@Unrestricted = 1 OR EXISTS (
              SELECT 1 FROM JSON_TABLE(@VisibleUnitIds, '$[*]' COLUMNS (Id VARCHAR(36) PATH '$')) AS visibleUnit
              WHERE UNHEX(REPLACE(visibleUnit.Id, '-', '')) = assignment.UnitId))
        """,
        SqlDataScope.TenantRequired,
        SqlTenantBinding.CurrentTenantId);

    public static readonly SqlStatement ListMySql = new(
        "organization.list_user_units.admin.mysql",
        """
        SELECT assignment.Id, assignment.UserId, hostUser.Username, hostUser.DisplayName,
               assignment.UnitId, objectRow.Code AS UnitCode, objectRow.Name AS UnitName,
               assignment.IsPrimary, assignment.IsActive,
               assignment.CreatedAtUtc, assignment.UpdatedAtUtc, assignment.Version
        FROM fn_organization_user_unit AS assignment
        INNER JOIN fn_organization_unit AS objectRow
            ON objectRow.Id = assignment.UnitId
           AND objectRow.TenantId = assignment.TenantId
        INNER JOIN fn_identity_user AS hostUser
            ON hostUser.Id = assignment.UserId
           AND hostUser.ScopeKey = 'host'
           AND hostUser.TenantId IS NULL
        WHERE assignment.TenantId = @TenantId
          AND (@UserId IS NULL OR assignment.UserId = @UserId)
          AND (@UnitId IS NULL OR assignment.UnitId = @UnitId)
          AND (@IsActive IS NULL OR assignment.IsActive = @IsActive)
          AND (@UserSearch IS NULL OR LOWER(hostUser.Username) LIKE LOWER(@UserSearch) ESCAPE '!' OR LOWER(hostUser.DisplayName) LIKE LOWER(@UserSearch) ESCAPE '!')
          AND (@UnitSearch IS NULL OR LOWER(objectRow.Code) LIKE LOWER(@UnitSearch) ESCAPE '!' OR LOWER(objectRow.Name) LIKE LOWER(@UnitSearch) ESCAPE '!')
          AND (@Unrestricted = 1 OR EXISTS (
              SELECT 1 FROM JSON_TABLE(@VisibleUnitIds, '$[*]' COLUMNS (Id VARCHAR(36) PATH '$')) AS visibleUnit
              WHERE UNHEX(REPLACE(visibleUnit.Id, '-', '')) = assignment.UnitId))
        ORDER BY assignment.IsPrimary DESC, objectRow.DisplayOrder, objectRow.Code, assignment.Id
        LIMIT @PageSize OFFSET @Offset
        """,
        SqlDataScope.TenantRequired,
        SqlTenantBinding.CurrentTenantId);

    // 两库按完整机构键约束 Identity 展示数据，计数和分页始终使用相同范围。
    public static readonly SqlStatement CountDistributed = new(
        "organization.count_user_units.admin.distributed",
        """
        SELECT COUNT(1)
        FROM fn_organization_user_unit AS assignment
        INNER JOIN fn_organization_unit AS objectRow
            ON objectRow.Id = assignment.UnitId
           AND objectRow.TenantId = assignment.TenantId
        INNER JOIN fn_identity_user AS hostUser
            ON hostUser.Id = assignment.UserId
           AND hostUser.ScopeKey = 'host'
           AND hostUser.TenantId IS NULL
        WHERE assignment.TenantId = @TenantId
          AND (@UserId IS NULL OR assignment.UserId = @UserId)
          AND (@UnitId IS NULL OR assignment.UnitId = @UnitId)
          AND (@IsActive IS NULL OR assignment.IsActive = @IsActive)
          AND (@UserSearch IS NULL OR LOWER(hostUser.Username) LIKE LOWER(@UserSearch) ESCAPE '!' OR LOWER(hostUser.DisplayName) LIKE LOWER(@UserSearch) ESCAPE '!')
          AND (@UnitSearch IS NULL OR LOWER(objectRow.Code) LIKE LOWER(@UnitSearch) ESCAPE '!' OR LOWER(objectRow.Name) LIKE LOWER(@UnitSearch) ESCAPE '!')
          AND (@Unrestricted = 1 OR FIND_IN_SET(HEX(assignment.UnitId), @VisibleUnitIds) > 0)
        """,
        SqlDataScope.TenantRequired,
        SqlTenantBinding.CurrentTenantId);

    public static readonly SqlStatement ListDistributed = new(
        "organization.list_user_units.admin.distributed",
        """
        SELECT assignment.Id, assignment.UserId, hostUser.Username, hostUser.DisplayName,
               assignment.UnitId, objectRow.Code AS UnitCode, objectRow.Name AS UnitName,
               assignment.IsPrimary, assignment.IsActive,
               assignment.CreatedAtUtc, assignment.UpdatedAtUtc, assignment.Version
        FROM fn_organization_user_unit AS assignment
        INNER JOIN fn_organization_unit AS objectRow
            ON objectRow.Id = assignment.UnitId
           AND objectRow.TenantId = assignment.TenantId
        INNER JOIN fn_identity_user AS hostUser
            ON hostUser.Id = assignment.UserId
           AND hostUser.ScopeKey = 'host'
           AND hostUser.TenantId IS NULL
        WHERE assignment.TenantId = @TenantId
          AND (@UserId IS NULL OR assignment.UserId = @UserId)
          AND (@UnitId IS NULL OR assignment.UnitId = @UnitId)
          AND (@IsActive IS NULL OR assignment.IsActive = @IsActive)
          AND (@UserSearch IS NULL OR LOWER(hostUser.Username) LIKE LOWER(@UserSearch) ESCAPE '!' OR LOWER(hostUser.DisplayName) LIKE LOWER(@UserSearch) ESCAPE '!')
          AND (@UnitSearch IS NULL OR LOWER(objectRow.Code) LIKE LOWER(@UnitSearch) ESCAPE '!' OR LOWER(objectRow.Name) LIKE LOWER(@UnitSearch) ESCAPE '!')
          AND (@Unrestricted = 1 OR FIND_IN_SET(HEX(assignment.UnitId), @VisibleUnitIds) > 0)
        ORDER BY assignment.IsPrimary DESC, objectRow.DisplayOrder, objectRow.Code, assignment.Id
        LIMIT @PageSize OFFSET @Offset
        """,
        SqlDataScope.TenantRequired,
        SqlTenantBinding.CurrentTenantId);
}
