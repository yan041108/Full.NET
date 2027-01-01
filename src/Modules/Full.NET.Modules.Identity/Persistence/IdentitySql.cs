// Identity 模块核心 SQL 文本；用户、角色与权限等表的显式语句集合。
using Full.NET.Data.Abstractions;

namespace Full.NET.Modules.Identity.Persistence;

internal static class IdentitySql
{
    public static readonly SqlStatement FindUserByScopeAndUsername = new(
        "identity.find_user_by_scope_and_username",
        """
        SELECT Id, TenantId, ScopeKey, Username, NormalizedUsername, DisplayName,
               PasswordHash, IsActive, FailedLoginCount, LockoutEndUtc,
               SecurityStamp, CreatedAtUtc, UpdatedAtUtc, Version,
               PreferredLocale, ProfileVersion, AccountType,
               MustChangePassword, PasswordChangedAtUtc, RetiredAtUtc
        FROM fn_identity_user
        WHERE ScopeKey = @ScopeKey AND NormalizedUsername = @NormalizedUsername
        """,
        SqlDataScope.HostOnly);

    public static readonly SqlStatement FindHostUserById = new(
        "identity.find_host_user_by_id",
        """
        SELECT Id, TenantId, ScopeKey, Username, NormalizedUsername, DisplayName,
               PasswordHash, IsActive, FailedLoginCount, LockoutEndUtc,
               SecurityStamp, CreatedAtUtc, UpdatedAtUtc, Version,
               PreferredLocale, ProfileVersion, AccountType,
               MustChangePassword, PasswordChangedAtUtc, RetiredAtUtc
        FROM fn_identity_user
        WHERE Id = @UserId AND ScopeKey = 'host' AND TenantId IS NULL
        """,
        // Global：供租户上下文中的 IHostUserDirectory 校验；SQL 仍限定 Host 行。
        SqlDataScope.Global);

    public static readonly SqlStatement ListHostUsersByIds = new(
        "identity.list_host_users_by_ids",
        """
        SELECT Id, Username, DisplayName, PreferredLocale
        FROM fn_identity_user
        WHERE Id IN @UserIds
          AND ScopeKey = 'host'
          AND TenantId IS NULL
        """,
        // Global：跨模块读取发生在租户上下文内，SQL 自身仍精确限制为 Host 用户。
        SqlDataScope.Global);

    public static readonly SqlStatement CountActiveHostUserSelections = new(
        "identity.count_active_host_user_selections",
        """
        SELECT COUNT(1)
        FROM fn_identity_user
        WHERE ScopeKey = 'host'
          AND TenantId IS NULL
          AND IsActive = 1
        """,
        // Global：租户业务只能读取显式限定为 Host 且活动的候选用户。
        SqlDataScope.Global);

    public static readonly SqlStatement ListActiveHostUserSelectionsSqlServer = new(
        "identity.list_active_host_user_selections.sql_server",
        """
        SELECT Id, Username, DisplayName, PreferredLocale
        FROM fn_identity_user
        WHERE ScopeKey = 'host'
          AND TenantId IS NULL
          AND IsActive = 1
        ORDER BY NormalizedUsername
        OFFSET @Offset ROWS FETCH NEXT @PageSize ROWS ONLY
        """,
        SqlDataScope.Global);

    public static readonly SqlStatement ListActiveHostUserSelectionsMySql = new(
        "identity.list_active_host_user_selections.my_sql",
        """
        SELECT Id, Username, DisplayName, PreferredLocale
        FROM fn_identity_user
        WHERE ScopeKey = 'host'
          AND TenantId IS NULL
          AND IsActive = 1
        ORDER BY NormalizedUsername
        LIMIT @PageSize OFFSET @Offset
        """,
        SqlDataScope.Global);

    public static readonly SqlStatement ListActiveHostUserSelectionsByIds = new(
        "identity.list_active_host_user_selections_by_ids",
        """
        SELECT Id, Username, DisplayName, PreferredLocale
        FROM fn_identity_user
        WHERE Id IN @UserIds
          AND ScopeKey = 'host'
          AND TenantId IS NULL
          AND IsActive = 1
        ORDER BY NormalizedUsername, Id
        """,
        SqlDataScope.Global);

    public static readonly SqlStatement CountActiveTenantUserSelections = new(
        "identity.count_active_tenant_user_selections",
        """
        SELECT COUNT(1)
        FROM fn_identity_user AS identityUser
        WHERE identityUser.IsActive = 1
          AND
          (
              (identityUser.TenantId = @TenantId
               AND identityUser.ScopeKey = @TenantScopeKey)
              OR
              (
                  identityUser.TenantId IS NULL
                  AND identityUser.ScopeKey = 'host'
                  AND EXISTS
                  (
                      SELECT 1
                      FROM fn_identity_user_role AS userRole
                      INNER JOIN fn_identity_role AS roleObject
                          ON roleObject.Id = userRole.RoleId
                      WHERE userRole.UserId = identityUser.Id
                        AND roleObject.TenantId = @TenantId
                        AND roleObject.ScopeKey = @TenantScopeKey
                        AND roleObject.IsActive = 1
                  )
              )
          )
        """,
        // TenantRequired 让执行器使用当前可信租户覆盖同名参数，调用方不能借 Contract 跨租户枚举。
        SqlDataScope.TenantRequired,
        SqlTenantBinding.CurrentTenantId);

    public static readonly SqlStatement ListActiveTenantUserSelectionsSqlServer = new(
        "identity.list_active_tenant_user_selections.sql_server",
        """
        SELECT identityUser.Id, identityUser.Username, identityUser.DisplayName, identityUser.PreferredLocale
        FROM fn_identity_user AS identityUser
        WHERE identityUser.IsActive = 1
          AND
          (
              (identityUser.TenantId = @TenantId
               AND identityUser.ScopeKey = @TenantScopeKey)
              OR
              (
                  identityUser.TenantId IS NULL
                  AND identityUser.ScopeKey = 'host'
                  AND EXISTS
                  (
                      SELECT 1
                      FROM fn_identity_user_role AS userRole
                      INNER JOIN fn_identity_role AS roleObject
                          ON roleObject.Id = userRole.RoleId
                      WHERE userRole.UserId = identityUser.Id
                        AND roleObject.TenantId = @TenantId
                        AND roleObject.ScopeKey = @TenantScopeKey
                        AND roleObject.IsActive = 1
                  )
              )
          )
        ORDER BY identityUser.NormalizedUsername, identityUser.Id
        OFFSET @Offset ROWS FETCH NEXT @PageSize ROWS ONLY
        """,
        SqlDataScope.TenantRequired,
        SqlTenantBinding.CurrentTenantId);

    public static readonly SqlStatement ListActiveTenantUserSelectionsMySql = new(
        "identity.list_active_tenant_user_selections.my_sql",
        """
        SELECT identityUser.Id, identityUser.Username, identityUser.DisplayName, identityUser.PreferredLocale
        FROM fn_identity_user AS identityUser
        WHERE identityUser.IsActive = 1
          AND
          (
              (identityUser.TenantId = @TenantId
               AND identityUser.ScopeKey = @TenantScopeKey)
              OR
              (
                  identityUser.TenantId IS NULL
                  AND identityUser.ScopeKey = 'host'
                  AND EXISTS
                  (
                      SELECT 1
                      FROM fn_identity_user_role AS userRole
                      INNER JOIN fn_identity_role AS roleObject
                          ON roleObject.Id = userRole.RoleId
                      WHERE userRole.UserId = identityUser.Id
                        AND roleObject.TenantId = @TenantId
                        AND roleObject.ScopeKey = @TenantScopeKey
                        AND roleObject.IsActive = 1
                  )
              )
          )
        ORDER BY identityUser.NormalizedUsername, identityUser.Id
        LIMIT @PageSize OFFSET @Offset
        """,
        SqlDataScope.TenantRequired,
        SqlTenantBinding.CurrentTenantId);

    public static readonly SqlStatement ListActiveTenantUserSelectionsByIds = new(
        "identity.list_active_tenant_user_selections_by_ids",
        """
        SELECT identityUser.Id, identityUser.Username, identityUser.DisplayName, identityUser.PreferredLocale
        FROM fn_identity_user AS identityUser
        WHERE identityUser.Id IN @UserIds
          AND identityUser.IsActive = 1
          AND
          (
              (identityUser.TenantId = @TenantId
               AND identityUser.ScopeKey = @TenantScopeKey)
              OR
              (
                  identityUser.TenantId IS NULL
                  AND identityUser.ScopeKey = 'host'
                  AND EXISTS
                  (
                      SELECT 1
                      FROM fn_identity_user_role AS userRole
                      INNER JOIN fn_identity_role AS roleObject
                          ON roleObject.Id = userRole.RoleId
                      WHERE userRole.UserId = identityUser.Id
                        AND roleObject.TenantId = @TenantId
                        AND roleObject.ScopeKey = @TenantScopeKey
                        AND roleObject.IsActive = 1
                  )
              )
          )
        ORDER BY identityUser.NormalizedUsername, identityUser.Id
        """,
        SqlDataScope.TenantRequired,
        SqlTenantBinding.CurrentTenantId);

    public static readonly SqlStatement CountHostTenantUserSelections = new(
        "identity.count_host_tenant_user_selections",
        """
        SELECT COUNT(1)
        FROM fn_identity_user AS identityUser
        WHERE identityUser.IsActive = 1
          AND
          (
              (identityUser.TenantId = @TenantId
               AND identityUser.ScopeKey = @TenantScopeKey)
              OR
              (
                  identityUser.TenantId IS NULL
                  AND identityUser.ScopeKey = 'host'
                  AND EXISTS
                  (
                      SELECT 1
                      FROM fn_identity_user_role AS userRole
                      INNER JOIN fn_identity_role AS roleObject
                          ON roleObject.Id = userRole.RoleId
                      WHERE userRole.UserId = identityUser.Id
                        AND roleObject.TenantId = @TenantId
                        AND roleObject.ScopeKey = @TenantScopeKey
                        AND roleObject.IsActive = 1
                  )
              )
          )
        """,
        SqlDataScope.HostOnly);

    public static readonly SqlStatement ListHostTenantUserSelectionsSqlServer = new(
        "identity.list_host_tenant_user_selections.sql_server",
        """
        SELECT identityUser.Id,
               identityUser.Username,
               identityUser.DisplayName,
               identityUser.AccountType,
               identityUser.IsActive,
               identityUser.PreferredLocale
        FROM fn_identity_user AS identityUser
        WHERE identityUser.IsActive = 1
          AND
          (
              (identityUser.TenantId = @TenantId
               AND identityUser.ScopeKey = @TenantScopeKey)
              OR
              (
                  identityUser.TenantId IS NULL
                  AND identityUser.ScopeKey = 'host'
                  AND EXISTS
                  (
                      SELECT 1
                      FROM fn_identity_user_role AS userRole
                      INNER JOIN fn_identity_role AS roleObject
                          ON roleObject.Id = userRole.RoleId
                      WHERE userRole.UserId = identityUser.Id
                        AND roleObject.TenantId = @TenantId
                        AND roleObject.ScopeKey = @TenantScopeKey
                        AND roleObject.IsActive = 1
                  )
              )
          )
        ORDER BY identityUser.NormalizedUsername, identityUser.Id
        OFFSET @Offset ROWS FETCH NEXT @PageSize ROWS ONLY
        """,
        SqlDataScope.HostOnly);

    public static readonly SqlStatement ListHostTenantUserSelectionsMySql = new(
        "identity.list_host_tenant_user_selections.my_sql",
        """
        SELECT identityUser.Id,
               identityUser.Username,
               identityUser.DisplayName,
               identityUser.AccountType,
               identityUser.IsActive,
               identityUser.PreferredLocale
        FROM fn_identity_user AS identityUser
        WHERE identityUser.IsActive = 1
          AND
          (
              (identityUser.TenantId = @TenantId
               AND identityUser.ScopeKey = @TenantScopeKey)
              OR
              (
                  identityUser.TenantId IS NULL
                  AND identityUser.ScopeKey = 'host'
                  AND EXISTS
                  (
                      SELECT 1
                      FROM fn_identity_user_role AS userRole
                      INNER JOIN fn_identity_role AS roleObject
                          ON roleObject.Id = userRole.RoleId
                      WHERE userRole.UserId = identityUser.Id
                        AND roleObject.TenantId = @TenantId
                        AND roleObject.ScopeKey = @TenantScopeKey
                        AND roleObject.IsActive = 1
                  )
              )
          )
        ORDER BY identityUser.NormalizedUsername, identityUser.Id
        LIMIT @PageSize OFFSET @Offset
        """,
        SqlDataScope.HostOnly);

    public static readonly SqlStatement CountHostTenantAdministratorSelections = new(
        "identity.count_host_tenant_administrator_selections",
        """
        SELECT COUNT(1)
        FROM fn_identity_user AS identityUser
        WHERE identityUser.IsActive = 1
          AND identityUser.AccountType = 'sys_admin'
          AND
          (
              (identityUser.TenantId = @TenantId
               AND identityUser.ScopeKey = @TenantScopeKey)
              OR
              (
                  identityUser.TenantId IS NULL
                  AND identityUser.ScopeKey = 'host'
                  AND EXISTS
                  (
                      SELECT 1
                      FROM fn_identity_user_role AS userRole
                      INNER JOIN fn_identity_role AS roleObject
                          ON roleObject.Id = userRole.RoleId
                      WHERE userRole.UserId = identityUser.Id
                        AND roleObject.TenantId = @TenantId
                        AND roleObject.ScopeKey = @TenantScopeKey
                        AND roleObject.IsActive = 1
                  )
              )
          )
        """,
        SqlDataScope.HostOnly);

    public static readonly SqlStatement ListHostTenantAdministratorSelectionsSqlServer = new(
        "identity.list_host_tenant_administrator_selections.sql_server",
        """
        SELECT identityUser.Id,
               identityUser.Username,
               identityUser.DisplayName,
               identityUser.AccountType,
               identityUser.IsActive,
               identityUser.PreferredLocale
        FROM fn_identity_user AS identityUser
        WHERE identityUser.IsActive = 1
          AND identityUser.AccountType = 'sys_admin'
          AND
          (
              (identityUser.TenantId = @TenantId
               AND identityUser.ScopeKey = @TenantScopeKey)
              OR
              (
                  identityUser.TenantId IS NULL
                  AND identityUser.ScopeKey = 'host'
                  AND EXISTS
                  (
                      SELECT 1
                      FROM fn_identity_user_role AS userRole
                      INNER JOIN fn_identity_role AS roleObject
                          ON roleObject.Id = userRole.RoleId
                      WHERE userRole.UserId = identityUser.Id
                        AND roleObject.TenantId = @TenantId
                        AND roleObject.ScopeKey = @TenantScopeKey
                        AND roleObject.IsActive = 1
                  )
              )
          )
        ORDER BY identityUser.NormalizedUsername, identityUser.Id
        OFFSET @Offset ROWS FETCH NEXT @PageSize ROWS ONLY
        """,
        SqlDataScope.HostOnly);

    public static readonly SqlStatement ListHostTenantAdministratorSelectionsMySql = new(
        "identity.list_host_tenant_administrator_selections.my_sql",
        """
        SELECT identityUser.Id,
               identityUser.Username,
               identityUser.DisplayName,
               identityUser.AccountType,
               identityUser.IsActive,
               identityUser.PreferredLocale
        FROM fn_identity_user AS identityUser
        WHERE identityUser.IsActive = 1
          AND identityUser.AccountType = 'sys_admin'
          AND
          (
              (identityUser.TenantId = @TenantId
               AND identityUser.ScopeKey = @TenantScopeKey)
              OR
              (
                  identityUser.TenantId IS NULL
                  AND identityUser.ScopeKey = 'host'
                  AND EXISTS
                  (
                      SELECT 1
                      FROM fn_identity_user_role AS userRole
                      INNER JOIN fn_identity_role AS roleObject
                          ON roleObject.Id = userRole.RoleId
                      WHERE userRole.UserId = identityUser.Id
                        AND roleObject.TenantId = @TenantId
                        AND roleObject.ScopeKey = @TenantScopeKey
                        AND roleObject.IsActive = 1
                  )
              )
          )
        ORDER BY identityUser.NormalizedUsername, identityUser.Id
        LIMIT @PageSize OFFSET @Offset
        """,
        SqlDataScope.HostOnly);

    /// <remarks>
    /// 新建行的 <c>LockoutEndUtc</c> 与 <c>UpdatedAtUtc</c> 使用 SQL 字面量 NULL。Native AOT 下未标注 DbType 的空参数
    /// 在 SQL Server 上会被推断为 nvarchar，无法写入 datetimeoffset。
    /// </remarks>
    public static readonly SqlStatement InsertUser = new(
        "identity.insert_user",
        """
        INSERT INTO fn_identity_user
            (Id, TenantId, ScopeKey, Username, NormalizedUsername, DisplayName,
             PasswordHash, IsActive, FailedLoginCount, LockoutEndUtc,
             SecurityStamp, CreatedAtUtc, UpdatedAtUtc, Version,
             PreferredLocale, ProfileVersion, AccountType,
             MustChangePassword, PasswordChangedAtUtc)
        VALUES
            (@Id, @TenantId, @ScopeKey, @Username, @NormalizedUsername, @DisplayName,
             @PasswordHash, @IsActive, @FailedLoginCount, NULL,
             @SecurityStamp, @CreatedAtUtc, NULL, @Version,
             @PreferredLocale, @ProfileVersion, @AccountType,
             @MustChangePassword, @PasswordChangedAtUtc)
        """,
        SqlDataScope.HostOnly);

    public static readonly SqlStatement CountHostUsers = new(
        "identity.count_host_users",
        """
        SELECT COUNT(1)
        FROM fn_identity_user
        WHERE ScopeKey = 'host' AND TenantId IS NULL
        """,
        SqlDataScope.HostOnly);

    /// <summary>统计活动 Host 用户总数，供公告受众估算等跨模块只读场景使用。</summary>
    public static readonly SqlStatement CountActiveHostUsers = new(
        "identity.count_active_host_users",
        """
        SELECT COUNT(1)
        FROM fn_identity_user
        WHERE ScopeKey = 'host'
          AND TenantId IS NULL
          AND IsActive = 1
        """,
        SqlDataScope.HostOnly);

    public static readonly SqlStatement ListHostUsersSqlServer = new(
        "identity.list_host_users.sql_server",
        """
        SELECT Id, Username, DisplayName, AccountType, IsActive, CreatedAtUtc, UpdatedAtUtc, RetiredAtUtc, Version
        FROM fn_identity_user
        WHERE ScopeKey = 'host' AND TenantId IS NULL
        ORDER BY NormalizedUsername
        OFFSET @Offset ROWS FETCH NEXT @PageSize ROWS ONLY
        """,
        SqlDataScope.HostOnly);

    public static readonly SqlStatement ListHostUsersMySql = new(
        "identity.list_host_users.mysql",
        """
        SELECT Id, Username, DisplayName, AccountType, IsActive, CreatedAtUtc, UpdatedAtUtc, RetiredAtUtc, Version
        FROM fn_identity_user
        WHERE ScopeKey = 'host' AND TenantId IS NULL
        ORDER BY NormalizedUsername
        LIMIT @PageSize OFFSET @Offset
        """,
        SqlDataScope.HostOnly);

    public static readonly SqlStatement DisableHostUser = new(
        "identity.disable_host_user",
        """
        UPDATE fn_identity_user
        SET IsActive = 0,
            SecurityStamp = @SecurityStamp,
            UpdatedAtUtc = @UpdatedAtUtc,
            Version = Version + 1
        WHERE Id = @UserId
          AND ScopeKey = 'host'
          AND TenantId IS NULL
          AND IsActive = 1
        """,
        SqlDataScope.HostOnly);

    public static readonly SqlStatement EnableHostUser = new(
        "identity.enable_host_user",
        """
        UPDATE fn_identity_user
        SET IsActive = 1,
            UpdatedAtUtc = @UpdatedAtUtc,
            Version = Version + 1
        WHERE Id = @UserId
          AND ScopeKey = 'host'
          AND TenantId IS NULL
          AND IsActive = 0
          AND RetiredAtUtc IS NULL
        """,
        SqlDataScope.HostOnly);

    public static readonly SqlStatement RetireHostUser = new(
        "identity.retire_host_user",
        """
        UPDATE fn_identity_user
        SET IsActive = 0,
            RetiredAtUtc = @RetiredAtUtc,
            SecurityStamp = @SecurityStamp,
            UpdatedAtUtc = @UpdatedAtUtc,
            Version = Version + 1
        WHERE Id = @UserId
          AND ScopeKey = 'host'
          AND TenantId IS NULL
          AND RetiredAtUtc IS NULL
          AND IsActive = 1
        """,
        SqlDataScope.HostOnly);

    public static readonly SqlStatement ClearHostUserLoginLockout = new(
        "identity.clear_host_user_login_lockout",
        """
        UPDATE fn_identity_user
        SET FailedLoginCount = 0,
            LockoutEndUtc = NULL,
            UpdatedAtUtc = @UpdatedAtUtc,
            Version = Version + 1
        WHERE Id = @UserId
          AND ScopeKey = 'host'
          AND TenantId IS NULL
          AND IsActive = 1
          AND (FailedLoginCount > 0 OR LockoutEndUtc IS NOT NULL)
        """,
        SqlDataScope.HostOnly);

    public static readonly SqlStatement UpdateHostUserDisplayName = new(
        "identity.update_host_user_display_name",
        """
        UPDATE fn_identity_user
        SET DisplayName = @DisplayName,
            AccountType = @AccountType,
            UpdatedAtUtc = @UpdatedAtUtc,
            Version = Version + 1
        WHERE Id = @UserId
          AND ScopeKey = 'host'
          AND TenantId IS NULL
          AND Version = @Version
        """,
        SqlDataScope.HostOnly);

    public static readonly SqlStatement UpdateSelfServiceDisplayName = new(
        "identity.update_self_service_display_name",
        """
        UPDATE fn_identity_user
        SET DisplayName = @DisplayName,
            UpdatedAtUtc = @UpdatedAtUtc,
            Version = Version + 1
        WHERE Id = @UserId
          AND ScopeKey = 'host'
          AND TenantId IS NULL
          AND Version = @Version
        """,
        SqlDataScope.HostOnly);

    public static readonly SqlStatement ResetHostUserPassword = new(
        "identity.reset_host_user_password",
        """
        UPDATE fn_identity_user
        SET PasswordHash = @PasswordHash,
            SecurityStamp = @SecurityStamp,
            FailedLoginCount = 0,
            LockoutEndUtc = NULL,
            MustChangePassword = 1,
            UpdatedAtUtc = @UpdatedAtUtc,
            Version = Version + 1
        WHERE Id = @UserId
          AND ScopeKey = 'host'
          AND TenantId IS NULL
          AND IsActive = 1
        """,
        SqlDataScope.HostOnly);

    public static readonly SqlStatement FindHostRoleById = new(
        "identity.find_host_role_by_id",
        """
        SELECT Id, TenantId, ScopeKey, Code, Name, IsSystem, IsActive,
               IsSuperAdministrator, DataScopeKind, CreatedAtUtc, UpdatedAtUtc, Version
        FROM fn_identity_role
        WHERE Id = @RoleId AND ScopeKey = 'host' AND TenantId IS NULL
        """,
        SqlDataScope.HostOnly);

    public static readonly SqlStatement CountHostRoles = new(
        "identity.count_host_roles",
        """
        SELECT COUNT(1)
        FROM fn_identity_role
        WHERE ScopeKey = 'host' AND TenantId IS NULL
        """,
        SqlDataScope.HostOnly);

    public static readonly SqlStatement ListHostRolesSqlServer = new(
        "identity.list_host_roles.sql_server",
        """
        SELECT Id, Code, Name, IsSystem, IsActive, IsSuperAdministrator,
               DataScopeKind, CreatedAtUtc, UpdatedAtUtc, Version
        FROM fn_identity_role
        WHERE ScopeKey = 'host' AND TenantId IS NULL
        ORDER BY Code
        OFFSET @Offset ROWS FETCH NEXT @PageSize ROWS ONLY
        """,
        SqlDataScope.HostOnly);

    public static readonly SqlStatement ListHostRolesMySql = new(
        "identity.list_host_roles.mysql",
        """
        SELECT Id, Code, Name, IsSystem, IsActive, IsSuperAdministrator,
               DataScopeKind, CreatedAtUtc, UpdatedAtUtc, Version
        FROM fn_identity_role
        WHERE ScopeKey = 'host' AND TenantId IS NULL
        ORDER BY Code
        LIMIT @PageSize OFFSET @Offset
        """,
        SqlDataScope.HostOnly);

    public static readonly SqlStatement UpdateHostRoleName = new(
        "identity.update_host_role_name",
        """
        UPDATE fn_identity_role
        SET Name = @Name,
            UpdatedAtUtc = @UpdatedAtUtc,
            Version = Version + 1
        WHERE Id = @RoleId
          AND ScopeKey = 'host'
          AND TenantId IS NULL
          AND IsSystem = 0
          AND Version = @Version
        """,
        SqlDataScope.HostOnly);

    public static readonly SqlStatement DisableHostRole = new(
        "identity.disable_host_role",
        """
        UPDATE fn_identity_role
        SET IsActive = 0,
            UpdatedAtUtc = @UpdatedAtUtc,
            Version = Version + 1
        WHERE Id = @RoleId
          AND ScopeKey = 'host'
          AND TenantId IS NULL
          AND IsSystem = 0
          AND IsActive = 1
        """,
        SqlDataScope.HostOnly);

    public static readonly SqlStatement EnableHostRole = new(
        "identity.enable_host_role",
        """
        UPDATE fn_identity_role
        SET IsActive = 1,
            UpdatedAtUtc = @UpdatedAtUtc,
            Version = Version + 1
        WHERE Id = @RoleId
          AND ScopeKey = 'host'
          AND TenantId IS NULL
          AND IsSystem = 0
          AND IsSuperAdministrator = 0
          AND IsActive = 0
        """,
        SqlDataScope.HostOnly);

    public static readonly SqlStatement DeleteHostRole = new(
        "identity.delete_host_role",
        """
        DELETE FROM fn_identity_role
        WHERE Id = @RoleId
          AND ScopeKey = 'host'
          AND TenantId IS NULL
          AND IsSystem = 0
          AND IsSuperAdministrator = 0
        """,
        SqlDataScope.HostOnly);

    public static readonly SqlStatement CountHostRoleMembers = new(
        "identity.count_host_role_members",
        """
        SELECT COUNT(1)
        FROM fn_identity_user_role AS userRole
        INNER JOIN fn_identity_user AS identityUser
            ON identityUser.Id = userRole.UserId
        WHERE userRole.RoleId = @RoleId
          AND identityUser.ScopeKey = 'host'
          AND identityUser.TenantId IS NULL
        """,
        SqlDataScope.HostOnly);

    public static readonly SqlStatement ListHostRoleMembersSqlServer = new(
        "identity.list_host_role_members.sql_server",
        """
        SELECT identityUser.Id AS UserId,
               identityUser.Username,
               identityUser.DisplayName,
               identityUser.IsActive
        FROM fn_identity_user_role AS userRole
        INNER JOIN fn_identity_user AS identityUser
            ON identityUser.Id = userRole.UserId
        WHERE userRole.RoleId = @RoleId
          AND identityUser.ScopeKey = 'host'
          AND identityUser.TenantId IS NULL
        ORDER BY identityUser.NormalizedUsername, identityUser.Id
        OFFSET @Offset ROWS FETCH NEXT @PageSize ROWS ONLY
        """,
        SqlDataScope.HostOnly);

    public static readonly SqlStatement ListHostRoleMembersMySql = new(
        "identity.list_host_role_members.mysql",
        """
        SELECT identityUser.Id AS UserId,
               identityUser.Username,
               identityUser.DisplayName,
               identityUser.IsActive
        FROM fn_identity_user_role AS userRole
        INNER JOIN fn_identity_user AS identityUser
            ON identityUser.Id = userRole.UserId
        WHERE userRole.RoleId = @RoleId
          AND identityUser.ScopeKey = 'host'
          AND identityUser.TenantId IS NULL
        ORDER BY identityUser.NormalizedUsername, identityUser.Id
        LIMIT @PageSize OFFSET @Offset
        """,
        SqlDataScope.HostOnly);

    public static readonly SqlStatement ListHostRoleMemberUserIds = new(
        "identity.list_host_role_member_user_ids",
        """
        SELECT userRole.UserId
        FROM fn_identity_user_role AS userRole
        INNER JOIN fn_identity_user AS identityUser
            ON identityUser.Id = userRole.UserId
        WHERE userRole.RoleId = @RoleId
          AND identityUser.ScopeKey = 'host'
          AND identityUser.TenantId IS NULL
        ORDER BY userRole.UserId
        """,
        SqlDataScope.HostOnly);

    public static readonly SqlStatement DeleteHostRoleMemberAssignments = new(
        "identity.delete_host_role_member_assignments",
        """
        DELETE FROM fn_identity_user_role
        WHERE RoleId = @RoleId
        """,
        SqlDataScope.HostOnly);

    public static readonly SqlStatement DeleteRolePermissions = new(
        "identity.delete_role_permissions",
        """
        DELETE FROM fn_identity_role_permission
        WHERE RoleId = @RoleId
        """,
        SqlDataScope.HostOnly);

    public static readonly SqlStatement UpdateHostRoleVersion = new(
        "identity.update_host_role_version",
        """
        UPDATE fn_identity_role
        SET UpdatedAtUtc = @UpdatedAtUtc,
            Version = Version + 1
        WHERE Id = @RoleId
          AND ScopeKey = 'host'
          AND TenantId IS NULL
          AND IsSystem = 0
          AND Version = @Version
        """,
        SqlDataScope.HostOnly);

    public static readonly SqlStatement FindHostMenuById = new(
        "identity.find_host_menu_by_id",
        """
        SELECT Id, TenantId, ScopeKey, ParentId, RouteName, Path, ComponentKey,
               Title, Caption, Icon, DisplayOrder, RequiredPermission,
               IsSystem, IsActive, CreatedAtUtc, UpdatedAtUtc, Version,
               MenuType, Redirect, LinkUrl, IsHidden, IsKeepAlive, IsAffix, IsEmbedded, Remark
        FROM fn_identity_navigation
        WHERE Id = @MenuId AND ScopeKey = 'host' AND TenantId IS NULL
        """,
        SqlDataScope.HostOnly);

    public static readonly SqlStatement FindHostMenuByScopeAndRouteName = new(
        "identity.find_host_menu_by_scope_and_route_name",
        """
        SELECT Id, TenantId, ScopeKey, ParentId, RouteName, Path, ComponentKey,
               Title, Caption, Icon, DisplayOrder, RequiredPermission,
               IsSystem, IsActive, CreatedAtUtc, UpdatedAtUtc, Version,
               MenuType, Redirect, LinkUrl, IsHidden, IsKeepAlive, IsAffix, IsEmbedded, Remark
        FROM fn_identity_navigation
        WHERE ScopeKey = @ScopeKey AND RouteName = @RouteName
        """,
        SqlDataScope.HostOnly);

    public static readonly SqlStatement CountHostMenus = new(
        "identity.count_host_menus",
        """
        SELECT COUNT(1)
        FROM fn_identity_navigation
        WHERE ScopeKey = 'host' AND TenantId IS NULL
        """,
        SqlDataScope.HostOnly);

    public static readonly SqlStatement ListHostMenusSqlServer = new(
        "identity.list_host_menus.sql_server",
        """
        SELECT Id, ParentId, RouteName, Path, ComponentKey, Title, Caption, Icon,
               DisplayOrder, RequiredPermission, IsSystem, IsActive,
               CreatedAtUtc, UpdatedAtUtc, Version,
               MenuType, Redirect, LinkUrl, IsHidden, IsKeepAlive, IsAffix, IsEmbedded, Remark
        FROM fn_identity_navigation
        WHERE ScopeKey = 'host' AND TenantId IS NULL
        ORDER BY DisplayOrder, RouteName
        OFFSET @Offset ROWS FETCH NEXT @PageSize ROWS ONLY
        """,
        SqlDataScope.HostOnly);

    public static readonly SqlStatement ListHostMenusMySql = new(
        "identity.list_host_menus.mysql",
        """
        SELECT Id, ParentId, RouteName, Path, ComponentKey, Title, Caption, Icon,
               DisplayOrder, RequiredPermission, IsSystem, IsActive,
               CreatedAtUtc, UpdatedAtUtc, Version,
               MenuType, Redirect, LinkUrl, IsHidden, IsKeepAlive, IsAffix, IsEmbedded, Remark
        FROM fn_identity_navigation
        WHERE ScopeKey = 'host' AND TenantId IS NULL
        ORDER BY DisplayOrder, RouteName
        LIMIT @PageSize OFFSET @Offset
        """,
        SqlDataScope.HostOnly);

    /// <summary>
    /// 列出活动 Host 菜单定义，供导航投影在任意请求上下文中合并代码目录。
    /// </summary>
    /// <remarks>
    /// 必须使用 <see cref="SqlDataScope.Global"/>：GetNavigation 在租户上下文中也会调用本语句；
    /// HostOnly 会触发 HostContextRequiredException，导致进入租户后会话快照加载失败并被客户端清空。
    /// SQL 本身仍限制 ScopeKey='host' 且 TenantId IS NULL，不读取租户业务行。
    /// </remarks>
    public static readonly SqlStatement ListActiveHostMenus = new(
        "identity.list_active_host_menus",
        """
        SELECT Id, TenantId, ScopeKey, ParentId, RouteName, Path, ComponentKey,
               Title, Caption, Icon, DisplayOrder, RequiredPermission,
               IsSystem, IsActive, CreatedAtUtc, UpdatedAtUtc, Version,
               MenuType, Redirect, LinkUrl, IsHidden, IsKeepAlive, IsAffix, IsEmbedded, Remark
        FROM fn_identity_navigation
        WHERE ScopeKey = 'host'
          AND TenantId IS NULL
          AND IsActive = 1
        ORDER BY DisplayOrder, RouteName
        """,
        SqlDataScope.Global);

    public static readonly SqlStatement InsertHostMenu = new(
        "identity.insert_host_menu",
        """
        INSERT INTO fn_identity_navigation
            (Id, TenantId, ScopeKey, ParentId, RouteName, Path, ComponentKey,
             Title, Caption, Icon, DisplayOrder, RequiredPermission,
             IsSystem, IsActive, CreatedAtUtc, UpdatedAtUtc, Version,
             MenuType, Redirect, LinkUrl, IsHidden, IsKeepAlive, IsAffix, IsEmbedded, Remark)
        VALUES
            (@Id, @TenantId, @ScopeKey, @ParentId, @RouteName, @Path, @ComponentKey,
             @Title, @Caption, @Icon, @DisplayOrder, @RequiredPermission,
             @IsSystem, @IsActive, @CreatedAtUtc, NULL, @Version,
             @MenuType, @Redirect, @LinkUrl, @IsHidden, @IsKeepAlive, @IsAffix, @IsEmbedded, @Remark)
        """,
        SqlDataScope.HostOnly);

    public static readonly SqlStatement UpdateHostMenu = new(
        "identity.update_host_menu",
        """
        UPDATE fn_identity_navigation
        SET ParentId = @ParentId,
            Path = @Path,
            ComponentKey = @ComponentKey,
            Title = @Title,
            Caption = @Caption,
            Icon = @Icon,
            DisplayOrder = @DisplayOrder,
            RequiredPermission = @RequiredPermission,
            MenuType = @MenuType,
            Redirect = @Redirect,
            LinkUrl = @LinkUrl,
            IsHidden = @IsHidden,
            IsKeepAlive = @IsKeepAlive,
            IsAffix = @IsAffix,
            IsEmbedded = @IsEmbedded,
            Remark = @Remark,
            UpdatedAtUtc = @UpdatedAtUtc,
            Version = Version + 1
        WHERE Id = @MenuId
          AND ScopeKey = 'host'
          AND TenantId IS NULL
          AND IsSystem = 0
          AND Version = @Version
        """,
        SqlDataScope.HostOnly);

    public static readonly SqlStatement DisableHostMenu = new(
        "identity.disable_host_menu",
        """
        UPDATE fn_identity_navigation
        SET IsActive = 0,
            UpdatedAtUtc = @UpdatedAtUtc,
            Version = Version + 1
        WHERE Id = @MenuId
          AND ScopeKey = 'host'
          AND TenantId IS NULL
          AND IsActive = 1
        """,
        SqlDataScope.HostOnly);

    public static readonly SqlStatement EnableHostMenu = new(
        "identity.enable_host_menu",
        """
        UPDATE fn_identity_navigation
        SET IsActive = 1,
            UpdatedAtUtc = @UpdatedAtUtc,
            Version = Version + 1
        WHERE Id = @MenuId
          AND ScopeKey = 'host'
          AND TenantId IS NULL
          AND IsActive = 0
        """,
        SqlDataScope.HostOnly);

    public static readonly SqlStatement ListAllHostMenus = new(
        "identity.list_all_host_menus",
        """
        SELECT Id, ParentId, RouteName, Path, ComponentKey, Title, Caption, Icon,
               DisplayOrder, RequiredPermission, IsSystem, IsActive,
               CreatedAtUtc, UpdatedAtUtc, Version,
               MenuType, Redirect, LinkUrl, IsHidden, IsKeepAlive, IsAffix, IsEmbedded, Remark
        FROM fn_identity_navigation
        WHERE ScopeKey = 'host' AND TenantId IS NULL
        ORDER BY DisplayOrder, RouteName
        """,
        SqlDataScope.HostOnly);

    /// <summary>更新系统内置菜单的展示与层级字段；路由、组件与权限保持目录锁定。</summary>
    public static readonly SqlStatement UpdateHostSystemMenu = new(
        "identity.update_host_system_menu",
        """
        UPDATE fn_identity_navigation
        SET ParentId = @ParentId,
            Title = @Title,
            Caption = @Caption,
            Icon = @Icon,
            DisplayOrder = @DisplayOrder,
            MenuType = @MenuType,
            Redirect = @Redirect,
            LinkUrl = @LinkUrl,
            IsHidden = @IsHidden,
            IsKeepAlive = @IsKeepAlive,
            IsAffix = @IsAffix,
            IsEmbedded = @IsEmbedded,
            Remark = @Remark,
            UpdatedAtUtc = @UpdatedAtUtc,
            Version = Version + 1
        WHERE Id = @MenuId
          AND ScopeKey = 'host'
          AND TenantId IS NULL
          AND IsSystem = 1
          AND Version = @Version
        """,
        SqlDataScope.HostOnly);

    public static readonly SqlStatement ListHostMenuRouteNames = new(
        "identity.list_host_menu_route_names",
        """
        SELECT Id, RouteName
        FROM fn_identity_navigation
        WHERE ScopeKey = 'host' AND TenantId IS NULL
        """,
        SqlDataScope.HostOnly);

    public static readonly SqlStatement ListHostMenuSyncRows = new(
        "identity.list_host_menu_sync_rows",
        """
        SELECT Id, ParentId, RouteName, MenuType
        FROM fn_identity_navigation
        WHERE ScopeKey = 'host'
          AND TenantId IS NULL
          AND IsActive = 1
        """,
        SqlDataScope.HostOnly);

    public static readonly SqlStatement ReparentHostSystemMenu = new(
        "identity.reparent_host_system_menu",
        """
        UPDATE fn_identity_navigation
        SET ParentId = @ParentId,
            UpdatedAtUtc = @UpdatedAtUtc,
            Version = Version + 1
        WHERE Id = @MenuId
          AND ScopeKey = 'host'
          AND TenantId IS NULL
          AND IsSystem = 1
        """,
        SqlDataScope.HostOnly);

    // 签名校验后仍逐次读取权威状态；专用投影避免在每次请求中加载密码哈希与个人资料。
    public static readonly SqlStatement FindAccessSessionValidationById = new(
        "identity.find_access_session_validation_by_id",
        """
        SELECT session.UserId,
               session.ExpiresAtUtc,
               session.ConsumedAtUtc,
               session.RevokedAtUtc,
               session.ActiveTenantId,
               identityUser.TenantId,
               identityUser.ScopeKey,
               identityUser.IsActive,
               identityUser.LockoutEndUtc,
               identityUser.SecurityStamp
        FROM fn_identity_refresh_session AS session
        INNER JOIN fn_identity_user AS identityUser ON identityUser.Id = session.UserId
        WHERE session.Id = @SessionId
        """,
        SqlDataScope.Global);

    public static readonly SqlStatement FindCurrentUserAccessSessionById = new(
        "identity.find_current_user_access_session_by_id",
        """
        SELECT session.UserId,
               session.ExpiresAtUtc,
               session.ConsumedAtUtc,
               session.RevokedAtUtc,
               session.ActiveTenantId,
               identityUser.TenantId,
               identityUser.ScopeKey,
               identityUser.IsActive,
               identityUser.LockoutEndUtc,
               identityUser.SecurityStamp,
               identityUser.Username,
               identityUser.DisplayName,
               identityUser.PreferredLocale,
               identityUser.ProfileVersion,
               identityUser.MustChangePassword,
               identityUser.PasswordChangedAtUtc
        FROM fn_identity_refresh_session AS session
        INNER JOIN fn_identity_user AS identityUser ON identityUser.Id = session.UserId
        WHERE session.Id = @SessionId
        """,
        SqlDataScope.Global);

    public static readonly SqlStatement FindRefreshSessionById = new(
        "identity.find_refresh_session_by_explicit_session_id",
        """
        SELECT session.Id AS SessionId,
               session.UserId,
               session.FamilyId,
               session.ClientId,
               session.TokenHash,
               session.ExpiresAtUtc,
               session.ConsumedAtUtc,
               session.RevokedAtUtc,
               session.ReplacedById,
               session.ActiveTenantId,
               session.CreatedAtUtc,
               session.Version AS SessionVersion,
               identityUser.TenantId,
               identityUser.ScopeKey,
               identityUser.Username,
               identityUser.NormalizedUsername,
               identityUser.DisplayName,
               identityUser.PasswordHash,
               identityUser.IsActive,
               identityUser.FailedLoginCount,
               identityUser.LockoutEndUtc,
               identityUser.SecurityStamp,
               identityUser.CreatedAtUtc AS UserCreatedAtUtc,
               identityUser.UpdatedAtUtc AS UserUpdatedAtUtc,
               identityUser.Version AS UserVersion,
               identityUser.PreferredLocale,
               identityUser.ProfileVersion,
               identityUser.MustChangePassword,
               identityUser.PasswordChangedAtUtc
        FROM fn_identity_refresh_session AS session
        INNER JOIN fn_identity_user AS identityUser ON identityUser.Id = session.UserId
        WHERE session.Id = @SessionId
        """,
        SqlDataScope.Global);

    /// <summary>
    /// 以会话版本和令牌原租户上下文共同执行 CAS 更新，防止并发请求串行落库后旧令牌再次成功切换。
    /// </summary>
    public static readonly SqlStatement UpdateRefreshSessionContext = new(
        "identity.update_refresh_session_explicit_context",
        """
        UPDATE fn_identity_refresh_session
        SET ActiveTenantId = @ActiveTenantId,
            Version = Version + 1
        WHERE Id = @SessionId
          AND UserId = @UserId
          AND Version = @Version
          AND (ActiveTenantId = @ExpectedActiveTenantId
               OR (ActiveTenantId IS NULL AND @ExpectedActiveTenantId IS NULL))
          AND ConsumedAtUtc IS NULL
          AND RevokedAtUtc IS NULL
        """,
        SqlDataScope.Global);

    public static readonly SqlStatement InsertContextAudit = new(
        "identity.insert_explicit_context_audit",
        """
        INSERT INTO fn_identity_auth_audit
            (Id, UserId, SessionId, UsernameFingerprint, EventType,
             ResultCode, Succeeded, IpAddress, UserAgent, ContextTenantId,
             OccurredAtUtc, CorrelationJson)
        VALUES
            (@Id, @UserId, @SessionId, @UsernameFingerprint, @EventType,
             @ResultCode, @Succeeded, @IpAddress, @UserAgent, @ContextTenantId,
             @OccurredAtUtc, @CorrelationJson)
        """,
        SqlDataScope.Global);

    public static readonly SqlStatement FindRoleByScopeAndCode = new(
        "identity.find_role_by_scope_and_code",
        """
        SELECT Id, TenantId, ScopeKey, Code, Name, IsSystem, IsActive,
               IsSuperAdministrator, DataScopeKind,
               CreatedAtUtc, UpdatedAtUtc, Version
        FROM fn_identity_role
        WHERE ScopeKey = @ScopeKey AND Code = @Code
        """,
        SqlDataScope.HostOnly);

    public static readonly SqlStatement InsertRole = new(
        "identity.insert_role",
        """
        INSERT INTO fn_identity_role
            (Id, TenantId, ScopeKey, Code, Name, IsSystem, IsActive,
             IsSuperAdministrator, DataScopeKind,
             CreatedAtUtc, UpdatedAtUtc, Version)
        VALUES
            (@Id, @TenantId, @ScopeKey, @Code, @Name, @IsSystem, @IsActive,
             @IsSuperAdministrator, @DataScopeKind,
             @CreatedAtUtc, NULL, @Version)
        """,
        SqlDataScope.HostOnly);

    public static readonly SqlStatement UpdateSystemRole = new(
        "identity.update_system_role",
        """
        UPDATE fn_identity_role
        SET Name = @Name,
            IsSystem = 1,
            IsActive = 1,
            IsSuperAdministrator = @IsSuperAdministrator,
            UpdatedAtUtc = @UpdatedAtUtc,
            Version = Version + 1
        WHERE Id = @Id AND Version = @Version
        """,
        SqlDataScope.HostOnly);

    public static readonly SqlStatement GetRolePermissionCodes = new(
        "identity.get_role_permission_codes",
        """
        SELECT PermissionCode
        FROM fn_identity_role_permission
        WHERE RoleId = @RoleId
        ORDER BY PermissionCode
        """,
        SqlDataScope.HostOnly);

    public static readonly SqlStatement ListRolePermissionsByRoleIds = new(
        "identity.list_role_permissions_by_role_ids",
        """
        SELECT RoleId, PermissionCode
        FROM fn_identity_role_permission
        WHERE RoleId IN @RoleIds
        ORDER BY RoleId, PermissionCode
        """,
        SqlDataScope.HostOnly);

    public static readonly SqlStatement EnsureRolePermission = new(
        "identity.ensure_role_permission",
        """
        INSERT INTO fn_identity_role_permission (RoleId, PermissionCode)
        SELECT @RoleId, @PermissionCode
        WHERE NOT EXISTS
        (
            SELECT 1
            FROM fn_identity_role_permission
            WHERE RoleId = @RoleId AND PermissionCode = @PermissionCode
        )
        """,
        SqlDataScope.HostOnly);

    public static readonly SqlStatement EnsureUserRole = new(
        "identity.ensure_user_role",
        """
        INSERT INTO fn_identity_user_role (UserId, RoleId)
        SELECT @UserId, @RoleId
        WHERE NOT EXISTS
        (
            SELECT 1
            FROM fn_identity_user_role
            WHERE UserId = @UserId AND RoleId = @RoleId
        )
        """,
        SqlDataScope.HostOnly);

    public static readonly SqlStatement GetUserAssignableRoleIds = new(
        "identity.get_user_assignable_role_ids",
        """
        SELECT userRole.RoleId
        FROM fn_identity_user_role AS userRole
        INNER JOIN fn_identity_role AS roleObject
            ON roleObject.Id = userRole.RoleId
        WHERE userRole.UserId = @UserId
          AND roleObject.ScopeKey = 'host'
          AND roleObject.TenantId IS NULL
          AND roleObject.IsSystem = 0
          AND roleObject.IsSuperAdministrator = 0
        ORDER BY roleObject.Code
        """,
        SqlDataScope.HostOnly);

    public static readonly SqlStatement GetUserActiveRoleDataScopes = new(
        "identity.get_user_active_role_data_scopes",
        """
        SELECT roleObject.Id AS RoleId,
               roleObject.DataScopeKind,
               roleObject.IsSuperAdministrator
        FROM fn_identity_user_role AS userRole
        INNER JOIN fn_identity_role AS roleObject
            ON roleObject.Id = userRole.RoleId
        WHERE userRole.UserId = @UserId
          AND roleObject.ScopeKey = 'host'
          AND roleObject.TenantId IS NULL
          AND roleObject.IsActive = 1
        """,
        SqlDataScope.Global);

    public static readonly SqlStatement DeleteUserAssignableRoles = new(
        "identity.delete_user_assignable_roles",
        """
        DELETE FROM fn_identity_user_role
        WHERE UserId = @UserId
          AND RoleId IN
          (
              SELECT roleObject.Id
              FROM fn_identity_role AS roleObject
              WHERE roleObject.ScopeKey = 'host'
                AND roleObject.TenantId IS NULL
                AND roleObject.IsSystem = 0
                AND roleObject.IsSuperAdministrator = 0
          )
        """,
        SqlDataScope.HostOnly);

    public static readonly SqlStatement UpdateHostUserRoleAssignments = new(
        "identity.update_host_user_role_assignments",
        """
        UPDATE fn_identity_user
        SET SecurityStamp = @SecurityStamp,
            UpdatedAtUtc = @UpdatedAtUtc,
            Version = Version + 1
        WHERE Id = @UserId
          AND ScopeKey = 'host'
          AND TenantId IS NULL
          AND Version = @Version
        """,
        SqlDataScope.HostOnly);

    internal static SqlStatement SelectSuperAdministratorRoleLock(DatabaseProvider provider) =>
        SqlStatementSelector.SelectReference(provider, LockSuperAdministratorRoleSqlServer, LockSuperAdministratorRoleMySql,
            distributedReference: LockSuperAdministratorRoleMySql);

    private static readonly SqlStatement LockSuperAdministratorRoleSqlServer = new(
        "identity.lock_super_administrator_role.sql_server",
        """
        SELECT Id, TenantId, ScopeKey, Code, Name, IsSystem, IsActive,
               IsSuperAdministrator, DataScopeKind, CreatedAtUtc, UpdatedAtUtc, Version
        FROM fn_identity_role WITH (UPDLOCK, HOLDLOCK)
        WHERE ScopeKey = 'host' AND Code = 'host-administrator'
        """,
        SqlDataScope.HostOnly);

    private static readonly SqlStatement LockSuperAdministratorRoleMySql = new(
        "identity.lock_super_administrator_role.my_sql",
        """
        SELECT Id, TenantId, ScopeKey, Code, Name, IsSystem, IsActive,
               IsSuperAdministrator, DataScopeKind, CreatedAtUtc, UpdatedAtUtc, Version
        FROM fn_identity_role
        WHERE ScopeKey = 'host' AND Code = 'host-administrator'
        FOR UPDATE
        """,
        SqlDataScope.HostOnly);

    public static readonly SqlStatement CountActiveSuperAdministratorAssignment = new(
        "identity.count_active_super_administrator_assignment",
        """
        SELECT COUNT(*)
        FROM fn_identity_user AS identityUser
        INNER JOIN fn_identity_user_role AS userRole
            ON userRole.UserId = identityUser.Id
        INNER JOIN fn_identity_role AS roleObject
            ON roleObject.Id = userRole.RoleId
        WHERE identityUser.Id = @UserId
          AND identityUser.ScopeKey = 'host'
          AND identityUser.TenantId IS NULL
          AND identityUser.IsActive = 1
          AND roleObject.ScopeKey = 'host'
          AND roleObject.TenantId IS NULL
          AND roleObject.IsActive = 1
          AND roleObject.IsSuperAdministrator = 1
        """,
        SqlDataScope.HostOnly);

    public static readonly SqlStatement CountActiveSuperAdministrators = new(
        "identity.count_active_super_administrators",
        """
        SELECT COUNT(*)
        FROM fn_identity_user AS identityUser
        INNER JOIN fn_identity_user_role AS userRole
            ON userRole.UserId = identityUser.Id
        INNER JOIN fn_identity_role AS roleObject
            ON roleObject.Id = userRole.RoleId
        WHERE identityUser.ScopeKey = 'host'
          AND identityUser.TenantId IS NULL
          AND identityUser.IsActive = 1
          AND roleObject.ScopeKey = 'host'
          AND roleObject.TenantId IS NULL
          AND roleObject.IsActive = 1
          AND roleObject.IsSuperAdministrator = 1
        """,
        SqlDataScope.HostOnly);

    public static readonly SqlStatement CountActiveHostUser = new(
        "identity.count_active_host_user",
        """
        SELECT COUNT(*)
        FROM fn_identity_user
        WHERE Id = @UserId
          AND ScopeKey = 'host'
          AND TenantId IS NULL
          AND IsActive = 1
        """,
        SqlDataScope.HostOnly);

    public static readonly SqlStatement DeleteSuperAdministratorAssignment = new(
        "identity.delete_super_administrator_assignment",
        """
        DELETE FROM fn_identity_user_role
        WHERE UserId = @UserId AND RoleId = @RoleId
        """,
        SqlDataScope.HostOnly);

    public static readonly SqlStatement ListSuperAdministrators = new(
        "identity.list_super_administrators",
        """
        SELECT identityUser.Id AS UserId,
               identityUser.Username,
               identityUser.DisplayName,
               identityUser.IsActive
        FROM fn_identity_user AS identityUser
        INNER JOIN fn_identity_user_role AS userRole
            ON userRole.UserId = identityUser.Id
        INNER JOIN fn_identity_role AS roleObject
            ON roleObject.Id = userRole.RoleId
        WHERE identityUser.ScopeKey = 'host'
          AND identityUser.TenantId IS NULL
          AND roleObject.ScopeKey = 'host'
          AND roleObject.TenantId IS NULL
          AND roleObject.IsSuperAdministrator = 1
        ORDER BY identityUser.NormalizedUsername
        """,
        SqlDataScope.HostOnly);

    public static readonly SqlStatement ListSuperAdministratorAuditsSqlServer = new(
        "identity.list_super_administrator_audits.sql_server",
        """
        SELECT TOP (@Limit)
               Id, UserId AS TargetUserId, ActorUserId,
               EventType, ResultCode, Succeeded, OccurredAtUtc
        FROM fn_identity_auth_audit
        WHERE EventType IN
            ('identity.super_administrator.granted',
             'identity.super_administrator.revoked')
        ORDER BY OccurredAtUtc DESC, Id DESC
        """,
        SqlDataScope.HostOnly);

    public static readonly SqlStatement ListSuperAdministratorAuditsMySql = new(
        "identity.list_super_administrator_audits.mysql",
        """
        SELECT Id, UserId AS TargetUserId, ActorUserId,
               EventType, ResultCode, Succeeded, OccurredAtUtc
        FROM fn_identity_auth_audit
        WHERE EventType IN
            ('identity.super_administrator.granted',
             'identity.super_administrator.revoked')
        ORDER BY OccurredAtUtc DESC, Id DESC
        LIMIT @Limit
        """,
        SqlDataScope.HostOnly);

    public static readonly SqlStatement InsertSuperAdministratorAudit = new(
        "identity.insert_super_administrator_audit",
        """
        INSERT INTO fn_identity_auth_audit
            (Id, UserId, SessionId, UsernameFingerprint, EventType,
             ResultCode, Succeeded, IpAddress, UserAgent, ContextTenantId,
             OccurredAtUtc, ActorUserId, CorrelationJson)
        VALUES
            (@Id, @UserId, @SessionId, @UsernameFingerprint, @EventType,
             @ResultCode, @Succeeded, @IpAddress, @UserAgent, @ContextTenantId,
             @OccurredAtUtc, @ActorUserId, @CorrelationJson)
        """,
        SqlDataScope.HostOnly);

    public static readonly SqlStatement RotateSecurityStamp = new(
        "identity.rotate_security_stamp",
        """
        UPDATE fn_identity_user
        SET SecurityStamp = @SecurityStamp,
            UpdatedAtUtc = @UpdatedAtUtc,
            Version = Version + 1
        WHERE Id = @UserId AND ScopeKey = 'host'
        """,
        SqlDataScope.HostOnly);

    public static readonly SqlStatement RevokeAllUserSessions = new(
        "identity.revoke_all_user_sessions",
        """
        UPDATE fn_identity_refresh_session
        SET RevokedAtUtc = @RevokedAtUtc,
            Version = Version + 1
        WHERE UserId = @UserId AND RevokedAtUtc IS NULL
        """,
        SqlDataScope.HostOnly);

    public static readonly SqlStatement RevokeUserSessionsExcept = new(
        "identity.revoke_user_sessions_except",
        """
        UPDATE fn_identity_refresh_session
        SET RevokedAtUtc = @RevokedAtUtc,
            Version = Version + 1
        WHERE UserId = @UserId
          AND Id <> @ExceptSessionId
          AND RevokedAtUtc IS NULL
        """,
        SqlDataScope.HostOnly);

    public static readonly SqlStatement RevokeUserSessionsByClientExcept = new(
        "identity.revoke_user_sessions_by_client_except",
        """
        UPDATE fn_identity_refresh_session
        SET RevokedAtUtc = @RevokedAtUtc,
            Version = Version + 1
        WHERE UserId = @UserId
          AND ClientId = @ClientId
          AND Id <> @ExceptSessionId
          AND RevokedAtUtc IS NULL
        """,
        SqlDataScope.HostOnly);

    // 密码校验或恢复授权基于已读账号快照；并发改密及状态变化必须使旧请求更新失败。
    public static readonly SqlStatement ResetUserPasswordByIdentity = new(
        "identity.reset_user_password_by_identity",
        """
        UPDATE fn_identity_user
        SET PasswordHash = @PasswordHash,
            SecurityStamp = @SecurityStamp,
            FailedLoginCount = 0,
            LockoutEndUtc = NULL,
            MustChangePassword = 0,
            PasswordChangedAtUtc = @PasswordChangedAtUtc,
            UpdatedAtUtc = @UpdatedAtUtc,
            Version = Version + 1
        WHERE Id = @UserId
          AND ScopeKey = @ScopeKey
          AND IsActive = 1
          AND Version = @Version
        """,
        SqlDataScope.Global);

    public static readonly SqlStatement RevokeSessionsByRole = new(
        "identity.revoke_sessions_by_role",
        """
        UPDATE fn_identity_refresh_session
        SET RevokedAtUtc = @RevokedAtUtc,
            Version = Version + 1
        WHERE RevokedAtUtc IS NULL
          AND UserId IN
          (
              SELECT UserId
              FROM fn_identity_user_role
              WHERE RoleId = @RoleId
          )
        """,
        SqlDataScope.HostOnly);

    public static readonly SqlStatement RotateSecurityStampsByRole = new(
        "identity.rotate_security_stamps_by_role",
        """
        UPDATE fn_identity_user
        SET SecurityStamp = @SecurityStamp,
            UpdatedAtUtc = @UpdatedAtUtc,
            Version = Version + 1
        WHERE ScopeKey = 'host'
          AND Id IN
          (
              SELECT UserId
              FROM fn_identity_user_role
              WHERE RoleId = @RoleId
          )
        """,
        SqlDataScope.HostOnly);

    public static readonly SqlStatement GetUserAuthorization = new(
        "identity.get_actor_authorization",
        """
        SELECT rolePermission.PermissionCode,
               COALESCE(roleObject.IsSuperAdministrator, 0) AS IsSuperAdministrator, actor.ScopeKey AS AccountScopeKey,
               actor.TenantId AS AccountTenantId, actor.AccountType
        FROM fn_identity_user AS actor
        LEFT JOIN fn_identity_user_role AS userRole ON userRole.UserId = actor.Id
        LEFT JOIN fn_identity_role AS roleObject ON roleObject.Id = userRole.RoleId
          AND roleObject.IsActive = 1 AND roleObject.ScopeKey = @ScopeKey
          AND ((@ScopeKey = 'host' AND roleObject.TenantId IS NULL)
            OR (@ScopeKey <> 'host' AND roleObject.TenantId = @TenantId))
        LEFT JOIN fn_identity_role_permission AS rolePermission
            ON rolePermission.RoleId = roleObject.Id
        WHERE actor.Id = @UserId AND actor.IsActive = 1
          AND (@ScopeKey = 'host' OR (actor.ScopeKey = @ScopeKey AND actor.TenantId = @TenantId))
        ORDER BY rolePermission.PermissionCode
        """,
        SqlDataScope.Global);

    // 活动成员可取得本租户普通角色的显式授权，系统角色仍由成员职责决定。
    internal static readonly SqlStatement GetTenantMemberRolePermissions = new(
        "identity.get_tenant_member_role_permissions",
        """
        SELECT DISTINCT permission.PermissionCode
        FROM fn_identity_tenant_member AS member
        INNER JOIN fn_identity_role AS roleObject ON roleObject.TenantId = member.TenantId
          AND roleObject.ScopeKey = @TenantScopeKey AND roleObject.IsActive = 1 AND roleObject.IsSuperAdministrator = 0
        INNER JOIN fn_identity_role_permission AS permission ON permission.RoleId = roleObject.Id
        WHERE member.UserId = @UserId AND member.TenantId = @TenantId AND member.Status = 'Active'
          AND ((roleObject.IsSystem = 1 AND roleObject.Code = CASE member.MemberRole
                  WHEN 'Owner' THEN @OwnerCode WHEN 'Admin' THEN @AdminCode WHEN 'Member' THEN @MemberCode END)
            OR (roleObject.IsSystem = 0 AND EXISTS
                (SELECT 1 FROM fn_identity_user_role AS assigned
                 WHERE assigned.UserId = member.UserId AND assigned.RoleId = roleObject.Id)))
        """,
        SqlDataScope.Global);

    public static readonly SqlStatement GetUserFieldProjectionGrants = new(
        "identity.get_user_field_projection_grants",
        """
        SELECT roleObject.ScopeKey,
               roleObject.TenantId,
               roleObject.IsSuperAdministrator,
               fieldGrant.FieldKey
        FROM fn_identity_user AS identityUser
        INNER JOIN fn_identity_user_role AS userRole
            ON userRole.UserId = identityUser.Id
        INNER JOIN fn_identity_role AS roleObject
            ON roleObject.Id = userRole.RoleId
        LEFT JOIN fn_identity_role_field_grant AS fieldGrant
            ON fieldGrant.RoleId = roleObject.Id
           AND fieldGrant.ResourceKey = @ResourceKey
        WHERE identityUser.Id = @UserId
          AND identityUser.IsActive = 1
          AND roleObject.IsActive = 1
        """,
        SqlDataScope.Global);

    public static readonly SqlStatement GetHostRoleFieldGrants = new(
        "identity.get_host_role_field_grants",
        """
        SELECT fieldGrant.FieldKey
        FROM fn_identity_role_field_grant AS fieldGrant
        INNER JOIN fn_identity_role AS roleObject
            ON roleObject.Id = fieldGrant.RoleId
        WHERE fieldGrant.RoleId = @RoleId
          AND fieldGrant.ResourceKey = @ResourceKey
          AND roleObject.ScopeKey = 'host'
          AND roleObject.TenantId IS NULL
        ORDER BY fieldGrant.FieldKey
        """,
        SqlDataScope.HostOnly);

    public static readonly SqlStatement ListHostRoleFieldGrantRowsByRoleId = new(
        "identity.list_host_role_field_grant_rows_by_role_id",
        """
        SELECT fieldGrant.ResourceKey, fieldGrant.FieldKey
        FROM fn_identity_role_field_grant AS fieldGrant
        INNER JOIN fn_identity_role AS roleObject
            ON roleObject.Id = fieldGrant.RoleId
        WHERE fieldGrant.RoleId = @RoleId
          AND roleObject.ScopeKey = 'host'
          AND roleObject.TenantId IS NULL
        ORDER BY fieldGrant.ResourceKey, fieldGrant.FieldKey
        """,
        SqlDataScope.HostOnly);

    public static readonly SqlStatement FindHostUserProjectionBaseById = new(
        "identity.find_host_user_projection_base_by_id",
        """
        SELECT Id, Username, DisplayName, IsActive,
               CreatedAtUtc, UpdatedAtUtc, RetiredAtUtc, Version
        FROM fn_identity_user
        WHERE Id = @UserId AND ScopeKey = 'host' AND TenantId IS NULL
        """,
        SqlDataScope.HostOnly);

    public static readonly SqlStatement ListHostUserProfilesByIds = new(
        "identity.list_host_user_profiles_by_ids",
        """
        SELECT UserId, Nickname, PhoneNumber, Email, EmployeeNumber, Gender,
               JoinDateUtc, SortOrder, IdCardType, IdCardNumber, BirthDate,
               Ethnicity, Address, GraduatedSchool, EducationLevel, PoliticalStatus,
               OfficePhone, EmergencyContact, EmergencyContactRelation, EmergencyContactPhone,
               EmergencyContactAddress, Remark, AvatarFileId, SignatureFileId, Version, AvatarClaimKey, SignatureClaimKey
        FROM fn_identity_user_profile
        WHERE UserId IN @UserIds
        """,
        SqlDataScope.HostOnly);

    public static readonly SqlStatement FindHostUserProfileConflictKind = new(
        "identity.find_host_user_profile_conflict_kind",
        """
        SELECT CASE
            WHEN @PhoneNumber IS NOT NULL AND EXISTS (
                SELECT 1 FROM fn_identity_user_profile
                WHERE UserId <> @UserId AND PhoneNumber = @PhoneNumber) THEN 'phone_number'
            WHEN @Email IS NOT NULL AND EXISTS (
                SELECT 1 FROM fn_identity_user_profile
                WHERE UserId <> @UserId AND Email = @Email) THEN 'email'
            WHEN @EmployeeNumber IS NOT NULL AND EXISTS (
                SELECT 1 FROM fn_identity_user_profile
                WHERE UserId <> @UserId AND EmployeeNumber = @EmployeeNumber) THEN 'employee_number'
            WHEN @IdCardType IS NOT NULL AND @IdCardNumber IS NOT NULL AND EXISTS (
                SELECT 1 FROM fn_identity_user_profile
                WHERE UserId <> @UserId
                  AND IdCardType = @IdCardType AND IdCardNumber = @IdCardNumber) THEN 'id_card'
            ELSE NULL
        END
        """,
        SqlDataScope.HostOnly);

    public static SqlStatement BuildProjectedHostUserProfilesByIds(
        IReadOnlyCollection<string> projectedColumns)
    {
        ArgumentNullException.ThrowIfNull(projectedColumns);

        var orderedColumns = projectedColumns
            .Where(column => !string.IsNullOrWhiteSpace(column))
            .Select(column => column.Trim())
            .Distinct(StringComparer.Ordinal)
            .ToArray();
        var selectColumns = orderedColumns.Length == 0
            ? "UserId, Version"
            : $"UserId, {string.Join(", ", orderedColumns)}, Version";

        // 只允许在静态声明上裁剪 SELECT 列，保持既有 Scope/TenantBinding 不变。
        return ListHostUserProfilesByIds with
        {
            Name = "identity.list_host_user_profiles_by_ids.projected",
            Text = $$"""
            SELECT {{selectColumns}}
            FROM fn_identity_user_profile
            WHERE UserId IN @UserIds
            """
        };
    }

    public static readonly SqlStatement InsertHostUserProfile = new(
        "identity.insert_host_user_profile",
        """
        INSERT INTO fn_identity_user_profile
            (UserId, Nickname, PhoneNumber, Email, EmployeeNumber, Gender,
             JoinDateUtc, SortOrder, IdCardType, IdCardNumber, BirthDate,
             Ethnicity, Address, GraduatedSchool, EducationLevel, PoliticalStatus,
             OfficePhone, EmergencyContact, EmergencyContactRelation, EmergencyContactPhone,
             EmergencyContactAddress, Remark, Version)
        VALUES
            (@UserId, @Nickname, @PhoneNumber, @Email, @EmployeeNumber, @Gender,
             @JoinDateUtc, @SortOrder, @IdCardType, @IdCardNumber, @BirthDate,
             @Ethnicity, @Address, @GraduatedSchool, @EducationLevel, @PoliticalStatus,
             @OfficePhone, @EmergencyContact, @EmergencyContactRelation, @EmergencyContactPhone,
             @EmergencyContactAddress, @Remark, 1)
        """,
        SqlDataScope.HostOnly);

    public static readonly SqlStatement UpdateHostUserProfile = new(
        "identity.update_host_user_profile",
        """
        UPDATE fn_identity_user_profile
        SET Nickname = @Nickname,
            PhoneNumber = @PhoneNumber,
            Email = @Email,
            EmployeeNumber = @EmployeeNumber,
            Gender = @Gender,
            JoinDateUtc = @JoinDateUtc,
            SortOrder = @SortOrder,
            IdCardType = @IdCardType,
            IdCardNumber = @IdCardNumber,
            BirthDate = @BirthDate,
            Ethnicity = @Ethnicity,
            Address = @Address,
            GraduatedSchool = @GraduatedSchool,
            EducationLevel = @EducationLevel,
            PoliticalStatus = @PoliticalStatus,
            OfficePhone = @OfficePhone,
            EmergencyContact = @EmergencyContact,
            EmergencyContactRelation = @EmergencyContactRelation,
            EmergencyContactPhone = @EmergencyContactPhone,
            EmergencyContactAddress = @EmergencyContactAddress,
            Remark = @Remark,
            Version = Version + 1
        WHERE UserId = @UserId
          AND Version = @Version
        """,
        SqlDataScope.HostOnly);

    public static readonly SqlStatement UpdateHostUserProfileAvatar = new(
        "identity.update_host_user_profile_avatar",
        """
        UPDATE fn_identity_user_profile
        SET AvatarFileId = @AvatarFileId,
            AvatarClaimKey = @ClaimKey,
            Version = Version + 1
        WHERE UserId = @UserId
          AND Version = @Version
        """,
        SqlDataScope.HostOnly);

    public static readonly SqlStatement UpdateHostUserProfileSignature = new(
        "identity.update_host_user_profile_signature",
        """
        UPDATE fn_identity_user_profile
        SET SignatureFileId = @SignatureFileId,
            SignatureClaimKey = @ClaimKey,
            Version = Version + 1
        WHERE UserId = @UserId
          AND Version = @Version
        """,
        SqlDataScope.HostOnly);

    public static readonly SqlStatement ClearHostUserProfileAvatar = new(
        "identity.clear_host_user_profile_avatar",
        """
        UPDATE fn_identity_user_profile
        SET AvatarFileId = NULL,
            AvatarClaimKey = NULL,
            Version = Version + 1
        WHERE UserId = @UserId
          AND AvatarFileId = @FileId
          AND Version = @Version
        """,
        SqlDataScope.HostOnly);

    public static readonly SqlStatement ClearHostUserProfileSignature = new(
        "identity.clear_host_user_profile_signature",
        """
        UPDATE fn_identity_user_profile
        SET SignatureFileId = NULL,
            SignatureClaimKey = NULL,
            Version = Version + 1
        WHERE UserId = @UserId
          AND SignatureFileId = @FileId
          AND Version = @Version
        """,
        SqlDataScope.HostOnly);

    public static readonly SqlStatement InsertHostUserProfileMediaShell = new(
        "identity.insert_host_user_profile_media_shell",
        """
        INSERT INTO fn_identity_user_profile
            (UserId, SortOrder, AvatarFileId, SignatureFileId, Version, AvatarClaimKey, SignatureClaimKey)
        VALUES
            (@UserId, 100, @AvatarFileId, @SignatureFileId, 1, @AvatarClaimKey, @SignatureClaimKey)
        """,
        SqlDataScope.HostOnly);

    public static readonly SqlStatement IsHostUserProfileFileReferenced = new(
        "identity.is_host_user_profile_file_referenced",
        """
        SELECT CASE
            WHEN EXISTS (
                SELECT 1
                FROM fn_identity_user_profile
                WHERE AvatarFileId = @FileId OR SignatureFileId = @FileId) THEN 1
            ELSE 0
        END
        """,
        SqlDataScope.HostOnly);

    public static readonly SqlStatement HostUserProfileMediaExists = new(
        "identity.host_user_profile_media_exists",
        """
        SELECT CASE
            WHEN @Kind = 'avatar'
                 AND EXISTS (
                     SELECT 1
                     FROM fn_identity_user_profile
                     WHERE UserId = @UserId AND AvatarFileId = @FileId) THEN 1
            WHEN @Kind = 'signature'
                 AND EXISTS (
                     SELECT 1
                     FROM fn_identity_user_profile
                     WHERE UserId = @UserId AND SignatureFileId = @FileId) THEN 1
            ELSE 0
        END
        """,
        SqlDataScope.HostOnly);

    public static readonly SqlStatement ListHostUserPreferredLocales = new(
        "identity.list_host_user_preferred_locales",
        """
        SELECT Id, PreferredLocale AS Value
        FROM fn_identity_user
        WHERE Id IN @UserIds AND ScopeKey = 'host' AND TenantId IS NULL
        """,
        SqlDataScope.HostOnly);

    public static readonly SqlStatement ListHostUserFailedLoginCounts = new(
        "identity.list_host_user_failed_login_counts",
        """
        SELECT Id, FailedLoginCount AS Value
        FROM fn_identity_user
        WHERE Id IN @UserIds AND ScopeKey = 'host' AND TenantId IS NULL
        """,
        SqlDataScope.HostOnly);

    public static readonly SqlStatement ListHostUserLockoutEnds = new(
        "identity.list_host_user_lockout_ends",
        """
        SELECT Id, LockoutEndUtc AS Value
        FROM fn_identity_user
        WHERE Id IN @UserIds AND ScopeKey = 'host' AND TenantId IS NULL
        """,
        SqlDataScope.HostOnly);

    public static readonly SqlStatement DeleteHostRoleFieldGrants = new(
        "identity.delete_host_role_field_grants",
        """
        DELETE FROM fn_identity_role_field_grant
        WHERE RoleId = @RoleId AND ResourceKey = @ResourceKey
        """,
        SqlDataScope.HostOnly);

    public static readonly SqlStatement DeleteAllHostRoleFieldGrants = new(
        "identity.delete_all_host_role_field_grants",
        """
        DELETE FROM fn_identity_role_field_grant
        WHERE RoleId = @RoleId
        """,
        SqlDataScope.HostOnly);

    public static readonly SqlStatement InsertHostRoleFieldGrant = new(
        "identity.insert_host_role_field_grant",
        """
        INSERT INTO fn_identity_role_field_grant
            (Id, RoleId, ResourceKey, FieldKey, CreatedAtUtc, CreatedById)
        VALUES
            (@Id, @RoleId, @ResourceKey, @FieldKey, @CreatedAtUtc, @CreatedById)
        """,
        SqlDataScope.HostOnly);

    public static readonly SqlStatement UpdateLoginFailure = new(
        "identity.update_login_failure",
        """
        UPDATE fn_identity_user
        SET FailedLoginCount = @FailedLoginCount,
            LockoutEndUtc = @LockoutEndUtc,
            UpdatedAtUtc = @UpdatedAtUtc,
            Version = Version + 1
        WHERE Id = @Id AND Version = @Version
        """,
        SqlDataScope.HostOnly);

    public static readonly SqlStatement UpdateLoginSuccess = new(
        "identity.update_login_success",
        """
        UPDATE fn_identity_user
        SET PasswordHash = @PasswordHash,
            FailedLoginCount = 0,
            LockoutEndUtc = NULL,
            UpdatedAtUtc = @UpdatedAtUtc,
            Version = Version + 1
        WHERE Id = @Id AND Version = @Version
        """,
        SqlDataScope.HostOnly);

    public static readonly SqlStatement InsertRefreshSession = new(
        "identity.insert_refresh_session",
        """
        INSERT INTO fn_identity_refresh_session
            (Id, UserId, FamilyId, ClientId, TokenHash, ExpiresAtUtc,
             ConsumedAtUtc, RevokedAtUtc, ReplacedById, ActiveTenantId,
             CreatedAtUtc, Version, InteractiveLoginId)
        VALUES
            (@Id, @UserId, @FamilyId, @ClientId, @TokenHash, @ExpiresAtUtc,
             @ConsumedAtUtc, @RevokedAtUtc, @ReplacedById, @ActiveTenantId,
             @CreatedAtUtc, @Version, @InteractiveLoginId)
        """,
        SqlDataScope.HostOnly);

    public static readonly SqlStatement InsertAuthAudit = new(
        "identity.insert_auth_audit",
        """
        INSERT INTO fn_identity_auth_audit
            (Id, UserId, SessionId, UsernameFingerprint, EventType,
             ResultCode, Succeeded, IpAddress, UserAgent, ContextTenantId,
             OccurredAtUtc, ActorUserId, TraceId, AuthenticationMethod,
             ClientId, CenterSessionId, ApplicationSessionId, CorrelationJson)
        VALUES
            (@Id, @UserId, @SessionId, @UsernameFingerprint, @EventType,
             @ResultCode, @Succeeded, @IpAddress, @UserAgent, @ContextTenantId,
             @OccurredAtUtc, @ActorUserId, @TraceId, @AuthenticationMethod,
             @ClientId, @CenterSessionId, @ApplicationSessionId, @CorrelationJson)
        """,
        // ApiKey/Signature 认证在 Host 上下文建立前写入审计，须允许 Global。
        SqlDataScope.Global);

    public static readonly SqlStatement CountAuthenticationAudits = new(
        "identity.count_authentication_audits",
        "SELECT COUNT(*) FROM fn_identity_auth_audit",
        SqlDataScope.HostOnly);

    public static readonly SqlStatement FindRefreshSessionByHash = new(
        "identity.find_refresh_session_by_hash",
        """
        SELECT session.Id AS SessionId,
               session.UserId,
               session.FamilyId,
               session.ClientId,
               session.TokenHash,
               session.ExpiresAtUtc,
               session.ConsumedAtUtc,
               session.RevokedAtUtc,
               session.ReplacedById,
               session.ActiveTenantId,
               session.CreatedAtUtc,
               session.Version AS SessionVersion,
               identityUser.TenantId,
               identityUser.ScopeKey,
               identityUser.Username,
               identityUser.NormalizedUsername,
               identityUser.DisplayName,
               identityUser.PasswordHash,
               identityUser.IsActive,
               identityUser.FailedLoginCount,
               identityUser.LockoutEndUtc,
               identityUser.SecurityStamp,
               identityUser.CreatedAtUtc AS UserCreatedAtUtc,
               identityUser.UpdatedAtUtc AS UserUpdatedAtUtc,
               identityUser.Version AS UserVersion,
               identityUser.PreferredLocale,
               identityUser.ProfileVersion,
               identityUser.MustChangePassword,
               identityUser.PasswordChangedAtUtc
        FROM fn_identity_refresh_session AS session
        INNER JOIN fn_identity_user AS identityUser ON identityUser.Id = session.UserId
        WHERE session.TokenHash = @TokenHash
        """,
        SqlDataScope.HostOnly);

    public static readonly SqlStatement ConsumeRefreshSession = new(
        "identity.consume_refresh_session",
        """
        UPDATE fn_identity_refresh_session
        SET ConsumedAtUtc = @ConsumedAtUtc,
            ReplacedById = @ReplacedById,
            Version = Version + 1
        WHERE Id = @Id
          AND Version = @Version
          AND ConsumedAtUtc IS NULL
          AND RevokedAtUtc IS NULL
        """,
        SqlDataScope.HostOnly);

    public static readonly SqlStatement RevokeRefreshFamily = new(
        "identity.revoke_refresh_family",
        """
        UPDATE fn_identity_refresh_session
        SET RevokedAtUtc = @RevokedAtUtc,
            Version = Version + 1
        WHERE FamilyId = @FamilyId AND RevokedAtUtc IS NULL
        """,
        SqlDataScope.HostOnly);

    // Global 查询仅接受 JWT 验证后的 sub 与演员原始作用域，两项必须同时命中。
    public static readonly SqlStatement FindProfileByIdentity = new(
        "identity.find_profile_by_verified_identity",
        """
        SELECT Username, DisplayName, IsActive,
               PreferredLocale, ProfileVersion,
               MustChangePassword, PasswordChangedAtUtc
        FROM fn_identity_user
        WHERE Id = @UserId AND ScopeKey = @ScopeKey
        """,
        SqlDataScope.Global);

    public static readonly SqlStatement UpdateLocalePreference = new(
        "identity.update_locale_preference_by_verified_identity",
        """
        UPDATE fn_identity_user
        SET PreferredLocale = @PreferredLocale,
            ProfileVersion = ProfileVersion + 1
        WHERE Id = @UserId
          AND ScopeKey = @ScopeKey
          AND ProfileVersion = @ProfileVersion
          AND IsActive = 1
          AND SecurityStamp = @SecurityStamp
          AND EXISTS (
              SELECT 1
              FROM fn_identity_refresh_session AS session
              WHERE session.Id = @SessionId
                AND session.UserId = fn_identity_user.Id
                AND session.ExpiresAtUtc > @NowUtc
                AND session.ConsumedAtUtc IS NULL
                AND session.RevokedAtUtc IS NULL
          )
        """,
        SqlDataScope.Global);

    public static readonly SqlStatement GetRoleDataScopeUnitIds = new(
        "identity.get_role_data_scope_unit_ids",
        """
        SELECT UnitId
        FROM fn_identity_role_data_scope_unit
        WHERE RoleId = @RoleId
        ORDER BY UnitId
        """,
        SqlDataScope.HostOnly);

    public static readonly SqlStatement DeleteRoleDataScopeUnits = new(
        "identity.delete_role_data_scope_units",
        """
        DELETE FROM fn_identity_role_data_scope_unit
        WHERE RoleId = @RoleId
        """,
        SqlDataScope.HostOnly);

    /// <summary>使用一个参数批量替换角色机构集合，避免逐项往返。</summary>
    public static readonly SqlStatement InsertRoleDataScopeUnitsSqlServer = new(
        "identity.insert_role_data_scope_units.sql_server",
        """
        INSERT INTO fn_identity_role_data_scope_unit (RoleId, UnitId)
        SELECT @RoleId, CONVERT(uniqueidentifier, value) FROM OPENJSON(@UnitIdsJson)
        """, SqlDataScope.HostOnly);

    public static readonly SqlStatement InsertRoleDataScopeUnitsMySql = new(
        "identity.insert_role_data_scope_units.mysql",
        """
        INSERT INTO fn_identity_role_data_scope_unit (RoleId, UnitId)
        SELECT @RoleId, UNHEX(REPLACE(ids.UnitId, '-', ''))
        FROM JSON_TABLE(@UnitIdsJson, '$[*]' COLUMNS (UnitId CHAR(36) PATH '$')) AS ids
        """, SqlDataScope.HostOnly);

    public static readonly SqlStatement InsertRoleDataScopeUnit = new(
        "identity.insert_role_data_scope_unit",
        """
        INSERT INTO fn_identity_role_data_scope_unit (RoleId, UnitId)
        VALUES (@RoleId, @UnitId)
        """,
        SqlDataScope.HostOnly);

    public static readonly SqlStatement UpdateRoleDataScopeKind = new(
        "identity.update_role_data_scope_kind",
        """
        UPDATE fn_identity_role
        SET DataScopeKind = @DataScopeKind,
            UpdatedAtUtc = @UpdatedAtUtc,
            Version = Version + 1
        WHERE Id = @RoleId
          AND ScopeKey = 'host'
          AND TenantId IS NULL
          AND IsSystem = 0
          AND Version = @Version
        """,
        SqlDataScope.HostOnly);

    public static readonly SqlStatement FindUserTotpByUserId = new(
        "identity.find_user_totp_by_user_id",
        """
        SELECT credential.UserId, credential.SecretProtected, credential.IsEnabled, credential.ConfirmedAtUtc,
               credential.CreatedAtUtc, credential.UpdatedAtUtc, credential.Version
        FROM fn_identity_user_totp AS credential
        INNER JOIN fn_identity_user AS actor ON actor.Id=credential.UserId
        WHERE credential.UserId=@UserId AND actor.TenantId IS NULL AND actor.ScopeKey='host'
        """,
        SqlDataScope.Global);

    public static readonly SqlStatement InsertUserTotpPending = new(
        "identity.insert_user_totp_pending",
        """
        INSERT INTO fn_identity_user_totp
            (UserId, SecretProtected, IsEnabled, ConfirmedAtUtc,
             CreatedAtUtc, UpdatedAtUtc, Version)
        VALUES
            (@UserId, @SecretProtected, 0, NULL,
             @CreatedAtUtc, @UpdatedAtUtc, 1)
        """,
        SqlDataScope.HostOnly);

    public static readonly SqlStatement ResetUserTotpPending = new(
        "identity.reset_user_totp_pending",
        """
        UPDATE fn_identity_user_totp
        SET SecretProtected = @SecretProtected,
            IsEnabled = 0,
            ConfirmedAtUtc = NULL,
            UpdatedAtUtc = @UpdatedAtUtc,
            Version = Version + 1
        WHERE UserId = @UserId
          AND IsEnabled = 0
          AND Version = @Version
        """,
        SqlDataScope.HostOnly);

    public static readonly SqlStatement ConfirmUserTotp = new(
        "identity.confirm_user_totp",
        """
        UPDATE fn_identity_user_totp
        SET IsEnabled = 1,
            ConfirmedAtUtc = @ConfirmedAtUtc,
            UpdatedAtUtc = @UpdatedAtUtc,
            Version = Version + 1
        WHERE UserId = @UserId
          AND IsEnabled = 0
          AND Version = @Version
        """,
        SqlDataScope.HostOnly);
    public static readonly SqlStatement CountHostRolesFiltered = new(
        "identity.counthostroles.filtered",
        CountHostRoles.Text + " AND (@Code IS NULL OR Code LIKE @Code ESCAPE '!') AND (@Name IS NULL OR Name LIKE @Name ESCAPE '!') AND (@Status IS NULL OR (@Status = 'active' AND IsActive = 1) OR (@Status = 'inactive' AND IsActive = 0)) AND (@RoleType IS NULL OR (@RoleType = 'system' AND IsSystem = 1) OR (@RoleType = 'custom' AND IsSystem = 0))", CountHostRoles.Scope, CountHostRoles.TenantBinding);
    public static readonly SqlStatement ListHostRolesSqlServerFiltered = new(
        "identity.listhostrolessqlserver.filtered",
        ListHostRolesSqlServer.Text.Replace("ORDER BY", " AND (@Code IS NULL OR Code LIKE @Code ESCAPE '!') AND (@Name IS NULL OR Name LIKE @Name ESCAPE '!') AND (@Status IS NULL OR (@Status = 'active' AND IsActive = 1) OR (@Status = 'inactive' AND IsActive = 0)) AND (@RoleType IS NULL OR (@RoleType = 'system' AND IsSystem = 1) OR (@RoleType = 'custom' AND IsSystem = 0)) ORDER BY", StringComparison.Ordinal),
        ListHostRolesSqlServer.Scope, ListHostRolesSqlServer.TenantBinding);
    public static readonly SqlStatement ListHostRolesMySqlFiltered = new(
        "identity.listhostrolesmysql.filtered",
        ListHostRolesMySql.Text.Replace("ORDER BY", " AND (@Code IS NULL OR Code LIKE @Code ESCAPE '!') AND (@Name IS NULL OR Name LIKE @Name ESCAPE '!') AND (@Status IS NULL OR (@Status = 'active' AND IsActive = 1) OR (@Status = 'inactive' AND IsActive = 0)) AND (@RoleType IS NULL OR (@RoleType = 'system' AND IsSystem = 1) OR (@RoleType = 'custom' AND IsSystem = 0)) ORDER BY", StringComparison.Ordinal),
        ListHostRolesMySql.Scope, ListHostRolesMySql.TenantBinding);
}

internal sealed record ConsumeRefreshSessionUpdate(
    Guid Id,
    DateTimeOffset ConsumedAtUtc,
    Guid ReplacedById,
    int Version);

internal sealed record LoginFailureUpdate(
    Guid Id,
    int FailedLoginCount,
    DateTimeOffset? LockoutEndUtc,
    DateTimeOffset UpdatedAtUtc,
    int Version);

internal sealed record LoginSuccessUpdate(
    Guid Id,
    string PasswordHash,
    DateTimeOffset UpdatedAtUtc,
    int Version);
