using Full.NET.Data.Abstractions;

namespace Full.NET.Modules.Notifications.Persistence;

/// <summary>
/// 站内信表的参数化 SQL。Host 写入保持 HostOnly；租户写入走 TenantRequired；
/// 当前用户读写使用 Global 并显式携带受信 TenantScopeKey，供 Worker 在 Host 上下文重建未读数。
/// TenantRequired 的 INSERT...SELECT 必须在 WHERE 中比较 <c>TenantId = @TenantId</c>，
/// 守卫不把 SELECT 列表中的 <c>@TenantId</c> 视为安全子句。
/// </summary>
internal static class InboxMessageSql
{
    public static readonly SqlStatement InsertHost =
        new(
            "notifications.insert_inbox_message.host",
            """
            INSERT INTO fn_notifications_inbox_message
                (Id, TenantId, RecipientUserId, Title, Content, Status,
                 ReadAtUtc, CreatedAtUtc, CreatedByUserId, ScopeKey, TenantScopeKey, IntentId)
            VALUES
                (@Id, NULL, @RecipientUserId, @Title, @Content, @Status,
                 NULL, @CreatedAtUtc, @CreatedByUserId, 'host', 'host', NULL)
            """,
            SqlDataScope.HostOnly);

    public static readonly SqlStatement InsertTenant =
        new(
            "notifications.insert_inbox_message.tenant",
            """
            INSERT INTO fn_notifications_inbox_message
                (Id, TenantId, RecipientUserId, Title, Content, Status,
                 ReadAtUtc, CreatedAtUtc, CreatedByUserId, ScopeKey, TenantScopeKey, IntentId)
            VALUES
                (@Id, @TenantId, @RecipientUserId, @Title, @Content, @Status,
                 NULL, @CreatedAtUtc, @CreatedByUserId, 'tenant', @TenantScopeKey, NULL)
            """,
            SqlDataScope.TenantRequired,
            SqlTenantBinding.CurrentTenantId);

    public static readonly SqlStatement InsertHostForIntent =
        new(
            "notifications.insert_inbox_message.host_intent",
            """
            INSERT INTO fn_notifications_inbox_message
                (Id, TenantId, RecipientUserId, Title, Content, Status,
                 ReadAtUtc, CreatedAtUtc, CreatedByUserId, ScopeKey, TenantScopeKey, IntentId)
            SELECT @Id, NULL, @RecipientUserId, @Title, @Content, @Status,
                   NULL, @CreatedAtUtc, @CreatedByUserId, 'host', 'host', @IntentId
            WHERE NOT EXISTS (
                SELECT 1
                FROM fn_notifications_inbox_message
                WHERE TenantScopeKey = 'host'
                  AND IntentId = @IntentId
                  AND RecipientUserId = @RecipientUserId)
            """,
            SqlDataScope.HostOnly);

    public static readonly SqlStatement InsertTenantForIntent =
        new(
            "notifications.insert_inbox_message.tenant_intent",
            """
            INSERT INTO fn_notifications_inbox_message
                (Id, TenantId, RecipientUserId, Title, Content, Status,
                 ReadAtUtc, CreatedAtUtc, CreatedByUserId, ScopeKey, TenantScopeKey, IntentId)
            SELECT @Id, @TenantId, @RecipientUserId, @Title, @Content, @Status,
                   NULL, @CreatedAtUtc, @CreatedByUserId, 'tenant', @TenantScopeKey, @IntentId
            WHERE NOT EXISTS (
                SELECT 1
                FROM fn_notifications_inbox_message
                WHERE TenantScopeKey = @TenantScopeKey
                  AND TenantId = @TenantId
                  AND IntentId = @IntentId
                  AND RecipientUserId = @RecipientUserId)
            """,
            SqlDataScope.TenantRequired,
            SqlTenantBinding.CurrentTenantId);

    public static readonly SqlStatement ListForRecipientSqlServer =
        new(
            "notifications.list_inbox_messages.sql_server",
            $"""
            SELECT Id, TenantId, RecipientUserId, Title, Content, Status,
                   ReadAtUtc, CreatedAtUtc, CreatedByUserId, ScopeKey, TenantScopeKey, IntentId,
                   ArchivedAtUtc, RevokedAtUtc, RevocationReason, DeepLinkJson, ProducerKey, SceneKey
            FROM fn_notifications_inbox_message
            WHERE {RecipientWhereClause}
            ORDER BY CreatedAtUtc DESC, Id
            OFFSET @Offset ROWS FETCH NEXT @PageSize ROWS ONLY
            """,
            SqlDataScope.Global);

    public static readonly SqlStatement ListForRecipientMySql =
        new(
            "notifications.list_inbox_messages.mysql",
            $"""
            SELECT Id, TenantId, RecipientUserId, Title, Content, Status,
                   ReadAtUtc, CreatedAtUtc, CreatedByUserId, ScopeKey, TenantScopeKey, IntentId,
                   ArchivedAtUtc, RevokedAtUtc, RevocationReason, DeepLinkJson, ProducerKey, SceneKey
            FROM fn_notifications_inbox_message
            WHERE {RecipientWhereClause}
            ORDER BY CreatedAtUtc DESC, Id
            LIMIT @PageSize OFFSET @Offset
            """,
            SqlDataScope.Global);

    public static readonly SqlStatement CountForRecipient =
        new(
            "notifications.count_inbox_messages",
            $"""
            SELECT COUNT(*)
            FROM fn_notifications_inbox_message
            WHERE {RecipientWhereClause}
            """,
            SqlDataScope.Global);

    /// <summary>同一往返返回收件箱总数与当前页。</summary>
    public static readonly SqlStatement PageForRecipientSqlServer =
        new(
            "notifications.page_inbox_messages.sql_server",
            CountForRecipient.Text.TrimEnd() + ";\n" + ListForRecipientSqlServer.Text,
            SqlDataScope.Global);

    /// <summary>同一往返返回收件箱总数与当前页。</summary>
    public static readonly SqlStatement PageForRecipientMySql =
        new(
            "notifications.page_inbox_messages.mysql",
            CountForRecipient.Text.TrimEnd() + ";\n" + ListForRecipientMySql.Text,
            SqlDataScope.Global);

    public static readonly SqlStatement ListForSenderSqlServer =
        new(
            "notifications.list_sent_inbox_messages.sql_server",
            $"""
            SELECT Id, TenantId, RecipientUserId, Title, Content, Status,
                   ReadAtUtc, CreatedAtUtc, CreatedByUserId, ScopeKey, TenantScopeKey, IntentId,
                   ArchivedAtUtc, RevokedAtUtc, RevocationReason, DeepLinkJson, ProducerKey, SceneKey
            FROM fn_notifications_inbox_message
            WHERE {SenderWhereClause}
            ORDER BY CreatedAtUtc DESC, Id
            OFFSET @Offset ROWS FETCH NEXT @PageSize ROWS ONLY
            """,
            SqlDataScope.Global);

    public static readonly SqlStatement ListForSenderMySql =
        new(
            "notifications.list_sent_inbox_messages.mysql",
            $"""
            SELECT Id, TenantId, RecipientUserId, Title, Content, Status,
                   ReadAtUtc, CreatedAtUtc, CreatedByUserId, ScopeKey, TenantScopeKey, IntentId,
                   ArchivedAtUtc, RevokedAtUtc, RevocationReason, DeepLinkJson, ProducerKey, SceneKey
            FROM fn_notifications_inbox_message
            WHERE {SenderWhereClause}
            ORDER BY CreatedAtUtc DESC, Id
            LIMIT @PageSize OFFSET @Offset
            """,
            SqlDataScope.Global);

    public static readonly SqlStatement CountForSender =
        new(
            "notifications.count_sent_inbox_messages",
            $"""
            SELECT COUNT(*)
            FROM fn_notifications_inbox_message
            WHERE {SenderWhereClause}
            """,
            SqlDataScope.Global);

    /// <summary>同一往返返回已发送站内信总数与当前页。</summary>
    public static readonly SqlStatement PageForSenderSqlServer =
        new(
            "notifications.page_sent_inbox_messages.sql_server",
            CountForSender.Text.TrimEnd() + ";\n" + ListForSenderSqlServer.Text,
            SqlDataScope.Global);

    /// <summary>同一往返返回已发送站内信总数与当前页。</summary>
    public static readonly SqlStatement PageForSenderMySql =
        new(
            "notifications.page_sent_inbox_messages.mysql",
            CountForSender.Text.TrimEnd() + ";\n" + ListForSenderMySql.Text,
            SqlDataScope.Global);

    public static readonly SqlStatement CountUnreadForRecipient =
        new(
            "notifications.count_unread_inbox_messages",
            """
            SELECT COUNT(*)
            FROM fn_notifications_inbox_message
            WHERE RecipientUserId = @RecipientUserId
              AND TenantScopeKey = @TenantScopeKey
              AND Status = @UnreadStatus
              AND ArchivedAtUtc IS NULL AND RevokedAtUtc IS NULL
            """,
            SqlDataScope.Global);

    public static readonly SqlStatement FindForRecipientById =
        new(
            "notifications.find_inbox_message_for_recipient",
            """
            SELECT Id, TenantId, RecipientUserId, Title, Content, Status,
                   ReadAtUtc, CreatedAtUtc, CreatedByUserId, ScopeKey, TenantScopeKey, IntentId,
                   ArchivedAtUtc, RevokedAtUtc, RevocationReason, DeepLinkJson, ProducerKey, SceneKey
            FROM fn_notifications_inbox_message
            WHERE Id = @Id
              AND RecipientUserId = @RecipientUserId
              AND TenantScopeKey = @TenantScopeKey
            """,
            SqlDataScope.Global);

    public static readonly SqlStatement FindByIntentRecipient =
        new(
            "notifications.find_inbox_message_by_intent_recipient",
            """
            SELECT Id, TenantId, RecipientUserId, Title, Content, Status,
                   ReadAtUtc, CreatedAtUtc, CreatedByUserId, ScopeKey, TenantScopeKey, IntentId,
                   ArchivedAtUtc, RevokedAtUtc, RevocationReason, DeepLinkJson, ProducerKey, SceneKey
            FROM fn_notifications_inbox_message
            WHERE IntentId = @IntentId
              AND RecipientUserId = @RecipientUserId
              AND TenantScopeKey = @TenantScopeKey
            """,
            SqlDataScope.Global);

    public static readonly SqlStatement MarkRead =
        new(
            "notifications.mark_inbox_message_read",
            """
            UPDATE fn_notifications_inbox_message
            SET Status = @ReadStatus,
                ReadAtUtc = @ReadAtUtc
            WHERE Id = @Id
              AND RecipientUserId = @RecipientUserId
              AND TenantScopeKey = @TenantScopeKey
              AND Status = @UnreadStatus
              AND ArchivedAtUtc IS NULL AND RevokedAtUtc IS NULL
            """,
            SqlDataScope.Global);

    public static readonly SqlStatement MarkAllRead =
        new(
            "notifications.mark_all_inbox_messages_read",
            """
            UPDATE fn_notifications_inbox_message
            SET Status = @ReadStatus,
                ReadAtUtc = @ReadAtUtc
            WHERE RecipientUserId = @RecipientUserId
              AND TenantScopeKey = @TenantScopeKey
              AND Status = @UnreadStatus
              AND ArchivedAtUtc IS NULL AND RevokedAtUtc IS NULL
            """,
            SqlDataScope.Global);

    private const string CursorColumns = """
        Id, TenantId, RecipientUserId, Title, Content, Status, ReadAtUtc, CreatedAtUtc, CreatedByUserId,
        ScopeKey, TenantScopeKey, IntentId, ArchivedAtUtc, RevokedAtUtc, RevocationReason, DeepLinkJson, ProducerKey, SceneKey
        FROM fn_notifications_inbox_message
        """;
    private const string HostPredicate = " WHERE TenantId IS NULL AND " + RecipientWhereClause;
    private const string TenantPredicate = " WHERE TenantId = @TenantId AND " + RecipientWhereClause;
    // 按时间倒序、Id 升序严格越过上页边界，避免同时间记录跨页重复。
    private const string Seek = " AND (CreatedAtUtc < @BeforeUtc OR (CreatedAtUtc = @BeforeUtc AND Id > @AfterId))";
    private const string CursorOrder = " ORDER BY CreatedAtUtc DESC, Id ASC";

    public static readonly SqlStatement HostFirstSqlServer = new(
        "notifications.inbox.host.first.sql_server",
        "SELECT TOP (@PageSize) " + CursorColumns + HostPredicate + CursorOrder,
        SqlDataScope.HostOnly);

    public static readonly SqlStatement HostFirstMySql = new(
        "notifications.inbox.host.first.mysql",
        "SELECT " + CursorColumns + HostPredicate + CursorOrder + " LIMIT @PageSize",
        SqlDataScope.HostOnly);

    public static readonly SqlStatement HostAfterSqlServer = new(
        "notifications.inbox.host.after.sql_server",
        "SELECT TOP (@PageSize) " + CursorColumns + HostPredicate + Seek + CursorOrder,
        SqlDataScope.HostOnly);

    public static readonly SqlStatement HostAfterMySql = new(
        "notifications.inbox.host.after.mysql",
        "SELECT " + CursorColumns + HostPredicate + Seek + CursorOrder + " LIMIT @PageSize",
        SqlDataScope.HostOnly);

    public static readonly SqlStatement TenantFirstSqlServer = new(
        "notifications.inbox.tenant.first.sql_server",
        "SELECT TOP (@PageSize) " + CursorColumns + TenantPredicate + CursorOrder,
        SqlDataScope.TenantRequired, SqlTenantBinding.CurrentTenantId);

    public static readonly SqlStatement TenantFirstMySql = new(
        "notifications.inbox.tenant.first.mysql",
        "SELECT " + CursorColumns + TenantPredicate + CursorOrder + " LIMIT @PageSize",
        SqlDataScope.TenantRequired, SqlTenantBinding.CurrentTenantId);

    public static readonly SqlStatement TenantAfterSqlServer = new(
        "notifications.inbox.tenant.after.sql_server",
        "SELECT TOP (@PageSize) " + CursorColumns + TenantPredicate + Seek + CursorOrder,
        SqlDataScope.TenantRequired, SqlTenantBinding.CurrentTenantId);

    public static readonly SqlStatement TenantAfterMySql = new(
        "notifications.inbox.tenant.after.mysql",
        "SELECT " + CursorColumns + TenantPredicate + Seek + CursorOrder + " LIMIT @PageSize",
        SqlDataScope.TenantRequired, SqlTenantBinding.CurrentTenantId);

    private const string RecipientWhereClause =
        """
        RecipientUserId = @RecipientUserId
          AND TenantScopeKey = @TenantScopeKey
          AND (@Title IS NULL OR Title LIKE @TitlePattern)
          AND (@Status IS NULL OR Status = @Status)
          AND ((@Archived = 1 AND ArchivedAtUtc IS NOT NULL) OR (@Archived = 0 AND ArchivedAtUtc IS NULL))
          AND (@ProducerKey IS NULL OR ProducerKey = @ProducerKey)
          AND (@SceneKey IS NULL OR SceneKey = @SceneKey)
          AND (@CreatedFromUtc IS NULL OR CreatedAtUtc >= @CreatedFromUtc)
          AND (@CreatedToUtc IS NULL OR CreatedAtUtc <= @CreatedToUtc)
        """;

    private const string SenderWhereClause =
        """
        CreatedByUserId = @CreatedByUserId
          AND TenantScopeKey = @TenantScopeKey
          AND (@Title IS NULL OR Title LIKE @TitlePattern)
          AND (@CreatedFromUtc IS NULL OR CreatedAtUtc >= @CreatedFromUtc)
          AND (@CreatedToUtc IS NULL OR CreatedAtUtc <= @CreatedToUtc)
        """;
}
