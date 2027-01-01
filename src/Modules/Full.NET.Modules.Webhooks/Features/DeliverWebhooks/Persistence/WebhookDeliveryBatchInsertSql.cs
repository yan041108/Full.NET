using System.Globalization;
using System.Text;
using Full.NET.Data.Abstractions;

namespace Full.NET.Modules.Webhooks.Features.DeliverWebhooks.Persistence;

/// <summary>将有界订阅标识合成一条分布式批量写入，事件正文只绑定一次。</summary>
internal static class WebhookDeliveryBatchInsertSql
{
    // WHERE 明确结束连接，避免 TiDB 把 ON DUPLICATE KEY 当作连接条件。
    private static readonly SqlStatement DistributedPrototype = new(
        "webhooks.deliveries.insert_batch.distributed",
        """
        INSERT INTO fn_webhooks_delivery
            (Id, SubscriptionId, EventId, PayloadBody, PayloadDigest, Status,
             AttemptCount, NextAttemptAtUtc, LastError, CreatedAtUtc, UpdatedAtUtc, Version)
        SELECT rowData.Id, rowData.SubscriptionId, eventData.EventId, eventData.PayloadBody,
               eventData.PayloadDigest, eventData.Status, 0, eventData.NowUtc, NULL, eventData.NowUtc, eventData.NowUtc, 1
        FROM (__SUBSCRIPTIONS__) AS rowData
        CROSS JOIN (SELECT @EventId AS EventId, @PayloadBody AS PayloadBody, @PayloadDigest AS PayloadDigest,
                           @Status AS Status, @NowUtc AS NowUtc) AS eventData
        WHERE 1 = 1
        ON DUPLICATE KEY UPDATE Id = fn_webhooks_delivery.Id
        """, SqlDataScope.HostOnly);

    /// <summary>只展开有界数字索引生成的参数名，订阅、事件和正文均通过参数绑定。</summary>
    internal static SqlStatement BuildDistributed(IReadOnlyList<WebhookDeliveryInsertRow> rows, Dictionary<string, object?> parameters)
    {
        if (rows.Count is < 1 or > 500) throw new ArgumentOutOfRangeException(nameof(rows));
        var sql = new StringBuilder("SELECT @Id0 AS Id, @SubscriptionId0 AS SubscriptionId");
        for (var index = 0; index < rows.Count; index++)
        {
            var suffix = index.ToString(CultureInfo.InvariantCulture);
            var id = "Id" + suffix;
            var subscription = "SubscriptionId" + suffix;
            if (index > 0) sql.Append(" UNION ALL SELECT @").Append(id).Append(", @").Append(subscription);
            parameters[id] = rows[index].Id;
            parameters[subscription] = rows[index].SubscriptionId;
        }
        return DistributedPrototype with { Text = DistributedPrototype.Text.Replace("__SUBSCRIPTIONS__", sql.ToString(), StringComparison.Ordinal) };
    }
}
