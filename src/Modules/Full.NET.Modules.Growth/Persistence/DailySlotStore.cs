using Full.NET.Abstractions.Ids;
using Full.NET.Data.Abstractions;

namespace Full.NET.Modules.Growth.Persistence;

/// <summary>登录进入凭证与普通任务在各自的本地事务内竞争同一名额。唯一键不含计划和活动版本。</summary>
internal sealed class DailySlotStore(IQueryExecutor queries, ICommandExecutor commands, IIdGenerator ids)
{
    private static readonly SqlStatement Find = new("growth.daily_slot_owner", """
        SELECT Kind FROM fn_growth_daily_slot
        WHERE TenantId = @TenantId AND ProductCode = @ProductCode AND UserId = @UserId AND ActivityDate = @ActivityDate
        """, SqlDataScope.TenantRequired, SqlTenantBinding.CurrentTenantId);

    private static readonly SqlStatement OwnedLogin = new("growth.verify_login_slot", """
        SELECT COUNT(*) FROM fn_growth_daily_slot
        WHERE TenantId = @TenantId AND ProductCode = @ProductCode AND UserId = @UserId AND ActivityDate = @ActivityDate
          AND Kind = 'Login' AND SourceId = @SourceId AND RuleVersion = @RuleVersion
        """, SqlDataScope.TenantRequired, SqlTenantBinding.CurrentTenantId);

    internal async Task<bool> OwnsAsync(LoginEntryRow entry, CancellationToken token) =>
        await queries.QuerySingleOrDefaultAsync<long>(OwnedLogin, new Dictionary<string, object?>
        {
            ["ProductCode"] = entry.ProductCode, ["UserId"] = entry.UserId, ["ActivityDate"] = entry.ActivityDate,
            ["SourceId"] = entry.SourceId, ["RuleVersion"] = entry.RuleVersion
        }, token).ConfigureAwait(false) == 1;

    private static readonly SqlStatement Insert = new("growth.insert_daily_slot", """
        INSERT INTO fn_growth_daily_slot (Id, TenantId, ProductCode, UserId, ActivityDate, Kind, SourceId, RuleVersion)
        VALUES (@Id, @TenantId, @ProductCode, @UserId, @ActivityDate, @Kind, @SourceId, @RuleVersion)
        """, SqlDataScope.TenantRequired, SqlTenantBinding.CurrentTenantId);

    internal Task<string?> OwnerAsync(string product, Guid user, int day, CancellationToken token) =>
        queries.QuerySingleOrDefaultAsync<string>(Find, new Dictionary<string, object?>
        {
            ["ProductCode"] = product, ["UserId"] = user, ["ActivityDate"] = day
        }, token);

    internal async Task ClaimAsync(CampaignRow campaign, Guid user, int day, string kind, Guid source, CancellationToken token)
    {
        if (await commands.ExecuteAsync(Insert, new Dictionary<string, object?>
        {
            ["Id"] = ids.NewId(), ["ProductCode"] = campaign.ProductCode, ["UserId"] = user, ["ActivityDate"] = day,
            ["Kind"] = kind, ["SourceId"] = source, ["RuleVersion"] = campaign.VersionNo
        }, token).ConfigureAwait(false) != 1)
            throw new InvalidOperationException("growth.daily_slot.insert_failed");
    }
}
