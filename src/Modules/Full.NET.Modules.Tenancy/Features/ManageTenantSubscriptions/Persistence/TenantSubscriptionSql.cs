using Full.NET.Data.Abstractions;

namespace Full.NET.Modules.Tenancy.Features.ManageTenantSubscriptions.Persistence;

/// <summary>订阅管理与状态推进使用的 Host 作用域 SQL；每条语句仍限定目标租户。</summary>
internal static class TenantSubscriptionSql
{
    public static readonly SqlStatement ListByTenant = new(
        "tenancy.subscriptions.list_by_tenant",
        @"
        SELECT Id, TenantId, PackageId, Status, TrialEndsAtUtc,
               CurrentPeriodStartUtc, CurrentPeriodEndUtc, CancelledAtUtc, Version
        FROM fn_tenancy_tenant_subscription
        WHERE TenantId = @TenantId
        ORDER BY CurrentPeriodStartUtc DESC, Id
        ",
        SqlDataScope.HostOnly);

    public static readonly SqlStatement CountActive = new(
        "tenancy.subscriptions.count_active",
        """
        SELECT COUNT(1) FROM fn_tenancy_tenant_subscription
        WHERE TenantId = @TenantId AND Status IN ('Trial', 'Active', 'PastDue')
        """, SqlDataScope.HostOnly);

    // 取消续订不撤销已付款周期；新建只能排除经过验证的唯一续期来源。
    internal static readonly SqlStatement CountBlockingCreation = new("tenancy.subscriptions.count_blocking_creation", """
        SELECT COUNT(1) FROM fn_tenancy_tenant_subscription s
        WHERE s.TenantId=@TenantId AND (@IgnoredSubscriptionId IS NULL OR s.Id<>@IgnoredSubscriptionId) AND (
          s.Status IN ('Trial','Active','PastDue') OR (
            s.Status='Cancelled' AND s.CurrentPeriodStartUtc<=@NowUtc AND s.CurrentPeriodEndUtc>@NowUtc
            AND EXISTS (SELECT 1 FROM fn_tenancy_subscription_invoice i
              WHERE i.Id=s.Id AND i.TenantId=s.TenantId AND i.Phase='Applied')))
        """, SqlDataScope.HostOnly);

    public static readonly SqlStatement FindById = new(
        "tenancy.subscriptions.find_by_id",
        """
        SELECT Id, TenantId, PackageId, Status, TrialEndsAtUtc,
               CurrentPeriodStartUtc, CurrentPeriodEndUtc, CancelledAtUtc, Version
        FROM fn_tenancy_tenant_subscription WHERE TenantId = @TenantId AND Id = @Id
        """, SqlDataScope.HostOnly);

    public static readonly SqlStatement CountByTenant = new(
        "tenancy.subscriptions.count_by_tenant",
        "SELECT COUNT(1) FROM fn_tenancy_tenant_subscription WHERE TenantId = @TenantId AND (@Status IS NULL OR Status = @Status)",
        SqlDataScope.HostOnly);

    // 总数与两种分页共用精确状态条件；不把筛选结果当作企业全部订阅资格。
    private const string FilteredPage = """
        SELECT Id, TenantId, PackageId, Status, TrialEndsAtUtc,
               CurrentPeriodStartUtc, CurrentPeriodEndUtc, CancelledAtUtc, Version
        FROM fn_tenancy_tenant_subscription
        WHERE TenantId = @TenantId AND (@Status IS NULL OR Status = @Status)
        ORDER BY CurrentPeriodStartUtc DESC, Id
        """;

    /// <summary>SQL Server 使用 OFFSET/FETCH，对相同账期以订阅标识稳定排序。</summary>
    public static readonly SqlStatement ListPageSqlServer = new(
        "tenancy.subscriptions.list_page.sql_server",
        FilteredPage + " OFFSET @Offset ROWS FETCH NEXT @PageSize ROWS ONLY",
        SqlDataScope.HostOnly);

    /// <summary>MySQL 方言使用 LIMIT/OFFSET，沿用相同的筛选和排序。</summary>
    public static readonly SqlStatement ListPageMySql = new(
        "tenancy.subscriptions.list_page.mysql",
        FilteredPage + " LIMIT @PageSize OFFSET @Offset",
        SqlDataScope.HostOnly);

    public static readonly SqlStatement Insert = new(
        "tenancy.subscriptions.insert",
        @"
        INSERT INTO fn_tenancy_tenant_subscription
            (Id, TenantId, PackageId, Status, TrialEndsAtUtc,
             CurrentPeriodStartUtc, CurrentPeriodEndUtc, CancelledAtUtc,
             CreatedAtUtc, UpdatedAtUtc, Version)
        VALUES
            (@Id, @TenantId, @PackageId, @Status, @TrialEndsAtUtc,
             @CurrentPeriodStartUtc, @CurrentPeriodEndUtc, NULL,
             @CreatedAtUtc, @UpdatedAtUtc, 1)
        ",
        SqlDataScope.HostOnly);

    /// <summary>按订阅版本记录取消时间，不修改原账期边界。</summary>
    public static readonly SqlStatement Cancel = new(
        "tenancy.subscriptions.cancel",
        @"
        UPDATE fn_tenancy_tenant_subscription
        SET Status = @Status,
            CancelledAtUtc = @CancelledAtUtc,
            UpdatedAtUtc = @UpdatedAtUtc,
            Version = Version + 1
        WHERE Id = @Id
          AND TenantId = @TenantId
          AND Version = @Version
        ",
        SqlDataScope.HostOnly);

    public static readonly SqlStatement ActivateFromPayment = new(
        "tenancy.subscriptions.activate_from_payment",
        @"
        UPDATE fn_tenancy_tenant_subscription
        SET Status = @Status,
            UpdatedAtUtc = @UpdatedAtUtc,
            Version = Version + 1
        WHERE Id = @Id
          AND TenantId = @TenantId
          AND Version = @Version
        ",
        SqlDataScope.HostOnly);
}

internal sealed record TenantSubscriptionRecord(
    Guid Id,
    Guid TenantId,
    Guid? PackageId,
    string Status,
    DateTimeOffset? TrialEndsAtUtc,
    DateTimeOffset CurrentPeriodStartUtc,
    DateTimeOffset CurrentPeriodEndUtc,
    DateTimeOffset? CancelledAtUtc,
    int Version);
