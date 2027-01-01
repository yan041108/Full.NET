using Full.NET.Data.Abstractions;

namespace Full.NET.Modules.Ai.Persistence;

/// <summary>AI 模型配置管理 SQL。</summary>
internal static class AiModelConfigSql
{
    private const string SelectColumns = """
        config.Id,
               config.TenantId,
               config.Name,
               config.ProviderKey,
               config.EndpointBaseUrl,
               config.ModelId,
               config.ApiKeyProtected,
               config.OrganizationId,
               config.IsDefault,
               config.IsEnabled,
               config.LastTestedAtUtc,
               config.LastTestStatusKey,
               config.LastTestMessage,
               config.CreatedAtUtc,
               config.UpdatedAtUtc,
               config.Version
        """;

    public static readonly SqlStatement Insert = new(
        "ai.insert_model_config",
        """
        INSERT INTO fn_ai_model_config
            (Id, TenantId, Name, ProviderKey, EndpointBaseUrl, ModelId, ApiKeyProtected,
             OrganizationId, IsDefault, IsEnabled, CreatedAtUtc, UpdatedAtUtc, Version)
        VALUES
            (@Id, @TenantId, @Name, @ProviderKey, @EndpointBaseUrl, @ModelId, @ApiKeyProtected,
             @OrganizationId, @IsDefault, @IsEnabled, @CreatedAtUtc, @UpdatedAtUtc, @Version)
        """,
        SqlDataScope.HostOnly);

    public static readonly SqlStatement FindById = new(
        "ai.find_model_config_by_id",
        $"""
        SELECT {SelectColumns}
        FROM fn_ai_model_config AS config
        WHERE config.Id = @ModelConfigId
        """,
        SqlDataScope.HostOnly);

    /// <summary>Agent 准入只读当前租户或共享模型，保留禁用状态供调用方返回既有错误；租户由执行器绑定。</summary>
    public static readonly SqlStatement FindForTenantAgentRun = new(
        "ai.find_model_for_tenant_agent_run",
        $"""
        SELECT {SelectColumns}
        FROM fn_ai_model_config AS config
        WHERE config.Id = @ModelConfigId
          AND (config.TenantId = @TenantId OR config.TenantId IS NULL)
        """,
        SqlDataScope.TenantRequired, SqlTenantBinding.CurrentTenantId);

    /// <summary>Host 的 Agent 准入只读 Host 模型；跨租户管理查询不得作为运行模型读取入口。</summary>
    public static readonly SqlStatement FindForHostAgentRun = new(
        "ai.find_model_for_host_agent_run",
        $"""
        SELECT {SelectColumns}
        FROM fn_ai_model_config AS config
        WHERE config.Id = @ModelConfigId AND config.TenantId IS NULL
        """,
        SqlDataScope.HostOnly);

    /// <summary>租户聊天只能使用本租户配置或明确共享的 Host 配置，身份由执行器绑定。</summary>
    public static readonly SqlStatement FindAvailableForTenantChat = new(
        "ai.find_available_model_for_tenant_chat",
        $"""
        SELECT {SelectColumns}
        FROM fn_ai_model_config AS config
        WHERE config.Id = @ModelConfigId AND config.IsEnabled = 1
          AND (config.TenantId = @TenantId OR config.TenantId IS NULL)
        """,
        SqlDataScope.TenantRequired, SqlTenantBinding.CurrentTenantId);

    /// <summary>Host 聊天只使用 Host 配置，管理端跨租户查询保持独立。</summary>
    public static readonly SqlStatement FindAvailableForHostChat = new(
        "ai.find_available_model_for_host_chat",
        $"""
        SELECT {SelectColumns}
        FROM fn_ai_model_config AS config
        WHERE config.Id = @ModelConfigId AND config.IsEnabled = 1 AND config.TenantId IS NULL
        """,
        SqlDataScope.HostOnly);

    public static readonly SqlStatement Update = new(
        "ai.update_model_config",
        """
        UPDATE fn_ai_model_config
        SET Name = @Name,
            ProviderKey = @ProviderKey,
            EndpointBaseUrl = @EndpointBaseUrl,
            ModelId = @ModelId,
            ApiKeyProtected = @ApiKeyProtected,
            OrganizationId = @OrganizationId,
            IsDefault = @IsDefault,
            IsEnabled = @IsEnabled,
            UpdatedAtUtc = @UpdatedAtUtc,
            Version = Version + 1
        WHERE Id = @ModelConfigId
          AND Version = @Version
        """,
        SqlDataScope.HostOnly);

    public static readonly SqlStatement ClearDefaultForScope = new(
        "ai.clear_default_model_config_for_scope",
        """
        UPDATE fn_ai_model_config
        SET IsDefault = 0,
            UpdatedAtUtc = @UpdatedAtUtc,
            Version = Version + 1
        WHERE ((@TenantId IS NULL AND TenantId IS NULL) OR TenantId = @TenantId)
          AND IsDefault = 1
          AND Id <> @ExcludeModelConfigId
        """,
        SqlDataScope.HostOnly);

    public static readonly SqlStatement UpdateTestResult = new(
        "ai.update_model_config_test_result",
        """
        UPDATE fn_ai_model_config
        SET LastTestedAtUtc = @LastTestedAtUtc,
            LastTestStatusKey = @LastTestStatusKey,
            LastTestMessage = @LastTestMessage,
            UpdatedAtUtc = @UpdatedAtUtc,
            Version = Version + 1
        WHERE Id = @ModelConfigId
          AND Version = @Version
        """,
        SqlDataScope.HostOnly);

    public static readonly SqlStatement Disable = new(
        "ai.disable_model_config",
        """
        UPDATE fn_ai_model_config
        SET IsEnabled = 0,
            UpdatedAtUtc = @UpdatedAtUtc,
            Version = Version + 1
        WHERE Id = @ModelConfigId
          AND Version = @Version
        """,
        SqlDataScope.HostOnly);

    public static readonly string CountSqlServer = """
        SELECT COUNT(1)
        FROM fn_ai_model_config AS config
        WHERE (@TenantId IS NULL OR config.TenantId = @TenantId)
          AND (@NameContains IS NULL OR config.Name LIKE '%' + @NameContains + '%')
          AND (@IsEnabled IS NULL OR config.IsEnabled = @IsEnabled)
        """;

    public static readonly string ListSqlServer = $"""
        SELECT {SelectColumns}
        FROM fn_ai_model_config AS config
        WHERE (@TenantId IS NULL OR config.TenantId = @TenantId)
          AND (@NameContains IS NULL OR config.Name LIKE '%' + @NameContains + '%')
          AND (@IsEnabled IS NULL OR config.IsEnabled = @IsEnabled)
        ORDER BY config.Name, config.Id
        OFFSET @Offset ROWS FETCH NEXT @PageSize ROWS ONLY
        """;

    public static readonly string CountMySql = """
        SELECT COUNT(1)
        FROM fn_ai_model_config AS config
        WHERE (@TenantId IS NULL OR config.TenantId = @TenantId)
          AND (@NameContains IS NULL OR config.Name LIKE CONCAT('%', @NameContains, '%'))
          AND (@IsEnabled IS NULL OR config.IsEnabled = @IsEnabled)
        """;

    public static readonly string ListMySql = $"""
        SELECT {SelectColumns}
        FROM fn_ai_model_config AS config
        WHERE (@TenantId IS NULL OR config.TenantId = @TenantId)
          AND (@NameContains IS NULL OR config.Name LIKE CONCAT('%', @NameContains, '%'))
          AND (@IsEnabled IS NULL OR config.IsEnabled = @IsEnabled)
        ORDER BY config.Name, config.Id
        LIMIT @PageSize OFFSET @Offset
        """;

    // 保持 COUNT 与分页条件相同，先读总数，越界空页仍能返回真实总数。
    public static readonly SqlStatement PageSqlServer = new(
        "ai.page_model_configs.sql_server", CountSqlServer.TrimEnd() + ";\n" + ListSqlServer, SqlDataScope.HostOnly);

    public static readonly SqlStatement PageMySql = new(
        "ai.page_model_configs.mysql", CountMySql.TrimEnd() + ";\n" + ListMySql, SqlDataScope.HostOnly);
}
