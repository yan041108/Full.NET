using Full.NET.Data.Abstractions;

namespace Full.NET.Modules.Settings.Persistence;

/// <summary>
/// Host 系统配置项 SQL 语句集合。提供配置项的分页列表、全量查询、按 Key/Id 查找、分组名去重、
/// 插入、更新、禁用、硬删除（仅禁用项）、批量硬删除、按 ConfigKey 批量更新值等语句。
/// 所有语句限定 Host 数据作用域（TenantId 为 NULL）。
/// </summary>
internal static class ConfigEntrySql
{
    public static readonly SqlStatement CountHostConfigEntries = new(
        "settings.count_host_config_entries",
        """
        SELECT COUNT(1)
        FROM fn_settings_config_entry
        WHERE ConfigKey <> @ReservedConfigKey
        """,
        SqlDataScope.HostOnly);

    public static readonly SqlStatement ListHostConfigEntriesSqlServer = new(
        "settings.list_host_config_entries.sql_server",
        """
        SELECT Id,
               ConfigKey,
               DisplayName,
               Description,
               GroupName,
               ValueKind,
               Value,
               DisplayOrder,
               IsActive,
               CreatedAtUtc,
               UpdatedAtUtc,
               Version
        FROM fn_settings_config_entry
        WHERE ConfigKey <> @ReservedConfigKey
        ORDER BY DisplayOrder, DisplayName, ConfigKey, Id
        OFFSET @Offset ROWS FETCH NEXT @PageSize ROWS ONLY
        """,
        SqlDataScope.HostOnly);

    public static readonly SqlStatement ListHostConfigEntriesMySql = new(
        "settings.list_host_config_entries.mysql",
        """
        SELECT Id,
               ConfigKey,
               DisplayName,
               Description,
               GroupName,
               ValueKind,
               Value,
               DisplayOrder,
               IsActive,
               CreatedAtUtc,
               UpdatedAtUtc,
               Version
        FROM fn_settings_config_entry
        WHERE ConfigKey <> @ReservedConfigKey
        ORDER BY DisplayOrder, DisplayName, ConfigKey, Id
        LIMIT @PageSize OFFSET @Offset
        """,
        SqlDataScope.HostOnly);

    /// <summary>全量配置项列表（不分页），对应 Admin.NET queryConfigList 全量场景。</summary>
    public static readonly SqlStatement ListAllHostConfigEntries = new(
        "settings.config_entry.list_all",
        """
        SELECT Id,
               ConfigKey,
               DisplayName,
               Description,
               GroupName,
               ValueKind,
               Value,
               DisplayOrder,
               IsActive,
               CreatedAtUtc,
               UpdatedAtUtc,
               Version
        FROM fn_settings_config_entry
        WHERE ConfigKey <> @ReservedConfigKey
        ORDER BY GroupName, DisplayOrder, DisplayName, ConfigKey, Id
        """,
        SqlDataScope.HostOnly);

    public static readonly SqlStatement FindById = new(
        "settings.config_entry.find_by_id",
        """
        SELECT Id,
               ConfigKey,
               DisplayName,
               Description,
               GroupName,
               ValueKind,
               Value,
               DisplayOrder,
               IsActive,
               CreatedAtUtc,
               UpdatedAtUtc,
               Version
        FROM fn_settings_config_entry
        WHERE Id = @ConfigEntryId
        """,
        SqlDataScope.HostOnly);

    public static readonly SqlStatement FindIdentityById = new(
        "settings.config_entry.find_identity_by_id",
        """
        SELECT Id, ConfigKey, DisplayName, Description, GroupName, ValueKind, Value, DisplayOrder, IsActive, Version
        FROM fn_settings_config_entry
        WHERE Id = @ConfigEntryId
        """,
        SqlDataScope.HostOnly);

    public static readonly SqlStatement FindByKey = new(
        "settings.config_entry.find_by_key",
        """
        SELECT Id,
               ConfigKey,
               DisplayName,
               Description,
               GroupName,
               ValueKind,
               Value,
               DisplayOrder,
               IsActive,
               CreatedAtUtc,
               UpdatedAtUtc,
               Version
        FROM fn_settings_config_entry
        WHERE ConfigKey = @ConfigKey
        """,
        SqlDataScope.HostOnly);

    public static readonly SqlStatement FindIdentityByKey = new(
        "settings.config_entry.find_identity_by_key",
        """
        SELECT Id, ConfigKey, DisplayName, Description, GroupName, ValueKind, Value, DisplayOrder, IsActive, Version
        FROM fn_settings_config_entry
        WHERE ConfigKey = @ConfigKey
        """,
        SqlDataScope.HostOnly);

    /// <summary>跨模块 Port 解析 secret 明文时使用的最小投影。</summary>
    public static readonly SqlStatement FindSecretByKey = new(
        "settings.config_entry.find_secret_by_key",
        """
        SELECT ValueKind, Value, IsActive
        FROM fn_settings_config_entry
        WHERE ConfigKey = @ConfigKey
        """,
        SqlDataScope.HostOnly);

    public static readonly SqlStatement Insert = new(
        "settings.config_entry.insert",
        """
        INSERT INTO fn_settings_config_entry
            (Id, ConfigKey, DisplayName, Description, GroupName, ValueKind, Value, DisplayOrder, IsActive, CreatedAtUtc, Version)
        VALUES
            (@Id, @ConfigKey, @DisplayName, @Description, @GroupName, @ValueKind, @Value, @DisplayOrder, @IsActive, @CreatedAtUtc, @Version)
        """,
        SqlDataScope.HostOnly);

    public static readonly SqlStatement UpdateHostConfigEntry = new(
        "settings.config_entry.update",
        """
        UPDATE fn_settings_config_entry
        SET DisplayName = @DisplayName,
            Description = @Description,
            GroupName = @GroupName,
            Value = @Value,
            DisplayOrder = @DisplayOrder,
            UpdatedAtUtc = @UpdatedAtUtc,
            Version = Version + 1
        WHERE Id = @ConfigEntryId
          AND Version = @Version
        """,
        SqlDataScope.HostOnly);

    public static readonly SqlStatement DisableHostConfigEntry = new(
        "settings.config_entry.disable",
        """
        UPDATE fn_settings_config_entry
        SET IsActive = 0,
            UpdatedAtUtc = @UpdatedAtUtc,
            Version = Version + 1
        WHERE Id = @ConfigEntryId
          AND IsActive = 1
        """,
        SqlDataScope.HostOnly);

    /// <summary>
    /// 硬删除已禁用的配置项；WHERE 同时校验 IsActive=0 与 Version，确保删除前置条件成立。
    /// </summary>
    public static readonly SqlStatement DeleteConfigEntry = new(
        "settings.config_entry.delete",
        """
        DELETE FROM fn_settings_config_entry
        WHERE Id = @ConfigEntryId
          AND IsActive = 0
          AND Version = @Version
        """,
        SqlDataScope.HostOnly);

    /// <summary>
    /// 批量硬删除已禁用的配置项；仅删除 IsActive=0 的行，任一目标仍启用时由 Service 前置校验拦截。
    /// </summary>
    public static readonly SqlStatement BatchDeleteConfigEntries = new(
        "settings.config_entry.batch_delete",
        """
        DELETE FROM fn_settings_config_entry
        WHERE Id IN @Ids
          AND IsActive = 0
        """,
        SqlDataScope.HostOnly);

    /// <summary>
    /// 按 ConfigKey 单行更新配置值与版本，供批量更新值在事务内逐条执行。
    /// </summary>
    public static readonly SqlStatement UpdateValueByConfigKey = new(
        "settings.config_entry.update_value_by_key",
        """
        UPDATE fn_settings_config_entry
        SET Value = @Value,
            UpdatedAtUtc = @UpdatedAtUtc,
            Version = Version + 1
        WHERE ConfigKey = @ConfigKey
        """,
        SqlDataScope.HostOnly);

    /// <summary>
    /// 查询已使用分组名的去重列表，对应 Admin.NET 配置分组下拉。
    /// </summary>
    public static readonly SqlStatement ListGroups = new(
        "settings.config_entry.list_groups",
        """
        SELECT DISTINCT GroupName
        FROM fn_settings_config_entry
        WHERE GroupName IS NOT NULL
          AND GroupName <> ''
          AND ConfigKey <> @ReservedConfigKey
        ORDER BY GroupName
        """,
        SqlDataScope.HostOnly);
    public static readonly SqlStatement FindIdentitiesByIds = new(
        "settings.config_entry.identities_by_ids",
        "SELECT Id, ConfigKey, DisplayName, Description, GroupName, ValueKind, Value, DisplayOrder, IsActive, Version FROM fn_settings_config_entry WHERE Id IN @Ids",
        SqlDataScope.HostOnly);
    public static readonly SqlStatement FindIdentitiesByKeys = new(
        "settings.config_entry.identities_by_keys",
        "SELECT Id, ConfigKey, DisplayName, Description, GroupName, ValueKind, Value, DisplayOrder, IsActive, Version FROM fn_settings_config_entry WHERE ConfigKey IN @Keys",
        SqlDataScope.HostOnly);
    public static readonly SqlStatement UpdateBatchCasSqlServer = new(
        "settings.config_entry.update_batch_cas.sqlserver",
        """
        UPDATE target SET Value = rowData.Value, UpdatedAtUtc = @UpdatedAtUtc, Version = target.Version + 1
        FROM fn_settings_config_entry target INNER JOIN OPENJSON(@Rows) WITH (Id uniqueidentifier '$.id', Value nvarchar(4000) '$.value', Version int '$.version') rowData ON target.Id = rowData.Id
        WHERE target.Version = rowData.Version
        """, SqlDataScope.HostOnly);
    public static readonly SqlStatement DeleteBatchCasSqlServer = new(
        "settings.config_entry.delete_batch_cas.sqlserver",
        """
        DELETE target FROM fn_settings_config_entry target INNER JOIN OPENJSON(@Rows) WITH (Id uniqueidentifier '$.id', Value nvarchar(4000) '$.value', Version int '$.version') rowData ON target.Id = rowData.Id
        WHERE target.IsActive = 0 AND target.Version = rowData.Version
        """, SqlDataScope.HostOnly);
    public static readonly SqlStatement UpdateBatchCasMySql = new(
        "settings.config_entry.update_batch_cas.mysql",
        """
        UPDATE fn_settings_config_entry target INNER JOIN JSON_TABLE(@Rows, '$[*]' COLUMNS (Id CHAR(36) PATH '$.id', Value VARCHAR(4000) PATH '$.value', Version INT PATH '$.version')) rowData ON target.Id = UNHEX(REPLACE(rowData.Id, '-', ''))
        SET target.Value = rowData.Value, target.UpdatedAtUtc = @UpdatedAtUtc, target.Version = target.Version + 1
        WHERE target.Version = rowData.Version
        """, SqlDataScope.HostOnly);
    public static readonly SqlStatement DeleteBatchCasMySql = new(
        "settings.config_entry.delete_batch_cas.mysql",
        """
        DELETE target FROM fn_settings_config_entry target INNER JOIN JSON_TABLE(@Rows, '$[*]' COLUMNS (Id CHAR(36) PATH '$.id', Value VARCHAR(4000) PATH '$.value', Version INT PATH '$.version')) rowData ON target.Id = UNHEX(REPLACE(rowData.Id, '-', ''))
        WHERE target.IsActive = 0 AND target.Version = rowData.Version
        """, SqlDataScope.HostOnly);
    // 与管理服务的 100 条上限一致。固定下标展开 JSON，避免依赖 JSON_TABLE 或拼接用户值。
    private const string Digits = """
        SELECT 0 AS d UNION ALL SELECT 1 UNION ALL SELECT 2 UNION ALL SELECT 3 UNION ALL SELECT 4
        UNION ALL SELECT 5 UNION ALL SELECT 6 UNION ALL SELECT 7 UNION ALL SELECT 8 UNION ALL SELECT 9
        """;

    private const string DistributedBatchJoin = $"""
        INNER JOIN (
            SELECT UNHEX(REPLACE(JSON_UNQUOTE(JSON_EXTRACT(@Rows, CONCAT('$[', p.idx, '].id'))), '-', '')) AS Id,
                   CAST(JSON_UNQUOTE(JSON_EXTRACT(@Rows, CONCAT('$[', p.idx, '].version'))) AS SIGNED) AS Version,
                   JSON_UNQUOTE(JSON_EXTRACT(@Rows, CONCAT('$[', p.idx, '].value'))) AS ConfigValue
            FROM (SELECT tens.d * 10 + units.d AS idx FROM ({Digits}) tens CROSS JOIN ({Digits}) units) p
            WHERE p.idx < JSON_LENGTH(@Rows)
        ) rowData ON target.Id = rowData.Id AND target.Version = rowData.Version
        """;

    public static readonly SqlStatement UpdateBatchCasDistributed = new(
        "settings.config_entry.update_batch_cas.distributed",
        $"""
        UPDATE fn_settings_config_entry target
        {DistributedBatchJoin}
        SET target.Value = rowData.ConfigValue, target.UpdatedAtUtc = @UpdatedAtUtc, target.Version = target.Version + 1
        """, SqlDataScope.HostOnly);

    public static readonly SqlStatement DeleteBatchCasDistributed = new(
        "settings.config_entry.delete_batch_cas.distributed",
        $"""
        DELETE target FROM fn_settings_config_entry target
        {DistributedBatchJoin}
        WHERE target.IsActive = 0
        """, SqlDataScope.HostOnly);

    public static readonly SqlStatement CountHostConfigEntriesFiltered = new(
        "settings.counthostconfigentries.filtered",
        CountHostConfigEntries.Text + " AND (@ConfigKey IS NULL OR ConfigKey LIKE @ConfigKey ESCAPE '!') AND (@DisplayName IS NULL OR DisplayName LIKE @DisplayName ESCAPE '!') AND (@GroupName IS NULL OR GroupName = @GroupName) AND (@Status IS NULL OR (@Status = 'active' AND IsActive = 1) OR (@Status = 'inactive' AND IsActive = 0))", CountHostConfigEntries.Scope, CountHostConfigEntries.TenantBinding);
    public static readonly SqlStatement ListHostConfigEntriesSqlServerFiltered = new(
        "settings.listhostconfigentriessqlserver.filtered",
        ListHostConfigEntriesSqlServer.Text.Replace("ORDER BY", " AND (@ConfigKey IS NULL OR ConfigKey LIKE @ConfigKey ESCAPE '!') AND (@DisplayName IS NULL OR DisplayName LIKE @DisplayName ESCAPE '!') AND (@GroupName IS NULL OR GroupName = @GroupName) AND (@Status IS NULL OR (@Status = 'active' AND IsActive = 1) OR (@Status = 'inactive' AND IsActive = 0)) ORDER BY", StringComparison.Ordinal),
        ListHostConfigEntriesSqlServer.Scope, ListHostConfigEntriesSqlServer.TenantBinding);
    public static readonly SqlStatement ListHostConfigEntriesMySqlFiltered = new(
        "settings.listhostconfigentriesmysql.filtered",
        ListHostConfigEntriesMySql.Text.Replace("ORDER BY", " AND (@ConfigKey IS NULL OR ConfigKey LIKE @ConfigKey ESCAPE '!') AND (@DisplayName IS NULL OR DisplayName LIKE @DisplayName ESCAPE '!') AND (@GroupName IS NULL OR GroupName = @GroupName) AND (@Status IS NULL OR (@Status = 'active' AND IsActive = 1) OR (@Status = 'inactive' AND IsActive = 0)) ORDER BY", StringComparison.Ordinal),
        ListHostConfigEntriesMySql.Scope, ListHostConfigEntriesMySql.TenantBinding);
}
