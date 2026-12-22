using Full.NET.Abstractions.Results;
using Full.NET.Abstractions.Time;
using Full.NET.Modules.Identity.Contracts;

namespace Full.NET.Modules.Identity;

/// <summary>
/// 在线会话 contains 搜索必须落在有界创建时间窗内；未传时间时使用刷新令牌最大存活期作为默认窗。
/// </summary>
internal sealed class IdentityContainsTimeRangePolicy(IClock clock)
{
    /// <summary>与 <c>IdentityOptions.RefreshTokenDays</c> 上限一致，覆盖仍可能活动的会话。</summary>
    internal const int MaximumContainsWindowDays = 90;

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
                IdentityErrorCodes.OnlineSessionContainsTimeRangeRequired,
                "Contains queries require both createdFromUtc and createdToUtc.",
                ErrorType.Validation);
        }

        if (fromUtc > toUtc)
        {
            return new Error(
                IdentityErrorCodes.OnlineSessionTimeRangeInvalid,
                "createdFromUtc must not be later than createdToUtc.",
                ErrorType.Validation);
        }

        if (toUtc.Value - fromUtc.Value > TimeSpan.FromDays(MaximumContainsWindowDays))
        {
            return new Error(
                IdentityErrorCodes.OnlineSessionContainsTimeRangeExceeded,
                "The contains query time range exceeds the configured maximum.",
                ErrorType.Validation);
        }

        return null;
    }
}
