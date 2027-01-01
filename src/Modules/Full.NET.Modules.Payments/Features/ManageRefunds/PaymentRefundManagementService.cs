using Full.NET.Abstractions.Ids;
using Full.NET.Abstractions.Messaging;
using Full.NET.Abstractions.Results;
using Full.NET.Abstractions.Time;
using Full.NET.Data.Abstractions;
using Full.NET.Modules.Payments.Connectivity;
using Full.NET.Modules.Payments.Contracts;
using Full.NET.Modules.Payments.Domain;
using Full.NET.Modules.Payments.Persistence;
using Full.NET.Modules.Payments.Features.SubscriptionBilling;

namespace Full.NET.Modules.Payments.Features.ManageRefunds;

/// <summary>支付退款创建与渠道调用；先领取订单并提交退款意图，再在事务外调用渠道。</summary>
/// <param name="queryExecutor">当前模块查询执行器。</param>
/// <param name="commandExecutor">当前模块写入执行器。</param>
/// <param name="transaction">本地命令事务。</param>
/// <param name="queries">退款响应查询服务。</param>
/// <param name="weChatNativePayClient">微信渠道客户端。</param>
/// <param name="clock">业务时钟。</param>
/// <param name="idGenerator">退款唯一标识生成器。</param>
internal sealed class PaymentRefundManagementService(
    IQueryExecutor queryExecutor,
    ICommandExecutor commandExecutor,
    ICommandTransaction transaction,
    PaymentRefundQueryService queries,
    IWeChatNativePayClient weChatNativePayClient,
    IClock clock,
    IIdGenerator idGenerator,
    PaymentFinancialFactPublisher facts)
{
    /// <summary>为指定订单创建退款并调用微信退款 API。</summary>
    /// <param name="orderId">订单标识。</param>
    /// <param name="request">退款请求。</param>
    /// <param name="cancellationToken">取消令牌。</param>
    /// <returns>退款详情或稳定业务错误。</returns>
    public async Task<Result<PaymentRefundResponse>> CreateForOrderAsync(
        Guid orderId,
        CreatePaymentRefundRequest request,
        CancellationToken cancellationToken = default)
    {
        if (request.RequestId == Guid.Empty || (request.RequestId.HasValue && request.AmountMinor is not > 0))
            return Result<PaymentRefundResponse>.Failure(ValidationFailure("A keyed refund requires an explicit positive amount.").Error!);
        var replay = await ReplayAsync(orderId, request, cancellationToken).ConfigureAwait(false);
        if (replay is not null)
            return replay;
        Result<PreparedPaymentRefund> prepared;
        try
        {
            prepared = await transaction.ExecuteResultAsync(token => PersistRefundIntentAsync(orderId, request, token),
                cancellationToken).ConfigureAwait(false);
        }
        catch (DataCommandException exception) when (exception.Kind == DataCommandFailureKind.UniqueConstraint && request.RequestId.HasValue)
        {
            return await ReplayAsync(orderId, request, cancellationToken).ConfigureAwait(false)
                ?? Result<PaymentRefundResponse>.Failure(RequestConflict());
        }
        if (!prepared.IsSuccess)
        {
            return await ReplayAsync(orderId, request, cancellationToken).ConfigureAwait(false)
                ?? Result<PaymentRefundResponse>.Failure(prepared.Error!);
        }

        var intent = prepared.Value!;
        WeChatRefundResult providerResult;
        try
        {
            // 退款请求不可回滚，必须发生在订单领取和退款意图提交之后。
            providerResult = await weChatNativePayClient.CreateDomesticRefundAsync(
                    intent.MerchantConfig,
                    intent.OutTradeNo,
                    intent.OutRefundNo,
                    intent.AmountMinor,
                    intent.OrderAmountMinor,
                    intent.Currency,
                    intent.Reason,
                    cancellationToken)
                .ConfigureAwait(false);
        }
        catch (Exception exception) when (UnknownExternalSideEffect.Matches(exception))
        {
            await TryPersistRefundOutcomeAsync(
                    intent,
                    PaymentRefundStateKeys.ProviderUnknown,
                    null,
                    exception.Message,
                    keepOrderRefunding: true,
                    cancellationToken)
                .ConfigureAwait(false);
            return UnknownRefund(exception.Message);
        }

        var refundStateKey = providerResult.Succeeded
            ? MapProviderRefundStatus(providerResult.StatusKey)
            : PaymentRefundStateKeys.Failed;
        try
        {
            var persisted = await TryPersistRefundOutcomeAsync(
                    intent,
                    refundStateKey,
                    providerResult.ProviderRefundId,
                    providerResult.FailMessage,
                    keepOrderRefunding: providerResult.Succeeded && refundStateKey != PaymentRefundStateKeys.Closed,
                    cancellationToken)
                .ConfigureAwait(false);
            if (!persisted)
            {
                return UnknownRefund("The payment refund could not be updated after provider invocation.");
            }
        }
        catch (Exception exception)
        {
            return UnknownRefund(exception.Message);
        }

        if (!providerResult.Succeeded)
        {
            return Result<PaymentRefundResponse>.Failure(new Error(
                PaymentErrorCodes.RefundProviderFailed,
                providerResult.FailMessage ?? "WeChat refund request failed.",
                ErrorType.Validation));
        }

        return await queries.GetByIdAsync(intent.RefundId, cancellationToken).ConfigureAwait(false);
    }

    private async Task<Result<PaymentRefundResponse>?> ReplayAsync(Guid orderId, CreatePaymentRefundRequest request,
        CancellationToken token)
    {
        if (request.RequestId is not Guid key)
            return null;
        var original = await queryExecutor.QuerySingleOrDefaultAsync<PaymentRefundRecord>(PaymentRefundSql.FindByRequest,
            PaymentSqlParameters.Create(("OutRefundNo", key.ToString("N"))), token).ConfigureAwait(false);
        if (original is null)
            return null;
        if (original.OrderId != orderId || original.AmountMinor != request.AmountMinor
            || !string.Equals(original.Reason, request.Reason?.Trim(), StringComparison.Ordinal))
            return Result<PaymentRefundResponse>.Failure(RequestConflict());
        return original.RefundStateKey is PaymentRefundStateKeys.Created or PaymentRefundStateKeys.ProviderUnknown
            ? null : Result<PaymentRefundResponse>.Success(PaymentRefundMapper.MapDetail(original));
    }

    private static Error RequestConflict() => new(PaymentErrorCodes.RefundRequestConflict,
        "The refund request does not match the original refund intent.", ErrorType.Conflict);

    /// <summary>在短事务中插入退款意图并领取订单，或恢复崩溃留下的可重试意图。</summary>
    /// <param name="orderId">订单标识。</param>
    /// <param name="request">退款请求。</param>
    /// <param name="cancellationToken">取消令牌。</param>
    /// <returns>已提交的退款意图；并发冲突时回滚且不调用渠道。</returns>
    private async Task<Result<PreparedPaymentRefund>> PersistRefundIntentAsync(
        Guid orderId,
        CreatePaymentRefundRequest request,
        CancellationToken cancellationToken)
    {
        var reason = request.Reason?.Trim() ?? string.Empty;
        if (reason.Length is 0 or > 128)
        {
            return ValidationFailure("Refund reason is required and must be at most 128 characters.");
        }

        var order = await queryExecutor.QuerySingleOrDefaultAsync<PaymentOrderRecord>(
                PaymentOrderSql.FindById,
                PaymentSqlParameters.Create(("OrderId", orderId)),
                cancellationToken)
            .ConfigureAwait(false);
        if (order is null)
        {
            return Result<PreparedPaymentRefund>.Failure(new Error(
                PaymentErrorCodes.OrderNotFound,
                "The payment order was not found.",
                ErrorType.NotFound));
        }

        var merchantConfig = await queryExecutor.QuerySingleOrDefaultAsync<PaymentMerchantConfigRecord>(
                PaymentMerchantConfigSql.FindById,
                PaymentSqlParameters.Create(("MerchantConfigId", order.MerchantConfigId)),
                cancellationToken)
            .ConfigureAwait(false);
        if (merchantConfig is null || !merchantConfig.IsEnabled)
        {
            return Result<PreparedPaymentRefund>.Failure(new Error(
                PaymentErrorCodes.MerchantConfigUnavailable,
                "Merchant configuration is unavailable.",
                ErrorType.Validation));
        }

        var channelError = PaymentRefundGuard.ValidateChannel(order, merchantConfig);
        if (channelError is not null)
            return Result<PreparedPaymentRefund>.Failure(channelError);

        if (order.TradeStateKey == PaymentTradeStateKeys.Refunding)
        {
            return await RecoverRefundIntentAsync(order, merchantConfig, request, cancellationToken)
                .ConfigureAwait(false);
        }

        if (order.TradeStateKey is not (PaymentTradeStateKeys.Succeeded or PaymentTradeStateKeys.Refunded))
        {
            return Result<PreparedPaymentRefund>.Failure(new Error(
                PaymentErrorCodes.OrderStateInvalid,
                "Only succeeded orders can be refunded.",
                ErrorType.Validation));
        }

        var successful = await queryExecutor.QuerySingleOrDefaultAsync<long>(PaymentRefundSql.SuccessfulTotal,
            PaymentSqlParameters.Create(("OrderId", order.Id)), cancellationToken).ConfigureAwait(false);
        if (successful < 0 || successful > order.AmountMinor || (order.TradeStateKey == PaymentTradeStateKeys.Refunded && successful == 0))
            return Result<PreparedPaymentRefund>.Failure(RequestConflict());
        if (successful > 0 && !request.RequestId.HasValue)
            return ValidationFailure("A follow-up refund requires an explicit request ID and amount.");
        var remaining = order.AmountMinor - successful;
        var refundAmount = request.AmountMinor ?? remaining;
        if (refundAmount <= 0 || refundAmount > remaining)
        {
            return ValidationFailure("Refund amount must be positive and not exceed the remaining paid amount.");
        }

        var now = clock.UtcNow;
        var refundId = idGenerator.NewId();
        var outRefundNo = BuildOutRefundNo(request.RequestId ?? refundId, now);
        // 在同一个订单版本上先领取额度，再写原意图。两步在同一个短事务提交。
        var claimed = await commandExecutor.ExecuteAsync(PaymentOrderSql.ClaimTradeState,
            PaymentSqlParameters.Create(("OrderId", order.Id), ("TradeStateKey", PaymentTradeStateKeys.Refunding),
                ("FailMessage", null), ("UpdatedAtUtc", now), ("Version", order.Version),
                ("ExpectedTradeStateKey", order.TradeStateKey)), cancellationToken).ConfigureAwait(false);
        if (claimed != 1)
            return Result<PreparedPaymentRefund>.Failure(new(PaymentErrorCodes.RefundInProgress,
                "Another refund request already claimed this order.", ErrorType.Conflict));
        await commandExecutor.ExecuteAsync(
                PaymentRefundSql.Insert,
                PaymentSqlParameters.Create(
                    ("Id", refundId),
                    ("TenantId", order.TenantId),
                    ("OrderId", order.Id),
                    ("MerchantConfigId", order.MerchantConfigId),
                    ("OutTradeNo", order.OutTradeNo),
                    ("OutRefundNo", outRefundNo),
                    ("RefundStateKey", PaymentRefundStateKeys.Created),
                    ("AmountMinor", refundAmount),
                    ("Currency", order.Currency),
                    ("Reason", reason),
                    ("ProviderRefundId", null),
                    ("FailMessage", null),
                    ("CreatedAtUtc", now),
                    ("UpdatedAtUtc", now),
                    ("CompletedAtUtc", null),
                    ("Version", 1)),
                cancellationToken)
            .ConfigureAwait(false);

        return Result<PreparedPaymentRefund>.Success(new PreparedPaymentRefund(
            refundId,
            order.Id,
            order.Version + 1,
            1,
            merchantConfig,
            order.OutTradeNo,
            outRefundNo,
            refundAmount,
            order.AmountMinor,
            order.Currency,
            reason,
            order.ProviderTransactionId,
            order.PaidAtUtc,
            order.TenantId,
            order.IdempotencyKey, successful));
    }

    /// <summary>恢复退款中订单上尚未完成的意图；租约未过期时拒绝并发调用。</summary>
    /// <param name="order">当前为退款中的订单。</param>
    /// <param name="merchantConfig">订单所属商户配置。</param>
    /// <param name="request">本次恢复参数；必须与单一原退款意图保持一致。</param>
    /// <param name="cancellationToken">取消令牌。</param>
    /// <returns>可重试的退款意图或冲突。</returns>
    private async Task<Result<PreparedPaymentRefund>> RecoverRefundIntentAsync(
        PaymentOrderRecord order,
        PaymentMerchantConfigRecord merchantConfig,
        CreatePaymentRefundRequest request,
        CancellationToken cancellationToken)
    {
        var unsettled = await queryExecutor.QueryAsync<PaymentRefundRecord>(
                PaymentRefundSql.ListUnsettledByOrderId,
                PaymentSqlParameters.Create(("OrderId", order.Id)),
                cancellationToken)
            .ConfigureAwait(false);
        var refund = unsettled.FirstOrDefault();
        if (refund is null || (unsettled.Count == 1
            && refund.RefundStateKey is not (PaymentRefundStateKeys.Created or PaymentRefundStateKeys.ProviderUnknown)))
        {
            return Result<PreparedPaymentRefund>.Failure(new Error(
                PaymentErrorCodes.OrderStateInvalid,
                "The order is already being refunded.",
                ErrorType.Validation));
        }

        // 订单处于退款中不代表本次参数已获确认；在领取和渠道调用之前核对单一原意图。
        if (unsettled.Count != 1 || refund.AmountMinor != (request.AmountMinor ?? order.AmountMinor)
            || (request.RequestId is Guid key && refund.OutRefundNo != key.ToString("N"))
            || !string.Equals(refund.Reason, request.Reason.Trim(), StringComparison.Ordinal)
            || !PaymentRefundGuard.MatchesOriginalOrder(order, refund))
        {
            return Result<PreparedPaymentRefund>.Failure(new Error(PaymentErrorCodes.RefundRequestConflict,
                "The refund request does not match the original refund intent.", ErrorType.Conflict));
        }

        if (refund.RefundStateKey == PaymentRefundStateKeys.Created
            && UnknownExternalSideEffect.HasActiveLease(refund.UpdatedAtUtc ?? refund.CreatedAtUtc, clock.UtcNow))
        {
            return Result<PreparedPaymentRefund>.Failure(new Error(
                PaymentErrorCodes.RefundInProgress,
                "A refund request is already invoking the payment provider.",
                ErrorType.Conflict));
        }

        var now = clock.UtcNow;
        var successful = await queryExecutor.QuerySingleOrDefaultAsync<long>(PaymentRefundSql.SuccessfulTotal,
            PaymentSqlParameters.Create(("OrderId", order.Id)), cancellationToken).ConfigureAwait(false);
        if (successful < 0 || successful > order.AmountMinor || refund.AmountMinor > order.AmountMinor - successful
            || successful > 0 && !request.RequestId.HasValue)
            return Result<PreparedPaymentRefund>.Failure(RequestConflict());
        var claimed = await commandExecutor.ExecuteAsync(
                PaymentRefundSql.ClaimInvocation,
                PaymentSqlParameters.Create(
                    ("RefundId", refund.Id),
                    ("UpdatedAtUtc", now),
                    ("Version", refund.Version)),
                cancellationToken)
            .ConfigureAwait(false);
        if (claimed == 0)
        {
            return Result<PreparedPaymentRefund>.Failure(new Error(
                PaymentErrorCodes.RefundInProgress,
                "Another refund request already claimed this refund intent.",
                ErrorType.Conflict));
        }

        return Result<PreparedPaymentRefund>.Success(new PreparedPaymentRefund(
            refund.Id,
            order.Id,
            order.Version,
            refund.Version + 1,
            merchantConfig,
            refund.OutTradeNo,
            refund.OutRefundNo,
            refund.AmountMinor,
            order.AmountMinor,
            refund.Currency,
            refund.Reason,
            order.ProviderTransactionId,
            order.PaidAtUtc,
            order.TenantId,
            order.IdempotencyKey, successful));
    }

    /// <summary>用独立短事务回写退款结果，并在明确失败时把订单从退款中释放回成功。</summary>
    /// <param name="intent">已提交的退款意图。</param>
    /// <param name="refundStateKey">退款状态。</param>
    /// <param name="providerRefundId">渠道退款标识。</param>
    /// <param name="failMessage">失败或未知摘要。</param>
    /// <param name="keepOrderRefunding">渠道已受理时保持订单退款中或已退款。</param>
    /// <param name="cancellationToken">取消令牌。</param>
    /// <returns>退款行更新成功时返回 true。</returns>
    private Task<bool> TryPersistRefundOutcomeAsync(
        PreparedPaymentRefund intent,
        string refundStateKey,
        string? providerRefundId,
        string? failMessage,
        bool keepOrderRefunding,
        CancellationToken cancellationToken) =>
        transaction.ExecuteAsync(
            async token =>
            {
                var now = clock.UtcNow;
                DateTimeOffset? completedAtUtc = refundStateKey == PaymentRefundStateKeys.Succeeded
                    ? now
                    : null;
                var affected = await commandExecutor.ExecuteAsync(
                        PaymentRefundSql.UpdateProviderResult,
                        PaymentSqlParameters.Create(
                            ("RefundId", intent.RefundId),
                            ("RefundStateKey", refundStateKey),
                            ("ProviderRefundId", providerRefundId),
                            ("FailMessage", failMessage),
                            ("UpdatedAtUtc", now),
                            ("CompletedAtUtc", completedAtUtc),
                            ("Version", intent.RefundVersion)),
                        token)
                    .ConfigureAwait(false);
                if (affected == 0)
                {
                    return false;
                }

                var orderState = refundStateKey == PaymentRefundStateKeys.Succeeded ? PaymentTradeStateKeys.Refunded
                    : keepOrderRefunding ? PaymentTradeStateKeys.Refunding
                    : intent.PreviouslyRefundedMinor > 0 ? PaymentTradeStateKeys.Refunded : PaymentTradeStateKeys.Succeeded;
                var orderUpdated = await commandExecutor.ExecuteAsync(
                        PaymentOrderSql.ClaimTradeState,
                        PaymentSqlParameters.Create(
                            ("OrderId", intent.OrderId),
                            ("TradeStateKey", orderState),
                            ("FailMessage", keepOrderRefunding ? null : failMessage),
                            ("UpdatedAtUtc", now),
                            ("Version", intent.OrderVersion),
                            ("ExpectedTradeStateKey", PaymentTradeStateKeys.Refunding)),
                        token)
                    .ConfigureAwait(false);
                if (orderUpdated != 1) throw new InvalidOperationException("Refund order changed during completion.");
                if (refundStateKey == PaymentRefundStateKeys.Succeeded)
                    await facts.RefundedAsync(new(new(intent.OrderId, intent.PaymentTenantId, intent.MerchantConfig.Id,
                        intent.CreationKey, intent.OrderAmountMinor, intent.Currency, intent.ProviderTransactionId ?? string.Empty,
                        intent.PaidAtUtc ?? default), intent.RefundId, intent.AmountMinor), token).ConfigureAwait(false);
                return true;
            },
            cancellationToken);

    /// <summary>将微信退款状态映射到本地稳定状态键。</summary>
    /// <param name="statusKey">渠道状态。</param>
    /// <returns>本地退款状态键。</returns>
    private static string MapProviderRefundStatus(string? statusKey) =>
        statusKey switch
        {
            "SUCCESS" => PaymentRefundStateKeys.Succeeded,
            "PROCESSING" => PaymentRefundStateKeys.Processing,
            "CLOSED" => PaymentRefundStateKeys.Closed,
            "ABNORMAL" => PaymentRefundStateKeys.Failed,
            _ => PaymentRefundStateKeys.Processing,
        };

    /// <summary>使用固定格式保留整个退款业务标识。日期变化不会影响同键重试。</summary>
    private static string BuildOutRefundNo(Guid refundId, DateTimeOffset createdAtUtc) => refundId.ToString("N");

    /// <summary>构造退款校验失败结果。</summary>
    /// <param name="message">校验消息。</param>
    /// <returns>稳定校验错误。</returns>
    private static Result<PreparedPaymentRefund> ValidationFailure(string message) =>
        Result<PreparedPaymentRefund>.Failure(new Error(
            PaymentErrorCodes.RefundInvalid,
            message,
            ErrorType.Validation));

    /// <summary>构造退款渠道结果未知错误。</summary>
    /// <param name="message">未知原因摘要。</param>
    /// <returns>未知状态错误。</returns>
    private static Result<PaymentRefundResponse> UnknownRefund(string message) =>
        Result<PaymentRefundResponse>.Failure(new Error(
            PaymentErrorCodes.RefundProviderUnknown,
            message,
            ErrorType.Conflict));

    /// <summary>已提交的退款意图，包含渠道幂等键和订单领取后的版本。</summary>
    /// <param name="RefundId">退款标识。</param>
    /// <param name="OrderId">订单标识。</param>
    /// <param name="OrderVersion">领取退款中之后的订单版本。</param>
    /// <param name="RefundVersion">意图提交后的退款版本。</param>
    /// <param name="MerchantConfig">商户配置。</param>
    /// <param name="OutTradeNo">商户订单号。</param>
    /// <param name="OutRefundNo">商户退款单号。</param>
    /// <param name="AmountMinor">退款金额。</param>
    /// <param name="OrderAmountMinor">原订单金额。</param>
    /// <param name="Currency">货币代码。</param>
    /// <param name="Reason">退款原因。</param>
    /// <param name="ProviderTransactionId">渠道交易标识。</param>
    /// <param name="PaidAtUtc">原支付成功时间。</param>
    /// <param name="PaymentTenantId">原支付所属租户。</param>
    /// <param name="CreationKey">原支付下单业务键。</param>
    /// <param name="PreviouslyRefundedMinor">领取本次意图前已成功退回的最小货币单位金额。</param>
    private sealed record PreparedPaymentRefund(
        Guid RefundId,
        Guid OrderId,
        int OrderVersion,
        int RefundVersion,
        PaymentMerchantConfigRecord MerchantConfig,
        string OutTradeNo,
        string OutRefundNo,
        long AmountMinor,
        long OrderAmountMinor,
        string Currency,
        string Reason,
        string? ProviderTransactionId,
        DateTimeOffset? PaidAtUtc,
        Guid PaymentTenantId,
        Guid? CreationKey,
        long PreviouslyRefundedMinor);
}
