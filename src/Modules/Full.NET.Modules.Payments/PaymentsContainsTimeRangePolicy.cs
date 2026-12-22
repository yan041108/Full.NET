using Full.NET.Abstractions.Results;
using Full.NET.Abstractions.Time;
using Full.NET.Modules.Payments.Contracts;

namespace Full.NET.Modules.Payments;

/// <summary>
/// 支付订单号 contains 搜索必须落在有界创建时间窗内；未传时间时默认最近 31 天。
/// </summary>
internal sealed class PaymentsContainsTimeRangePolicy(IClock clock)
{
    internal const int MaximumContainsWindowDays = 31;

    public Error? Validate(
        DateTimeOffset? fromUtc,
        DateTimeOffset? toUtc,
        bool hasContains,
        out DateTimeOffset? effectiveFromUtc,
        out DateTimeOffset? effectiveToUtc)
    {
        effectiveFromUtc = fromUtc;
        effectiveToUtc = toUtc;
        if (!hasContains && fromUtc is null && toUtc is null)
        {
            return null;
        }

        if (hasContains && fromUtc is null && toUtc is null)
        {
            effectiveToUtc = clock.UtcNow;
            effectiveFromUtc = effectiveToUtc.Value.AddDays(-MaximumContainsWindowDays);
            return null;
        }

        if (fromUtc is null || toUtc is null)
        {
            return new Error(
                PaymentErrorCodes.OrderContainsTimeRangeRequired,
                "Contains queries require both fromUtc and toUtc.",
                ErrorType.Validation);
        }

        if (fromUtc > toUtc)
        {
            return new Error(
                PaymentErrorCodes.OrderTimeRangeInvalid,
                "fromUtc must not be later than toUtc.",
                ErrorType.Validation);
        }

        if (toUtc.Value - fromUtc.Value > TimeSpan.FromDays(MaximumContainsWindowDays))
        {
            return new Error(
                PaymentErrorCodes.OrderContainsTimeRangeExceeded,
                "The contains query time range exceeds the configured maximum.",
                ErrorType.Validation);
        }

        return null;
    }
}
