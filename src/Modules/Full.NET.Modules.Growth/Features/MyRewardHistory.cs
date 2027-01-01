using System.Globalization;
using Full.NET.Abstractions.Results;
using Full.NET.Modules.Growth.Domain;
using Full.NET.Modules.Growth.Persistence;

namespace Full.NET.Modules.Growth.Features;

internal sealed record MyRewardItem(Guid? RewardId, Guid ProgramId, int ActivityDate, string? Amount,
    string Status, int? RuleVersion);
internal sealed record MyRewardPage(string ProductCode, string Kind, MyRewardItem[] Items, string? NextBefore);

/// <summary>只通过当前用户和当前产品定位历史，切换计划、停用活动或没有钱包账户都不抹去原件。</summary>
internal sealed class MyRewardHistory(MyRewardStore store, ActivationStore activations, ActivationRewards rewards)
{
    private static Result<MyRewardPage> Invalid() => Result<MyRewardPage>.Failure(
        new("growth.history.invalid", "Invalid history cursor.", ErrorType.Validation));

    internal async Task<Result<MyRewardPage>> ReadAsync(ProductActor actor, string kind, string? before, CancellationToken token)
    {
        var product = actor.Access.ProductCode;
        var user = actor.Binding.UserId;
        var day = 0;
        var program = Guid.Empty;
        if (before is not null)
        {
            if (kind == "Activation" || before.Length != 41 || before[8] != '.'
                || !DateOnly.TryParseExact(before.AsSpan(0, 8), "yyyyMMdd", CultureInfo.InvariantCulture,
                    DateTimeStyles.None, out var date) || date.Year < 1000
                || !Guid.TryParseExact(before.AsSpan(9), "N", out program) || program == Guid.Empty)
                return Invalid();
            day = CheckinRules.Key(date);
        }

        MyRewardItem[] items;
        string? next = null;
        if (kind == "Activation")
        {
            // 一名用户在一个产品最多一条激活原件。不得沿参与者标识查找其他账号的历史。
            var row = await activations.MineAsync(product, user, token).ConfigureAwait(false);
            items = row is null ? [] : [new(row.Id, row.ProgramId, row.ActivityDate,
                row.Amount.ToString(CultureInfo.InvariantCulture), await rewards.DisplayStatusAsync(row, token).ConfigureAwait(false), row.RuleVersion)];
        }
        else
        {
            if (kind is not ("Login" or "Workflow" or "Learning" or "Checkin"))
                return Invalid();
            var rows = await store.ReadAsync(product, user, kind, day, program, token).ConfigureAwait(false);
            items = rows.Take(20).Select(row => new MyRewardItem(
                row.Status == "Queued" ? null : row.Id, row.ProgramId, row.ActivityDate,
                row.Status == "Queued" ? null : row.Amount.ToString(CultureInfo.InvariantCulture),
                row.Status, kind == "Checkin" ? null : row.RuleVersion)).ToArray();
            if (rows.Count > 20)
                next = FormattableString.Invariant($"{items[^1].ActivityDate}.{items[^1].ProgramId:N}");
        }
        return actor.StillAdmitted() ? Result<MyRewardPage>.Success(new(product, kind, items, next))
            : Result<MyRewardPage>.Failure(new("growth.history.denied", "Access denied.", ErrorType.Forbidden));
    }
}
