using Full.NET.Data.Abstractions;

/// <summary>Webhooks 模块显式 SQL 语句；参数化访问，作用域在声明处标注。</summary>
namespace Full.NET.Modules.Webhooks.Features.DeliverWebhooks.Persistence;

internal static class WebhookDeliverySql
{
    /// <summary>每次实际发送前读取一份原子密钥快照，批量领取的旧秘密不用于后续发送。</summary>
    internal static readonly SqlStatement FindSigningProfile = new("webhooks.deliveries.find_signing_profile",
        "SELECT SigningKeyId,SigningSecretHash FROM fn_webhooks_subscription WHERE Id=@SubscriptionId AND TenantId=@TenantId AND IsActive=1",SqlDataScope.HostOnly);
    public static readonly SqlStatement ListTargetIdsSqlServer = new(
        "webhooks.subscriptions.target_ids.sql_server",
        """
        SELECT TOP (501) Id FROM fn_webhooks_subscription
        WHERE TenantId = @TenantId AND EventType = @EventType AND IsActive = 1 ORDER BY Id
        """, SqlDataScope.HostOnly);
    public static readonly SqlStatement ListTargetIdsMySql = new(
        "webhooks.subscriptions.target_ids.mysql",
        """
        SELECT Id FROM fn_webhooks_subscription
        WHERE TenantId = @TenantId AND EventType = @EventType AND IsActive = 1 ORDER BY Id LIMIT 501
        """, SqlDataScope.HostOnly);
    public static readonly SqlStatement InsertDeliveryBatchSqlServer = new(
        "webhooks.deliveries.insert_batch.sql_server",
        """
        INSERT INTO fn_webhooks_delivery
            (Id, SubscriptionId, EventId, PayloadBody, PayloadDigest, Status,
             AttemptCount, NextAttemptAtUtc, LastError, CreatedAtUtc, UpdatedAtUtc, Version)
        SELECT rowData.Id, rowData.SubscriptionId, @EventId, @PayloadBody, @PayloadDigest, @Status,
               0, @NowUtc, NULL, @NowUtc, @NowUtc, 1
        FROM OPENJSON(@Rows) WITH (Id uniqueidentifier '$.id', SubscriptionId uniqueidentifier '$.subscriptionId') rowData
        WHERE NOT EXISTS (SELECT 1 FROM fn_webhooks_delivery existing WITH (UPDLOCK, HOLDLOCK)
            WHERE existing.EventId = @EventId AND existing.SubscriptionId = rowData.SubscriptionId)
        """, SqlDataScope.HostOnly);
    public static readonly SqlStatement InsertDeliveryBatchMySql = new(
        "webhooks.deliveries.insert_batch.mysql",
        """
        INSERT INTO fn_webhooks_delivery
            (Id, SubscriptionId, EventId, PayloadBody, PayloadDigest, Status,
             AttemptCount, NextAttemptAtUtc, LastError, CreatedAtUtc, UpdatedAtUtc, Version)
        SELECT UNHEX(REPLACE(rowData.Id, '-', '')), UNHEX(REPLACE(rowData.SubscriptionId, '-', '')),
               @EventId, @PayloadBody, @PayloadDigest, @Status, 0, @NowUtc, NULL, @NowUtc, @NowUtc, 1
        FROM JSON_TABLE(@Rows, '$[*]' COLUMNS (Id CHAR(36) PATH '$.id', SubscriptionId CHAR(36) PATH '$.subscriptionId')) rowData
        ON DUPLICATE KEY UPDATE Id = fn_webhooks_delivery.Id
        """, SqlDataScope.HostOnly);

    public static readonly SqlStatement ListActiveSubscriptionsByEventType = new(
        "webhooks.subscriptions.list_active_by_event_type",
        """
        SELECT Id, TenantId, EventType, TargetUrl, SigningSecretHash, IsActive, Version, SigningKeyId
        FROM fn_webhooks_subscription
        WHERE TenantId = @TenantId
          AND EventType = @EventType
          AND IsActive = 1
        ORDER BY Id
        """,
        SqlDataScope.HostOnly);

    public static readonly SqlStatement InsertDelivery = new(
        "webhooks.deliveries.insert",
        """
        INSERT INTO fn_webhooks_delivery
            (Id, SubscriptionId, EventId, PayloadBody, PayloadDigest, Status,
             AttemptCount, NextAttemptAtUtc, LastError, CreatedAtUtc, UpdatedAtUtc, Version)
        VALUES
            (@Id, @SubscriptionId, @EventId, @PayloadBody, @PayloadDigest, @Status,
             0, @NextAttemptAtUtc, NULL, @CreatedAtUtc, @UpdatedAtUtc, 1)
        """,
        SqlDataScope.HostOnly);

    public static readonly SqlStatement ClaimPendingSqlServer = new(
        "webhooks.deliveries.claim_pending.sql_server",
        """
        SELECT TOP (@BatchSize)
               delivery.Id,
               delivery.SubscriptionId,
               delivery.EventId,
               delivery.PayloadBody,
               delivery.AttemptCount,
               delivery.Version,
               subscription.TenantId,
               subscription.TargetUrl,
               subscription.SigningSecretHash,
               subscription.EventType,
               subscription.SigningKeyId
        FROM fn_webhooks_delivery AS delivery WITH (UPDLOCK, ROWLOCK, READPAST)
        INNER JOIN fn_webhooks_subscription AS subscription
            ON subscription.Id = delivery.SubscriptionId
        WHERE (delivery.Status = @PendingStatus OR (delivery.Status = 'processing' AND delivery.UpdatedAtUtc <= @ExpiredBefore))
          AND subscription.IsActive = 1
          AND (delivery.NextAttemptAtUtc IS NULL OR delivery.NextAttemptAtUtc <= @Now)
        ORDER BY delivery.CreatedAtUtc, delivery.Id
        """,
        SqlDataScope.HostOnly);

    private const string WorkItemProjection =
        """
               delivery.Id,
               delivery.SubscriptionId,
               delivery.EventId,
               delivery.PayloadBody,
               delivery.AttemptCount,
               delivery.Version,
               subscription.TenantId,
               subscription.TargetUrl,
               subscription.SigningSecretHash,
               subscription.EventType,
               subscription.SigningKeyId
        """;

    private const string DeliveryReady =
        """
        (delivery.Status = @PendingStatus OR (delivery.Status = 'processing' AND delivery.UpdatedAtUtc <= @ExpiredBefore))
          AND (delivery.NextAttemptAtUtc IS NULL OR delivery.NextAttemptAtUtc <= @Now)
        """;

    private const string FindActiveDelivery =
        $"""
        FROM fn_webhooks_delivery AS delivery
        INNER JOIN fn_webhooks_subscription AS subscription
            ON subscription.Id = delivery.SubscriptionId
        WHERE {DeliveryReady} AND subscription.IsActive = 1
        """;

    public static readonly SqlStatement ClaimPendingMySql = new(
        "webhooks.deliveries.claim_pending.mysql",
        "SELECT " + WorkItemProjection + "\n" + FindActiveDelivery +
        "\nORDER BY delivery.CreatedAtUtc, delivery.Id LIMIT @BatchSize FOR UPDATE SKIP LOCKED",
        SqlDataScope.HostOnly);

    /// <summary>顺序读取有限候选，只传回主键和排序键。</summary>
    public static readonly SqlStatement SelectPendingDistributed = new(
        "webhooks.deliveries.select_pending.distributed",
        "SELECT delivery.Id, delivery.NextAttemptAtUtc, delivery.CreatedAtUtc\n" + FindActiveDelivery + """

          AND (@AfterId IS NULL OR delivery.CreatedAtUtc > @AfterCreatedAtUtc
               OR (delivery.CreatedAtUtc = @AfterCreatedAtUtc AND delivery.Id > @AfterId))
        ORDER BY delivery.CreatedAtUtc, delivery.Id LIMIT @Limit
        """, SqlDataScope.HostOnly);

    /// <summary>主键点锁只锁定投递行，避免同一订阅的其他投递一起被锁住。</summary>
    public static readonly SqlStatement LockPendingDistributed = new(
        "webhooks.deliveries.lock_pending.distributed",
        $"""
        SELECT delivery.Id FROM fn_webhooks_delivery AS delivery
        WHERE delivery.Id = @DeliveryId AND {DeliveryReady}
        FOR UPDATE NOWAIT
        """, SqlDataScope.HostOnly);

    /// <summary>取得投递锁后读取正文、版本和仍有效的订阅。</summary>
    public static readonly SqlStatement ReadLockedDeliveryDistributed = new(
        "webhooks.deliveries.read_locked.distributed",
        "SELECT " + WorkItemProjection + "\n" + FindActiveDelivery + "\nAND delivery.Id = @DeliveryId",
        SqlDataScope.HostOnly);

    /// <summary>在持锁事务中领取，版本号同时作为过期恢复后的执行隔离标识。</summary>
    public static readonly SqlStatement Claim = new(
        "webhooks.deliveries.claim",
        """
        UPDATE fn_webhooks_delivery
        SET Status = 'processing', UpdatedAtUtc = @Now, Version = Version + 1
        WHERE Id = @DeliveryId AND Version = @Version
          AND (Status = @PendingStatus OR (Status = 'processing' AND UpdatedAtUtc <= @ExpiredBefore))
        """, SqlDataScope.HostOnly);

    public static readonly SqlStatement RenewLease = new(
        "webhooks.deliveries.renew_lease",
        """
        UPDATE fn_webhooks_delivery SET UpdatedAtUtc = @Now
        WHERE Id = @DeliveryId AND Version = @Version AND Status = 'processing'
          AND UpdatedAtUtc > @ExpiredBefore
        """, SqlDataScope.HostOnly);

    public static readonly SqlStatement MarkDelivered = new(
        "webhooks.deliveries.mark_delivered",
        """
        UPDATE fn_webhooks_delivery
        SET Status = @Status,
            AttemptCount = AttemptCount + 1,
            NextAttemptAtUtc = NULL,
            LastError = NULL,
            UpdatedAtUtc = @UpdatedAtUtc,
            Version = Version + 1
        WHERE Id = @DeliveryId
          AND Version = @Version AND Status = 'processing'
        """,
        SqlDataScope.HostOnly);

    public static readonly SqlStatement MarkFailed = new(
        "webhooks.deliveries.mark_failed",
        """
        UPDATE fn_webhooks_delivery
        SET Status = @Status,
            AttemptCount = AttemptCount + 1,
            NextAttemptAtUtc = @NextAttemptAtUtc,
            LastError = @LastError,
            UpdatedAtUtc = @UpdatedAtUtc,
            Version = Version + 1
        WHERE Id = @DeliveryId
          AND Version = @Version AND Status = 'processing'
        """,
        SqlDataScope.HostOnly);
    /// <summary>准入未通过时归还投递，保留原身份且不消耗实际渠道尝试次数。</summary>
    public static readonly SqlStatement Defer = new(
        "webhooks.deliveries.defer",
        """
        UPDATE fn_webhooks_delivery
        SET Status = @Status, NextAttemptAtUtc = @NextAttemptAtUtc, LastError = @ErrorCode,
            UpdatedAtUtc = @UpdatedAtUtc, Version = Version + 1
        WHERE Id = @DeliveryId AND Version = @Version AND Status = 'processing'
        """, SqlDataScope.HostOnly);
}

/// <summary>单次实际发送的当前密钥身份和受保护材料必须来自同一行快照。</summary>
internal sealed record WebhookSigningProfileRecord(Guid SigningKeyId,string SigningSecretHash);

internal sealed record WebhookSubscriptionDeliveryRecord(
    Guid Id,
    Guid TenantId,
    string EventType,
    string TargetUrl,
    string SigningSecretHash,
    bool IsActive,
    int Version,
    Guid SigningKeyId);

internal sealed record WebhookDeliveryWorkItem(
    Guid Id,
    Guid SubscriptionId,
    Guid EventId,
    string PayloadBody,
    int AttemptCount,
    int Version,
    Guid TenantId,
    string TargetUrl,
    string SigningSecretHash,
    string EventType,
    Guid SigningKeyId)
{
    /// <summary>本次成功领取时创建的尝试标识；原始候选读取尚未取得该标识。</summary>
    public Guid AttemptId { get; init; }
}
