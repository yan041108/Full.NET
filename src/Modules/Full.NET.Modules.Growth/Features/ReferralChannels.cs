using System.Globalization;
using Full.NET.Abstractions.Results;
using Full.NET.Abstractions.Time;
using Full.NET.Modules.Growth.Persistence;
using static Full.NET.Modules.Growth.Persistence.PromoterStore;

namespace Full.NET.Modules.Growth.Features;

internal sealed record ReferralChannelSummary(DateTimeOffset FromUtc, DateTimeOffset UntilUtc, ReferralChannelItem[] Items);
internal sealed record ReferralChannelItem(int ChannelNo, string Captured, string Attributed, string Requested);

/// <summary>在可信产品范围内返回渠道聚合，不读取推广码或受邀人信息。</summary>
internal sealed class ReferralChannels(PromoterStore store, IClock clock)
{
    internal async Task<Result<ReferralChannelSummary>> ReadAsync(ProductActor actor, int days, bool mine, CancellationToken token)
    {
        if (days is not (7 or 30))
            return Result<ReferralChannelSummary>.Failure(new("growth.referral_channels.invalid_period", "Select 7 or 30 UTC days.", ErrorType.Validation));
        if (!actor.StillAdmitted())
            return Promoters.Denied<ReferralChannelSummary>();

        var now = clock.UtcNow.ToUniversalTime();
        var until = now.AddTicks(-(now.Ticks % TimeSpan.TicksPerMicrosecond));
        var from = new DateTimeOffset(until.UtcDateTime.Date.AddDays(1 - days));
        var parameters = Args(actor.Access.ProductCode, ("FromUtc", from), ("UntilUtc", until));
        if (mine)
            parameters.Add("OwnerId", actor.Binding.UserId);
        var totals = await store.ListAsync<ReferralChannelTotals>(mine ? ReferralChannelSql.Mine : ReferralChannelSql.Product,
            parameters, token).ConfigureAwait(false);
        if (!actor.StillAdmitted())
            return Promoters.Denied<ReferralChannelSummary>();

        var byChannel = totals.ToDictionary(x => x.ChannelNo);
        var items = Enumerable.Range(1, 10).Select(channel =>
        {
            byChannel.TryGetValue(channel, out var row);
            return new ReferralChannelItem(channel, Number(row?.Captured), Number(row?.Attributed), Number(row?.Requested));
        }).ToArray();
        return Result<ReferralChannelSummary>.Success(new(from, until, items));
    }

    private static string Number(long? amount) => (amount ?? 0).ToString(CultureInfo.InvariantCulture);
}
