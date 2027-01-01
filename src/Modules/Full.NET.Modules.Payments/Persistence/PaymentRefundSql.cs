using Full.NET.Data.Abstractions;

namespace Full.NET.Modules.Payments.Persistence;

/// <summary>支付退款管理 SQL。</summary>
internal static class PaymentRefundSql
{
    private const string SelectColumns = """
        refunds.Id,
               refunds.TenantId,
               refunds.OrderId,
               refunds.MerchantConfigId,
               refunds.OutTradeNo,
               refunds.OutRefundNo,
               refunds.RefundStateKey,
               refunds.AmountMinor,
               refunds.Currency,
               refunds.Reason,
               refunds.ProviderRefundId,
               refunds.FailMessage,
               refunds.CreatedAtUtc,
               refunds.UpdatedAtUtc,
               refunds.CompletedAtUtc,
               refunds.Version
        """;

    public static readonly SqlStatement Insert = new(
        "payments.insert_refund",
        """
        INSERT INTO fn_payment_refund
            (Id, TenantId, OrderId, MerchantConfigId, OutTradeNo, OutRefundNo, RefundStateKey,
             AmountMinor, Currency, Reason, ProviderRefundId, FailMessage,
             CreatedAtUtc, UpdatedAtUtc, CompletedAtUtc, Version)
        VALUES
            (@Id, @TenantId, @OrderId, @MerchantConfigId, @OutTradeNo, @OutRefundNo, @RefundStateKey,
             @AmountMinor, @Currency, @Reason, @ProviderRefundId, @FailMessage,
             @CreatedAtUtc, @UpdatedAtUtc, @CompletedAtUtc, @Version)
        """,
        SqlDataScope.HostOnly);

    public static readonly SqlStatement FindById = new(
        "payments.find_refund_by_id",
        $"""
        SELECT {SelectColumns}
        FROM fn_payment_refund AS refunds
        WHERE refunds.Id = @RefundId
        """,
        SqlDataScope.HostOnly);

    public static readonly SqlStatement FindByRequest = new("payments.find_refund_by_request", $"""
        SELECT {SelectColumns} FROM fn_payment_refund AS refunds
        WHERE refunds.OutRefundNo = @OutRefundNo
        """, SqlDataScope.HostOnly);

    public static readonly SqlStatement SuccessfulTotal = new("payments.successful_refund_total", """
        SELECT COALESCE(SUM(AmountMinor), 0) FROM fn_payment_refund
        WHERE OrderId = @OrderId AND RefundStateKey = 'succeeded'
        """, SqlDataScope.HostOnly);

    public static readonly SqlStatement FirstSucceeded = new("payments.first_successful_refund", $"""
        SELECT {SelectColumns} FROM fn_payment_refund refunds
        WHERE refunds.Id = (
            SELECT ranked.Id FROM (
                SELECT Id, ROW_NUMBER() OVER (ORDER BY CompletedAtUtc, CreatedAtUtc, Id) AS SuccessNo
                FROM fn_payment_refund
                WHERE OrderId = @OrderId AND TenantId = @TenantId AND MerchantConfigId = @MerchantConfigId
                  AND Currency = @Currency AND RefundStateKey = 'succeeded' AND CompletedAtUtc IS NOT NULL
            ) ranked WHERE ranked.SuccessNo = 1
        )
        """, SqlDataScope.HostOnly);

    public static readonly SqlStatement Totals = new("payments.refund_totals", """
        SELECT o.Id, o.AmountMinor, o.Currency, o.Version,
            COALESCE(SUM(CASE WHEN r.RefundStateKey = 'succeeded' THEN r.AmountMinor ELSE 0 END), 0) AS SucceededMinor,
            COALESCE(SUM(CASE WHEN r.RefundStateKey IN ('created', 'provider_unknown', 'processing')
                OR (r.RefundStateKey = 'failed' AND r.ProviderRefundId IS NOT NULL AND r.ProviderRefundId <> '')
                THEN r.AmountMinor ELSE 0 END), 0) AS InFlightMinor
        FROM fn_payment_order o
        LEFT JOIN fn_payment_refund r ON r.OrderId = o.Id
        WHERE o.Id = @OrderId
        GROUP BY o.Id, o.AmountMinor, o.Currency, o.Version
        """, SqlDataScope.HostOnly);

    public static readonly SqlStatement UpdateProviderResult = new(
        "payments.update_refund_provider_result",
        """
        UPDATE fn_payment_refund
        SET RefundStateKey = @RefundStateKey,
            ProviderRefundId = @ProviderRefundId,
            FailMessage = @FailMessage,
            UpdatedAtUtc = @UpdatedAtUtc,
            CompletedAtUtc = @CompletedAtUtc,
            Version = Version + 1
        WHERE Id = @RefundId
          AND Version = @Version
        """,
        SqlDataScope.HostOnly);

    /// <summary>领取已提交的退款意图，避免崩溃恢复窗口内两个请求同时调用渠道。</summary>
    public static readonly SqlStatement ClaimInvocation = new(
        "payments.claim_refund_invocation",
        """
        UPDATE fn_payment_refund
        SET RefundStateKey = 'created', UpdatedAtUtc = @UpdatedAtUtc,
            Version = Version + 1
        WHERE Id = @RefundId
          AND Version = @Version
          AND RefundStateKey IN ('created', 'provider_unknown')
        """,
        SqlDataScope.HostOnly);

    /// <summary>列出仍需收敛的原意图。渠道异常退款保有渠道编号，提交被拒的历史失败行不参与。</summary>
    public static readonly SqlStatement ListUnsettledByOrderId = new(
        "payments.list_unsettled_refunds_by_order",
        $"""
        SELECT {SelectColumns} FROM fn_payment_refund AS refunds
        WHERE refunds.OrderId = @OrderId
          AND (refunds.RefundStateKey IN ('created', 'provider_unknown', 'processing')
            OR (refunds.RefundStateKey = 'failed' AND refunds.ProviderRefundId IS NOT NULL AND refunds.ProviderRefundId <> ''))
        ORDER BY refunds.CreatedAtUtc DESC, refunds.Id
        """, SqlDataScope.HostOnly);

    public static readonly string CountSqlServer = """
        SELECT COUNT(1)
        FROM fn_payment_refund AS refunds
        WHERE (@TenantId IS NULL OR refunds.TenantId = @TenantId)
          AND (@OrderId IS NULL OR refunds.OrderId = @OrderId)
          AND (@RefundStateKey IS NULL OR refunds.RefundStateKey = @RefundStateKey)
        """;

    public static readonly string ListSqlServer = $"""
        SELECT {SelectColumns}
        FROM fn_payment_refund AS refunds
        WHERE (@TenantId IS NULL OR refunds.TenantId = @TenantId)
          AND (@OrderId IS NULL OR refunds.OrderId = @OrderId)
          AND (@RefundStateKey IS NULL OR refunds.RefundStateKey = @RefundStateKey)
        ORDER BY refunds.CreatedAtUtc DESC, refunds.Id
        OFFSET @Offset ROWS FETCH NEXT @PageSize ROWS ONLY
        """;

    public static readonly string CountMySql = """
        SELECT COUNT(1)
        FROM fn_payment_refund AS refunds
        WHERE (@TenantId IS NULL OR refunds.TenantId = @TenantId)
          AND (@OrderId IS NULL OR refunds.OrderId = @OrderId)
          AND (@RefundStateKey IS NULL OR refunds.RefundStateKey = @RefundStateKey)
        """;

    public static readonly string ListMySql = $"""
        SELECT {SelectColumns}
        FROM fn_payment_refund AS refunds
        WHERE (@TenantId IS NULL OR refunds.TenantId = @TenantId)
          AND (@OrderId IS NULL OR refunds.OrderId = @OrderId)
          AND (@RefundStateKey IS NULL OR refunds.RefundStateKey = @RefundStateKey)
        ORDER BY refunds.CreatedAtUtc DESC, refunds.Id
        LIMIT @PageSize OFFSET @Offset
        """;

    // 保持 COUNT 与分页条件相同，先读总数，越界空页仍能返回真实总数。
    public static readonly SqlStatement PageSqlServer = new(
        "payments.page_refunds.sql_server", CountSqlServer.TrimEnd() + ";\n" + ListSqlServer, SqlDataScope.HostOnly);

    public static readonly SqlStatement PageMySql = new(
        "payments.page_refunds.mysql", CountMySql.TrimEnd() + ";\n" + ListMySql, SqlDataScope.HostOnly);
}
