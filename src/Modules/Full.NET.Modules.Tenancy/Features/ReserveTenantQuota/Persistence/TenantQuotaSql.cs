using Full.NET.Data.Abstractions;

namespace Full.NET.Modules.Tenancy.Features.ReserveTenantQuota.Persistence;

/// <summary>配额指标、预留状态和历史对账使用的参数化 SQL。</summary>
internal static class TenantQuotaSql
{
    /// <summary>归还原消费的已用额度；版本和下界共同防止并发超扣。</summary>
    public static readonly SqlStatement CancelConsumedMetric = new(
        "tenancy.quota.cancel_consumed_metric",
        """
        UPDATE fn_tenancy_quota_metric
        SET UsedValue = UsedValue - @Amount, UpdatedAtUtc = @UpdatedAtUtc, Version = Version + 1
        WHERE Id = @MetricId AND TenantId = @TenantId AND MetricCode = @MetricCode
          AND UsedValue >= @Amount AND Version = @Version
        """, SqlDataScope.HostOnly);

    /// <summary>只有原始 Confirmed 消费能进入 Cancelled；迟到确认不得复活已撤销消费。</summary>
    public static readonly SqlStatement CancelConsumption = new(
        "tenancy.quota.cancel_consumption",
        """
        UPDATE fn_tenancy_quota_reservation
        SET Status = @Status, UpdatedAtUtc = @UpdatedAtUtc, Version = Version + 1
        WHERE Id = @ReservationId AND TenantId = @TenantId AND MetricCode = @MetricCode
          AND Status = @ExpectedStatus AND Version = @Version
        """, SqlDataScope.HostOnly);

    public static readonly SqlStatement ListBaselinePageSqlServer = new(
        "tenancy.quota.baseline_page.sqlserver",
        """
        SELECT metric.Id, metric.TenantId, metric.MetricCode, metric.PeriodKey,
               metric.LimitValue, metric.UsedValue, metric.ReservedValue, metric.Version
        FROM fn_tenancy_quota_metric metric
        WHERE metric.MetricCode = @MetricCode AND metric.PeriodKey = @PeriodKey
          AND (@AfterTenantId IS NULL OR metric.TenantId > @AfterTenantId)
        UNION ALL
        SELECT CAST(NULL AS uniqueidentifier) AS Id, tenant.Id AS TenantId, @MetricCode AS MetricCode, @PeriodKey AS PeriodKey,
               @DefaultLimit AS LimitValue, 0 AS UsedValue, 0 AS ReservedValue, 0 AS Version
        FROM fn_tenancy_tenant tenant
        WHERE tenant.LifecycleStatus = @LifecycleStatus AND (@AfterTenantId IS NULL OR tenant.Id > @AfterTenantId)
          AND NOT EXISTS (SELECT 1 FROM fn_tenancy_quota_metric existing
              WHERE existing.TenantId = tenant.Id AND existing.MetricCode = @MetricCode AND existing.PeriodKey = @PeriodKey)
        ORDER BY TenantId
        OFFSET 0 ROWS FETCH NEXT @Take ROWS ONLY
        """, SqlDataScope.HostOnly);

    public static readonly SqlStatement ListBaselinePageMySql = new(
        "tenancy.quota.baseline_page.mysql",
        """
        SELECT metric.Id, metric.TenantId, metric.MetricCode, metric.PeriodKey,
               metric.LimitValue, metric.UsedValue, metric.ReservedValue, metric.Version
        FROM fn_tenancy_quota_metric metric
        WHERE metric.MetricCode = @MetricCode AND metric.PeriodKey = @PeriodKey
          AND (@AfterTenantId IS NULL OR metric.TenantId > @AfterTenantId)
        UNION ALL
        SELECT CAST(NULL AS BINARY(16)) AS Id, tenant.Id AS TenantId, @MetricCode AS MetricCode, @PeriodKey AS PeriodKey,
               @DefaultLimit AS LimitValue, 0 AS UsedValue, 0 AS ReservedValue, 0 AS Version
        FROM fn_tenancy_tenant tenant
        WHERE tenant.LifecycleStatus = @LifecycleStatus AND (@AfterTenantId IS NULL OR tenant.Id > @AfterTenantId)
          AND NOT EXISTS (SELECT 1 FROM fn_tenancy_quota_metric existing
              WHERE existing.TenantId = tenant.Id AND existing.MetricCode = @MetricCode AND existing.PeriodKey = @PeriodKey)
        ORDER BY TenantId
        LIMIT @Take
        """, SqlDataScope.HostOnly);

    // 直接投影表上的 UUID 列，保留驱动读取 Binary16 所需的列元数据；缺失指标的 Id 仍为 NULL。
    public static readonly SqlStatement ListBaselinePageDistributed = new(
        "tenancy.quota.baseline_page.distributed",
        """
        SELECT metric.Id, tenant.Id AS TenantId, @MetricCode AS MetricCode, @PeriodKey AS PeriodKey,
               COALESCE(metric.LimitValue, @DefaultLimit) AS LimitValue,
               COALESCE(metric.UsedValue, 0) AS UsedValue,
               COALESCE(metric.ReservedValue, 0) AS ReservedValue,
               COALESCE(metric.Version, 0) AS Version
        FROM fn_tenancy_tenant tenant
        LEFT JOIN fn_tenancy_quota_metric metric
          ON metric.TenantId = tenant.Id AND metric.MetricCode = @MetricCode AND metric.PeriodKey = @PeriodKey
        WHERE (@AfterTenantId IS NULL OR tenant.Id > @AfterTenantId)
          AND (metric.Id IS NOT NULL OR tenant.LifecycleStatus = @LifecycleStatus)
        ORDER BY tenant.Id
        LIMIT @Take
        """, SqlDataScope.HostOnly);

    public static readonly SqlStatement FindMetric = new(
        "tenancy.quota.find_metric",
        """
        SELECT Id, TenantId, MetricCode, PeriodKey, LimitValue, UsedValue, ReservedValue, Version, SourceSubscriptionId
        FROM fn_tenancy_quota_metric
        WHERE TenantId = @TenantId
          AND MetricCode = @MetricCode
          AND PeriodKey = @PeriodKey
        """,
        SqlDataScope.HostOnly);

    // 必须同时匹配预留的租户、指标和物理记录，不能退回当前周期。
    public static readonly SqlStatement FindBoundMetric = new(
        "tenancy.quota.find_bound_metric",
        """
        SELECT Id, TenantId, MetricCode, PeriodKey, LimitValue, UsedValue, ReservedValue, Version, SourceSubscriptionId
        FROM fn_tenancy_quota_metric
        WHERE Id = @MetricId AND TenantId = @TenantId AND MetricCode = @MetricCode
        """,
        SqlDataScope.HostOnly);

    public static readonly SqlStatement ListMetricsByTenant = new(
        "tenancy.quota.list_metrics_by_tenant",
        """
        SELECT Id, TenantId, MetricCode, PeriodKey, LimitValue, UsedValue, ReservedValue, Version, SourceSubscriptionId
        FROM fn_tenancy_quota_metric
        WHERE TenantId = @TenantId
        ORDER BY MetricCode, PeriodKey, Id
        """,
        SqlDataScope.HostOnly);

    public static readonly SqlStatement UpdateMetricLimit = new(
        "tenancy.quota.update_metric_limit",
        """
        UPDATE fn_tenancy_quota_metric
        SET LimitValue = @LimitValue,
            SourceSubscriptionId = NULL,
            UpdatedAtUtc = @UpdatedAtUtc,
            Version = Version + 1
        WHERE Id = @MetricId
          AND Version = @Version
        """,
        SqlDataScope.HostOnly);

    public static readonly SqlStatement ListMetricsByMetricCode = new(
        "tenancy.quota.list_metrics_by_metric_code",
        """
        SELECT Id, TenantId, MetricCode, PeriodKey, LimitValue, UsedValue, ReservedValue, Version, SourceSubscriptionId
        FROM fn_tenancy_quota_metric
        WHERE MetricCode = @MetricCode
          AND PeriodKey = @PeriodKey
        ORDER BY TenantId, Id
        """,
        SqlDataScope.HostOnly);

    public static readonly SqlStatement ListActiveTenantsMissingQuotaMetric = new(
        "tenancy.quota.list_active_tenants_missing_metric",
        """
        SELECT tenant.Id AS TenantId
        FROM fn_tenancy_tenant AS tenant
        WHERE tenant.LifecycleStatus = @LifecycleStatus
          AND NOT EXISTS (
              SELECT 1
              FROM fn_tenancy_quota_metric AS metric
              WHERE metric.TenantId = tenant.Id
                AND metric.MetricCode = @MetricCode
                AND metric.PeriodKey = @PeriodKey)
        ORDER BY tenant.Id
        """,
        SqlDataScope.HostOnly);

    public static readonly SqlStatement UpdateMetricUsedValue = new(
        "tenancy.quota.update_metric_used_value",
        """
        UPDATE fn_tenancy_quota_metric
        SET UsedValue = @UsedValue,
            UpdatedAtUtc = @UpdatedAtUtc,
            Version = Version + 1
        WHERE Id = @MetricId
          AND ReservedValue = 0
          AND UsedValue <> @UsedValue
          AND Version = @Version
        """,
        SqlDataScope.HostOnly);

    public static readonly SqlStatement InsertMetric = new(
        "tenancy.quota.insert_metric",
        """
        INSERT INTO fn_tenancy_quota_metric
            (Id, TenantId, MetricCode, PeriodKey, LimitValue, UsedValue, ReservedValue,
             CreatedAtUtc, UpdatedAtUtc, Version)
        VALUES
            (@Id, @TenantId, @MetricCode, @PeriodKey, @LimitValue, @UsedValue, 0,
             @CreatedAtUtc, @UpdatedAtUtc, 1)
        """,
        SqlDataScope.HostOnly);

    public static readonly SqlStatement ReserveMetric = new(
        "tenancy.quota.reserve_metric",
        """
        UPDATE fn_tenancy_quota_metric
        SET ReservedValue = ReservedValue + @Amount,
            UpdatedAtUtc = @UpdatedAtUtc,
            Version = Version + 1
        WHERE Id = @MetricId
          AND UsedValue + ReservedValue + @Amount <= LimitValue
          AND Version = @Version
          AND (SourceSubscriptionId IS NULL OR EXISTS (
              SELECT 1 FROM fn_tenancy_tenant_subscription subscription
              INNER JOIN fn_tenancy_subscription_invoice invoice ON invoice.Id=subscription.Id AND invoice.TenantId=subscription.TenantId
              WHERE subscription.Id=fn_tenancy_quota_metric.SourceSubscriptionId AND subscription.TenantId=fn_tenancy_quota_metric.TenantId
                AND invoice.Phase='Applied' AND subscription.Status IN ('Active','Cancelled')
                AND subscription.CurrentPeriodStartUtc<=@UpdatedAtUtc AND subscription.CurrentPeriodEndUtc>@UpdatedAtUtc))
        """,
        SqlDataScope.HostOnly);

    public static readonly SqlStatement ConfirmMetric = new(
        "tenancy.quota.confirm_metric",
        """
        UPDATE fn_tenancy_quota_metric
        SET UsedValue = UsedValue + @Amount,
            ReservedValue = ReservedValue - @Amount,
            UpdatedAtUtc = @UpdatedAtUtc,
            Version = Version + 1
        WHERE Id = @MetricId
          AND ReservedValue >= @Amount
          AND Version = @Version
          AND (SourceSubscriptionId IS NULL OR EXISTS (
              SELECT 1 FROM fn_tenancy_tenant_subscription subscription
              INNER JOIN fn_tenancy_subscription_invoice invoice ON invoice.Id=subscription.Id AND invoice.TenantId=subscription.TenantId
              WHERE subscription.Id=fn_tenancy_quota_metric.SourceSubscriptionId AND subscription.TenantId=fn_tenancy_quota_metric.TenantId
                AND invoice.Phase='Applied' AND subscription.Status IN ('Active','Cancelled')
                AND subscription.CurrentPeriodStartUtc<=@UpdatedAtUtc AND subscription.CurrentPeriodEndUtc>@UpdatedAtUtc))
        """,
        SqlDataScope.HostOnly);

    public static readonly SqlStatement ReleaseMetric = new(
        "tenancy.quota.release_metric",
        """
        UPDATE fn_tenancy_quota_metric
        SET ReservedValue = ReservedValue - @Amount,
            UpdatedAtUtc = @UpdatedAtUtc,
            Version = Version + 1
        WHERE Id = @MetricId
          AND ReservedValue >= @Amount
          AND Version = @Version
        """,
        SqlDataScope.HostOnly);

    // 旧协议没有指标，只有租户内操作键唯一时才返回；不按排序随意选取重复记录。
    public static readonly SqlStatement FindReservationByTenantOperation = new(
        "tenancy.quota.find_reservation_by_tenant_operation",
        """
        SELECT reservation.Id, reservation.TenantId, reservation.MetricCode, reservation.OperationId,
               reservation.Amount, reservation.Status, reservation.ExpiresAtUtc, reservation.Version, reservation.MetricId
        FROM fn_tenancy_quota_reservation AS reservation
        WHERE reservation.TenantId = @TenantId
          AND reservation.OperationId = @OperationId
          AND NOT EXISTS (
              SELECT 1 FROM fn_tenancy_quota_reservation AS otherReservation
              WHERE otherReservation.TenantId = reservation.TenantId
                AND otherReservation.OperationId = reservation.OperationId
                AND otherReservation.Id <> reservation.Id
          )
        """,
        SqlDataScope.HostOnly);

    public static readonly SqlStatement FindReservationByOperation = new(
        "tenancy.quota.find_reservation_by_operation",
        """
        SELECT Id, TenantId, MetricCode, OperationId, Amount, Status, ExpiresAtUtc, Version, MetricId
        FROM fn_tenancy_quota_reservation
        WHERE TenantId = @TenantId
          AND MetricCode = @MetricCode
          AND OperationId = @OperationId
        """,
        SqlDataScope.HostOnly);

    public static readonly SqlStatement InsertReservation = new(
        "tenancy.quota.insert_reservation",
        """
        INSERT INTO fn_tenancy_quota_reservation
            (Id, TenantId, MetricId, MetricCode, OperationId, Amount, Status, ExpiresAtUtc,
             CreatedAtUtc, UpdatedAtUtc, Version)
        VALUES
            (@Id, @TenantId, @MetricId, @MetricCode, @OperationId, @Amount, @Status, @ExpiresAtUtc,
             @CreatedAtUtc, @UpdatedAtUtc, 1)
        """,
        SqlDataScope.HostOnly);

    /// <summary>SQL Server 按标识游标分批读取尚未绑定指标的历史预留。</summary>
    public static readonly SqlStatement ListReservationsWithNullMetricId = new(
        "tenancy.quota.list_reservations_null_metric_id",
        """
        SELECT TOP (500) Id, TenantId, MetricCode, Version
        FROM fn_tenancy_quota_reservation
        WHERE MetricId IS NULL AND (@AfterId IS NULL OR Id > @AfterId)
        ORDER BY Id
        """,
        SqlDataScope.HostOnly);

    /// <summary>MySQL 方言使用 LIMIT 保持同样的有界扫描与游标顺序。</summary>
    public static readonly SqlStatement ListReservationsWithNullMetricIdMySql = new(
        "tenancy.quota.list_reservations_null_metric_id.mysql",
        """
        SELECT Id, TenantId, MetricCode, Version
        FROM fn_tenancy_quota_reservation
        WHERE MetricId IS NULL AND (@AfterId IS NULL OR Id > @AfterId)
        ORDER BY Id LIMIT 500
        """,
        SqlDataScope.HostOnly);

    /// <summary>仅补写仍为空且版本未变的指标标识，不覆盖并发修复或修改额度计数。</summary>
    public static readonly SqlStatement UpdateReservationMetricId = new(
        "tenancy.quota.update_reservation_metric_id",
        """
        UPDATE fn_tenancy_quota_reservation
        SET MetricId = @MetricId,
            UpdatedAtUtc = @UpdatedAtUtc,
            Version = Version + 1
        WHERE Id = @ReservationId
          AND MetricId IS NULL
          AND Version = @Version
        """,
        SqlDataScope.HostOnly);

    public static readonly SqlStatement UpdateReservationStatus = new(
        "tenancy.quota.update_reservation_status",
        """
        UPDATE fn_tenancy_quota_reservation
        SET Status = @Status,
            UpdatedAtUtc = @UpdatedAtUtc,
            Version = Version + 1
        WHERE Id = @ReservationId
          AND Version = @Version
        """,
        SqlDataScope.HostOnly);
}

/// <summary>历史预留对账投影，由静态物化器按 SQL 列序读取，不进入公开契约。</summary>
internal sealed record OutstandingReservationRow(Guid Id, Guid TenantId, string MetricCode, int Version);

internal sealed record TenantQuotaMetricBackfillCandidate(Guid TenantId);

internal sealed record TenantQuotaMetricRecord(
    Guid Id,
    Guid TenantId,
    string MetricCode,
    string PeriodKey,
    long LimitValue,
    long UsedValue,
    long ReservedValue,
    int Version,
    Guid? SourceSubscriptionId = null);

/// <summary>对账读取投影；指标尚未供给时 Id 为 null，不用空 UUID 冒充已分配的持久化标识。</summary>
internal sealed record TenantQuotaUsageBaselineRecord(
    Guid? Id,
    Guid TenantId,
    string MetricCode,
    string PeriodKey,
    long LimitValue,
    long UsedValue,
    long ReservedValue,
    int Version)
{
    // UNION 可将 MySQL Version 提升为 bigint；JIT 属性映射与 Native 显式读取保持同一逻辑类型。
    public TenantQuotaUsageBaselineRecord() : this(null, default, string.Empty, string.Empty, 0, 0, 0, 0) { }
}

internal sealed record TenantQuotaReservationRecord(
    Guid Id,
    Guid TenantId,
    string MetricCode,
    string OperationId,
    long Amount,
    string Status,
    DateTimeOffset ExpiresAtUtc,
    int Version,
    Guid? MetricId = null);
