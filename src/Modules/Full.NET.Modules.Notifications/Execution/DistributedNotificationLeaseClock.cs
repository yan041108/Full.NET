using Full.NET.Data.Abstractions;
using Full.NET.Modules.Notifications.Persistence;

namespace Full.NET.Modules.Notifications.Execution;

/// <summary>在调用方事务内锁定投递后，以数据库时钟核对当前世代的租约。</summary>
internal static class DistributedNotificationLeaseClock
{
    public static bool AppliesTo(DatabaseProvider provider) =>
        provider is DatabaseProvider.TiDb or DatabaseProvider.OceanBase;

    public static async Task<DateTimeOffset?> ReadHeldUtcAsync(
        IQueryExecutor queries, Guid deliveryId, long generation, CancellationToken token)
    {
        var parameters = NotificationPlatformSqlParameters.Create(("Id", deliveryId), ("LeaseGeneration", generation));
        var locked = await queries.QuerySingleOrDefaultAsync<Guid?>(NotificationPlatformSql.LockDistributedDeliveryGeneration,
            parameters, token).ConfigureAwait(false);
        if (locked != deliveryId) return null;

        // 在等待行锁之后重新取时，避免用加锁语句开始时的时间承认已经过期的租约。
        var utc = await queries.QuerySingleOrDefaultAsync<DateTime?>(NotificationPlatformSql.ReadHeldDistributedDeliveryUtc,
            parameters, token).ConfigureAwait(false);
        return utc is { } value ? new DateTimeOffset(value.Ticks, TimeSpan.Zero) : null;
    }
}
