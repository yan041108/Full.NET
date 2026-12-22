using Full.NET.Data.Abstractions;

namespace Full.NET.Modules.Payments.Persistence;

/// <summary>支付订单管理 SQL。</summary>
internal static class PaymentOrderSql
{
    private const string SelectColumns = """
        orders.Id,
               orders.TenantId,
               orders.MerchantConfigId,
               orders.ChannelKey,
               orders.OutTradeNo,
               orders.TradeStateKey,
               orders.AmountMinor,
               orders.Currency,
               orders.Subject,
               orders.Description,
               orders.CodeUrl,
               orders.ProviderTransactionId,
               orders.FailMessage,
               orders.CreatedAtUtc,
               orders.UpdatedAtUtc,
               orders.PaidAtUtc,
               orders.Version,
               orders.IdempotencyKey,
               orders.RequestHash
        """;

    public static readonly SqlStatement Insert = new(
        "payments.insert_order",
        """
        INSERT INTO fn_payment_order
            (Id, TenantId, MerchantConfigId, ChannelKey, OutTradeNo, TradeStateKey, AmountMinor,
             Currency, Subject, Description, CodeUrl, ProviderTransactionId, FailMessage,
             CreatedAtUtc, UpdatedAtUtc, PaidAtUtc, Version, IdempotencyKey, RequestHash)
        VALUES
            (@Id, @TenantId, @MerchantConfigId, @ChannelKey, @OutTradeNo, @TradeStateKey, @AmountMinor,
             @Currency, @Subject, @Description, @CodeUrl, @ProviderTransactionId, @FailMessage,
             @CreatedAtUtc, @UpdatedAtUtc, @PaidAtUtc, @Version, @IdempotencyKey, @RequestHash)
        """,
        SqlDataScope.HostOnly);

    /// <summary>创建重放读取原订单；唯一键线性化并发请求。</summary>
    public static readonly SqlStatement FindByIdempotencyKey = new("payments.find_order_by_idempotency_key",
        $"SELECT {SelectColumns} FROM fn_payment_order AS orders WHERE orders.TenantId=@TenantId AND orders.IdempotencyKey=@IdempotencyKey",
        SqlDataScope.HostOnly);

    public static readonly SqlStatement FindById = new(
        "payments.find_order_by_id",
        $"""
        SELECT {SelectColumns}
        FROM fn_payment_order AS orders
        WHERE orders.Id = @OrderId
        """,
        SqlDataScope.HostOnly);

    public static readonly SqlStatement FindByOutTradeNo = new(
        "payments.find_order_by_out_trade_no",
        $"""
        SELECT {SelectColumns}
        FROM fn_payment_order AS orders
        WHERE orders.OutTradeNo = @OutTradeNo
        """,
        SqlDataScope.HostOnly);

    public static readonly SqlStatement UpdateTradeState = new(
        "payments.update_order_trade_state",
        """
        UPDATE fn_payment_order
        SET TradeStateKey = @TradeStateKey,
            ProviderTransactionId = COALESCE(@ProviderTransactionId, ProviderTransactionId),
            FailMessage = @FailMessage,
            UpdatedAtUtc = @UpdatedAtUtc,
            PaidAtUtc = COALESCE(@PaidAtUtc, PaidAtUtc),
            Version = Version + 1
        WHERE Id = @OrderId
          AND Version = @Version
        """,
        SqlDataScope.HostOnly);

    public static readonly SqlStatement UpdateProviderResult = new(
        "payments.update_order_provider_result",
        """
        UPDATE fn_payment_order
        SET TradeStateKey = @TradeStateKey,
            CodeUrl = @CodeUrl,
            ProviderTransactionId = @ProviderTransactionId,
            FailMessage = @FailMessage,
            UpdatedAtUtc = @UpdatedAtUtc,
            Version = Version + 1
        WHERE Id = @OrderId
          AND Version = @Version
        """,
        SqlDataScope.HostOnly);

    /// <summary>按期望状态领取订单，保证并发退款只有一方能进入渠道调用。</summary>
    public static readonly SqlStatement ClaimTradeState = new(
        "payments.claim_order_trade_state",
        """
        UPDATE fn_payment_order
        SET TradeStateKey = @TradeStateKey,
            FailMessage = @FailMessage,
            UpdatedAtUtc = @UpdatedAtUtc,
            Version = Version + 1
        WHERE Id = @OrderId
          AND Version = @Version
          AND TradeStateKey = @ExpectedTradeStateKey
        """,
        SqlDataScope.HostOnly);

    public static readonly SqlStatement CountSqlServer = new(
        "payments.count_orders.sql_server",
        """
        SELECT COUNT(1)
        FROM fn_payment_order AS orders
        WHERE (@TenantId IS NULL OR orders.TenantId = @TenantId)
          AND (@TradeStateKey IS NULL OR orders.TradeStateKey = @TradeStateKey)
          AND (@OutTradeNoContains IS NULL OR orders.OutTradeNo LIKE '%' + @OutTradeNoContains + '%')
          AND (@FromUtc IS NULL OR orders.CreatedAtUtc >= @FromUtc)
          AND (@ToUtc IS NULL OR orders.CreatedAtUtc <= @ToUtc)
        """,
        SqlDataScope.HostOnly);

    public static readonly SqlStatement ListSqlServer = new(
        "payments.list_orders.sql_server",
        $"""
        SELECT {SelectColumns}
        FROM fn_payment_order AS orders
        WHERE (@TenantId IS NULL OR orders.TenantId = @TenantId)
          AND (@TradeStateKey IS NULL OR orders.TradeStateKey = @TradeStateKey)
          AND (@OutTradeNoContains IS NULL OR orders.OutTradeNo LIKE '%' + @OutTradeNoContains + '%')
          AND (@FromUtc IS NULL OR orders.CreatedAtUtc >= @FromUtc)
          AND (@ToUtc IS NULL OR orders.CreatedAtUtc <= @ToUtc)
        ORDER BY orders.CreatedAtUtc DESC, orders.Id
        OFFSET @Offset ROWS FETCH NEXT @PageSize ROWS ONLY
        """,
        SqlDataScope.HostOnly);

    public static readonly SqlStatement CountMySql = new(
        "payments.count_orders.mysql",
        """
        SELECT COUNT(1)
        FROM fn_payment_order AS orders
        WHERE (@TenantId IS NULL OR orders.TenantId = @TenantId)
          AND (@TradeStateKey IS NULL OR orders.TradeStateKey = @TradeStateKey)
          AND (@OutTradeNoContains IS NULL OR orders.OutTradeNo LIKE CONCAT('%', @OutTradeNoContains, '%'))
          AND (@FromUtc IS NULL OR orders.CreatedAtUtc >= @FromUtc)
          AND (@ToUtc IS NULL OR orders.CreatedAtUtc <= @ToUtc)
        """,
        SqlDataScope.HostOnly);

    public static readonly SqlStatement ListMySql = new(
        "payments.list_orders.mysql",
        $"""
        SELECT {SelectColumns}
        FROM fn_payment_order AS orders
        WHERE (@TenantId IS NULL OR orders.TenantId = @TenantId)
          AND (@TradeStateKey IS NULL OR orders.TradeStateKey = @TradeStateKey)
          AND (@OutTradeNoContains IS NULL OR orders.OutTradeNo LIKE CONCAT('%', @OutTradeNoContains, '%'))
          AND (@FromUtc IS NULL OR orders.CreatedAtUtc >= @FromUtc)
          AND (@ToUtc IS NULL OR orders.CreatedAtUtc <= @ToUtc)
        ORDER BY orders.CreatedAtUtc DESC, orders.Id
        LIMIT @PageSize OFFSET @Offset
        """,
        SqlDataScope.HostOnly);

    /// <summary>同一往返返回订单总数与当前页。</summary>
    public static readonly SqlStatement PageSqlServer = new(
        "payments.page_orders.sql_server",
        CountSqlServer.Text.TrimEnd() + ";\n" + ListSqlServer.Text,
        SqlDataScope.HostOnly);

    /// <summary>同一往返返回订单总数与当前页。</summary>
    public static readonly SqlStatement PageMySql = new(
        "payments.page_orders.mysql",
        CountMySql.Text.TrimEnd() + ";\n" + ListMySql.Text,
        SqlDataScope.HostOnly);
}
