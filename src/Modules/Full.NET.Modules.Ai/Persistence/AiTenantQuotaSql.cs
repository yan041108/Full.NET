using Full.NET.Data.Abstractions;

namespace Full.NET.Modules.Ai.Persistence;

/// <summary>AI 租户配额管理 SQL。</summary>
internal static class AiTenantQuotaSql
{
    private const string SelectColumns = """
        quota.Id,
               quota.TenantId,
               quota.MonthlyTokenLimit,
               quota.MonthlyRequestLimit,
               quota.UsedTokensThisMonth,
               quota.UsedRequestsThisMonth,
               quota.QuotaMonthKey,
               quota.IsEnabled,
               quota.CreatedAtUtc,
               quota.UpdatedAtUtc,
               quota.Version
        """;

    public static readonly SqlStatement Insert = new(
        "ai.insert_tenant_quota",
        """
        INSERT INTO fn_ai_tenant_quota
            (Id, TenantId, MonthlyTokenLimit, MonthlyRequestLimit, UsedTokensThisMonth,
             UsedRequestsThisMonth, QuotaMonthKey, IsEnabled, CreatedAtUtc, UpdatedAtUtc, Version)
        VALUES
            (@Id, @TenantId, @MonthlyTokenLimit, @MonthlyRequestLimit, @UsedTokensThisMonth,
             @UsedRequestsThisMonth, @QuotaMonthKey, @IsEnabled, @CreatedAtUtc, @UpdatedAtUtc, @Version)
        """,
        SqlDataScope.HostOnly);

    public static readonly SqlStatement FindByTenantId = new(
        "ai.find_tenant_quota_by_tenant_id",
        $"""
        SELECT {SelectColumns}
        FROM fn_ai_tenant_quota AS quota
        WHERE quota.TenantId = @TenantId
        """,
        SqlDataScope.HostOnly);

    /// <summary>聊天用量路径读取当前租户配额，拒绝调用方指定其他租户。</summary>
    public static readonly SqlStatement FindCurrentTenantQuota = new(
        "ai.find_current_tenant_quota",
        $"""
        SELECT {SelectColumns}
        FROM fn_ai_tenant_quota AS quota
        WHERE quota.TenantId = @TenantId
        """,
        SqlDataScope.TenantRequired, SqlTenantBinding.CurrentTenantId);

    public static readonly SqlStatement Update = new(
        "ai.update_tenant_quota",
        """
        UPDATE fn_ai_tenant_quota
        SET MonthlyTokenLimit = @MonthlyTokenLimit,
            MonthlyRequestLimit = @MonthlyRequestLimit,
            IsEnabled = @IsEnabled,
            UpdatedAtUtc = @UpdatedAtUtc,
            Version = Version + 1
        WHERE TenantId = @TenantId
          AND Version = @Version
        """,
        SqlDataScope.HostOnly);

    public static readonly string CountSqlServer = """
        SELECT COUNT(1)
        FROM fn_ai_tenant_quota AS quota
        WHERE (@TenantId IS NULL OR quota.TenantId = @TenantId)
        """;

    public static readonly string ListSqlServer = $"""
        SELECT {SelectColumns}
        FROM fn_ai_tenant_quota AS quota
        WHERE (@TenantId IS NULL OR quota.TenantId = @TenantId)
        ORDER BY quota.TenantId, quota.Id
        OFFSET @Offset ROWS FETCH NEXT @PageSize ROWS ONLY
        """;

    public static readonly string CountMySql = """
        SELECT COUNT(1)
        FROM fn_ai_tenant_quota AS quota
        WHERE (@TenantId IS NULL OR quota.TenantId = @TenantId)
        """;

    public static readonly string ListMySql = $"""
        SELECT {SelectColumns}
        FROM fn_ai_tenant_quota AS quota
        WHERE (@TenantId IS NULL OR quota.TenantId = @TenantId)
        ORDER BY quota.TenantId, quota.Id
        LIMIT @PageSize OFFSET @Offset
        """;

    // 保持 COUNT 与分页条件相同，先读总数，越界空页仍能返回真实总数。
    public static readonly SqlStatement PageSqlServer = new(
        "ai.page_tenant_quotas.sql_server", CountSqlServer.TrimEnd() + ";\n" + ListSqlServer, SqlDataScope.HostOnly);

    public static readonly SqlStatement PageMySql = new(
        "ai.page_tenant_quotas.mysql", CountMySql.TrimEnd() + ";\n" + ListMySql, SqlDataScope.HostOnly);
}
