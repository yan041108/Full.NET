using Full.NET.Data.Abstractions;

namespace Full.NET.Data.Dapper.Outbox;

/// <summary>
/// Outbox 领取、续租、发布与毒消息处理的显式 SQL；流级查询使用 Global 作用域，不绕过租户守卫。
/// </summary>
internal static class OutboxSql
{
    public static readonly SqlStatement FindLastStreamEventSqlServer = new(
        "outbox.stream.find_last.sql_server",
        """
        SELECT TOP 1 Id AS EventId, OccurredAtUtc
        FROM fn_outbox_message
        WHERE MessageType = @MessageType
          AND SchemaVersion = @SchemaVersion
        ORDER BY OccurredAtUtc DESC, Id DESC
        """,
        SqlDataScope.Global);

    public static readonly SqlStatement FindLastStreamEventMySql = new(
        "outbox.stream.find_last.my_sql",
        """
        SELECT Id AS EventId, OccurredAtUtc
        FROM fn_outbox_message
        WHERE MessageType = @MessageType
          AND SchemaVersion = @SchemaVersion
        ORDER BY OccurredAtUtc DESC, Id DESC
        LIMIT 1
        """,
        SqlDataScope.Global);

    public static readonly SqlStatement ReadBacklogSqlServer = new(
        "outbox.read_backlog.sql_server",
        """
        SELECT COUNT_BIG(
                   CASE WHEN DeadLetteredAtUtc IS NULL THEN 1 END
               ) AS PendingCount,
               MIN(
                   CASE WHEN DeadLetteredAtUtc IS NULL
                       THEN OccurredAtUtc
                   END
               ) AS OldestOccurredAtUtc,
               COUNT_BIG(
                   CASE WHEN DeadLetteredAtUtc IS NULL
                              AND NextAttemptAtUtc IS NOT NULL
                              AND NextAttemptAtUtc <= @Now
                              AND (
                                  LockedUntilUtc IS NULL
                                  OR LockedUntilUtc <= @Now
                              )
                       THEN 1
                   END
               ) AS DueRetryCount,
               COUNT_BIG(
                   CASE WHEN DeadLetteredAtUtc IS NULL
                              AND LockedUntilUtc > @Now
                       THEN 1
                   END
               ) AS ActiveLeaseCount,
               COUNT_BIG(
                   CASE WHEN DeadLetteredAtUtc IS NOT NULL THEN 1 END
               ) AS DeadLetterCount,
               MIN(DeadLetteredAtUtc) AS OldestDeadLetteredAtUtc
        FROM fn_outbox_message
        WHERE ProcessedAtUtc IS NULL;
        """,
        SqlDataScope.HostOnly);

    public static readonly SqlStatement ReadBacklogMySql = new(
        "outbox.read_backlog.my_sql",
        """
        SELECT COALESCE(
                   SUM(CASE WHEN DeadLetteredAtUtc IS NULL THEN 1 ELSE 0 END),
                   0
               ) AS PendingCount,
               MIN(
                   CASE WHEN DeadLetteredAtUtc IS NULL
                       THEN OccurredAtUtc
                   END
               ) AS OldestOccurredAtUtc,
               COALESCE(
                   SUM(
                       CASE WHEN DeadLetteredAtUtc IS NULL
                                      AND NextAttemptAtUtc IS NOT NULL
                                      AND NextAttemptAtUtc <= @Now
                                      AND (
                                          LockedUntilUtc IS NULL
                                          OR LockedUntilUtc <= @Now
                                      )
                           THEN 1
                           ELSE 0
                       END
                   ),
                   0
               ) AS DueRetryCount,
               COALESCE(
                   SUM(
                       CASE WHEN DeadLetteredAtUtc IS NULL
                                      AND LockedUntilUtc > @Now
                           THEN 1
                           ELSE 0
                       END
                   ),
                   0
               ) AS ActiveLeaseCount,
               COALESCE(
                   SUM(CASE WHEN DeadLetteredAtUtc IS NOT NULL THEN 1 ELSE 0 END),
                   0
               ) AS DeadLetterCount,
               MIN(DeadLetteredAtUtc) AS OldestDeadLetteredAtUtc
        FROM fn_outbox_message
        WHERE ProcessedAtUtc IS NULL;
        """,
        SqlDataScope.HostOnly);

    public static readonly SqlStatement ReadStreamBacklogSqlServer = new(
        "outbox.read_stream_backlog.sql_server",
        """
        SELECT COUNT_BIG(
                   CASE WHEN DeadLetteredAtUtc IS NULL THEN 1 END
               ) AS PendingCount,
               MIN(
                   CASE WHEN DeadLetteredAtUtc IS NULL
                       THEN OccurredAtUtc
                   END
               ) AS OldestOccurredAtUtc,
               COUNT_BIG(
                   CASE WHEN DeadLetteredAtUtc IS NULL
                              AND NextAttemptAtUtc IS NOT NULL
                              AND NextAttemptAtUtc <= @Now
                              AND (
                                  LockedUntilUtc IS NULL
                                  OR LockedUntilUtc <= @Now
                              )
                       THEN 1
                   END
               ) AS DueRetryCount,
               COUNT_BIG(
                   CASE WHEN DeadLetteredAtUtc IS NULL
                              AND LockedUntilUtc > @Now
                       THEN 1
                   END
               ) AS ActiveLeaseCount,
               COUNT_BIG(
                   CASE WHEN DeadLetteredAtUtc IS NOT NULL THEN 1 END
               ) AS DeadLetterCount,
               MIN(DeadLetteredAtUtc) AS OldestDeadLetteredAtUtc
        FROM fn_outbox_message
        WHERE ProcessedAtUtc IS NULL
          AND MessageType = @MessageType
          AND SchemaVersion = @SchemaVersion;
        """,
        SqlDataScope.HostOnly);

    public static readonly SqlStatement ReadStreamBacklogMySql = new(
        "outbox.read_stream_backlog.my_sql",
        """
        SELECT COALESCE(
                   SUM(CASE WHEN DeadLetteredAtUtc IS NULL THEN 1 ELSE 0 END),
                   0
               ) AS PendingCount,
               MIN(
                   CASE WHEN DeadLetteredAtUtc IS NULL
                       THEN OccurredAtUtc
                   END
               ) AS OldestOccurredAtUtc,
               COALESCE(
                   SUM(
                       CASE WHEN DeadLetteredAtUtc IS NULL
                                      AND NextAttemptAtUtc IS NOT NULL
                                      AND NextAttemptAtUtc <= @Now
                                      AND (
                                          LockedUntilUtc IS NULL
                                          OR LockedUntilUtc <= @Now
                                      )
                           THEN 1
                           ELSE 0
                       END
                   ),
                   0
               ) AS DueRetryCount,
               COALESCE(
                   SUM(
                       CASE WHEN DeadLetteredAtUtc IS NULL
                                      AND LockedUntilUtc > @Now
                           THEN 1
                           ELSE 0
                       END
                   ),
                   0
               ) AS ActiveLeaseCount,
               COALESCE(
                   SUM(CASE WHEN DeadLetteredAtUtc IS NOT NULL THEN 1 ELSE 0 END),
                   0
               ) AS DeadLetterCount,
               MIN(DeadLetteredAtUtc) AS OldestDeadLetteredAtUtc
        FROM fn_outbox_message
        WHERE ProcessedAtUtc IS NULL
          AND MessageType = @MessageType
          AND SchemaVersion = @SchemaVersion;
        """,
        SqlDataScope.HostOnly);

    public static readonly SqlStatement ReadVersionRetirementSqlServer = new(
        "outbox.read_version_retirement.sql_server",
        """
        SELECT COUNT_BIG(
                   CASE WHEN DeadLetteredAtUtc IS NULL THEN 1 END
               ) AS PendingCount,
               COUNT_BIG(
                   CASE WHEN DeadLetteredAtUtc IS NOT NULL THEN 1 END
               ) AS DeadLetterCount,
               MIN(OccurredAtUtc) AS OldestUnprocessedOccurredAtUtc
        FROM fn_outbox_message
        WHERE ProcessedAtUtc IS NULL
          AND MessageType IN @MessageTypes
          AND SchemaVersion = @SchemaVersion;
        """,
        SqlDataScope.HostOnly);

    public static readonly SqlStatement ReadVersionRetirementMySql = new(
        "outbox.read_version_retirement.my_sql",
        """
        SELECT COALESCE(
                   SUM(CASE WHEN DeadLetteredAtUtc IS NULL THEN 1 ELSE 0 END),
                   0
               ) AS PendingCount,
               COALESCE(
                   SUM(CASE WHEN DeadLetteredAtUtc IS NOT NULL THEN 1 ELSE 0 END),
                   0
               ) AS DeadLetterCount,
               MIN(OccurredAtUtc) AS OldestUnprocessedOccurredAtUtc
        FROM fn_outbox_message
        WHERE ProcessedAtUtc IS NULL
          AND MessageType IN @MessageTypes
          AND SchemaVersion = @SchemaVersion;
        """,
        SqlDataScope.HostOnly);

    public static readonly SqlStatement AcquireSqlServer = new(
        "outbox.acquire.sql_server",
        """
        ;WITH Pending AS
        (
            SELECT TOP (@BatchSize) *
            FROM fn_outbox_message WITH (UPDLOCK, READPAST, ROWLOCK)
            WHERE ProcessedAtUtc IS NULL
              AND DeadLetteredAtUtc IS NULL
              AND (NextAttemptAtUtc IS NULL OR NextAttemptAtUtc <= @Now)
              AND (LockedUntilUtc IS NULL OR LockedUntilUtc <= @Now)
            ORDER BY OccurredAtUtc
        )
        UPDATE Pending
        SET LockId = @LockId,
            LockedUntilUtc = @LockedUntil,
            Attempts = Attempts + 1
        OUTPUT inserted.Id,
               inserted.LockId,
               inserted.MessageType,
               inserted.SchemaVersion,
               inserted.ContentType,
               inserted.TenantId,
               inserted.TraceId,
               inserted.Payload,
               inserted.Attempts,
               inserted.OccurredAtUtc;
        """,
        SqlDataScope.HostOnly);

    public static readonly SqlStatement SelectClaimableIdsMySql = new(
        "outbox.select_claimable_ids.my_sql",
        """
        SELECT Id
        FROM fn_outbox_message
        WHERE ProcessedAtUtc IS NULL
          AND DeadLetteredAtUtc IS NULL
          AND (NextAttemptAtUtc IS NULL OR NextAttemptAtUtc <= @Now)
          AND (LockedUntilUtc IS NULL OR LockedUntilUtc <= @Now)
        ORDER BY OccurredAtUtc, Id
        LIMIT @BatchSize
        FOR UPDATE SKIP LOCKED;
        """,
        SqlDataScope.HostOnly);

    public static readonly SqlStatement LockOldestOracle = new(
        "outbox.lock_oldest.oracle",
        """
        SELECT Id
        FROM fn_outbox_message
        WHERE Id = (
            SELECT Id
            FROM fn_outbox_message
            WHERE ProcessedAtUtc IS NULL
              AND DeadLetteredAtUtc IS NULL
              AND (NextAttemptAtUtc IS NULL OR NextAttemptAtUtc <= @Now)
              AND (LockedUntilUtc IS NULL OR LockedUntilUtc <= @Now)
            ORDER BY OccurredAtUtc, Id FETCH FIRST 1 ROW ONLY
        )
        FOR UPDATE WAIT 2;
        """,
        SqlDataScope.HostOnly);

    public static readonly SqlStatement DeleteProcessedSqlServer = new(
        "outbox.retention.delete_processed.sql_server",
        """
        ;WITH Candidates AS
        (
            SELECT TOP (@BatchSize) Id
            FROM fn_outbox_message WITH (UPDLOCK, READPAST, ROWLOCK)
            WHERE ProcessedAtUtc IS NOT NULL
              AND DeadLetteredAtUtc IS NULL
              AND ProcessedAtUtc < @CutoffUtc
            ORDER BY ProcessedAtUtc, Id
        )
        DELETE FROM Candidates;
        """,
        SqlDataScope.HostOnly);

    public static readonly SqlStatement SelectProcessedIdsMySql = new(
        "outbox.retention.select_processed_ids.my_sql",
        """
        SELECT Id
        FROM fn_outbox_message
        WHERE ProcessedAtUtc IS NOT NULL
          AND DeadLetteredAtUtc IS NULL
          AND ProcessedAtUtc < @CutoffUtc
        ORDER BY ProcessedAtUtc, Id
        LIMIT @BatchSize
        FOR UPDATE SKIP LOCKED;
        """,
        SqlDataScope.HostOnly);

    public static readonly SqlStatement DeleteProcessedIdsMySql = new(
        "outbox.retention.delete_processed_ids.my_sql",
        """
        DELETE FROM fn_outbox_message
        WHERE Id IN @Ids
          AND ProcessedAtUtc IS NOT NULL
          AND DeadLetteredAtUtc IS NULL
          AND ProcessedAtUtc < @CutoffUtc;
        """,
        SqlDataScope.HostOnly);

    public static readonly SqlStatement ClaimByIdsMySql = new(
        "outbox.claim_by_ids.my_sql",
        """
        UPDATE fn_outbox_message
        SET LockId = @LockId,
            LockedUntilUtc = @LockedUntil,
            Attempts = Attempts + 1
        WHERE Id IN @Ids
          AND ProcessedAtUtc IS NULL
          AND DeadLetteredAtUtc IS NULL
          AND (NextAttemptAtUtc IS NULL OR NextAttemptAtUtc <= @Now)
          AND (LockedUntilUtc IS NULL OR LockedUntilUtc <= @Now);
        """,
        SqlDataScope.HostOnly);

    public static readonly SqlStatement SelectMySqlLease = new(
        "outbox.select_my_sql_lease",
        """
        SELECT Id,
               LockId,
               MessageType,
               SchemaVersion,
               ContentType,
               TenantId,
               TraceId,
               Payload,
               Attempts,
               OccurredAtUtc
        FROM fn_outbox_message
        WHERE LockId = @LockId
        ORDER BY OccurredAtUtc;
        """,
        SqlDataScope.HostOnly);

    public static readonly SqlStatement RenewLease = new(
        "outbox.renew_lease",
        """
        UPDATE fn_outbox_message
        SET LockedUntilUtc = CASE
            WHEN LockedUntilUtc < @LockedUntil THEN @LockedUntil
            ELSE LockedUntilUtc
        END
        WHERE Id IN @Ids
          AND LockId = @LockId
          AND ProcessedAtUtc IS NULL
          AND DeadLetteredAtUtc IS NULL;
        """,
        SqlDataScope.HostOnly);

    public static readonly SqlStatement MarkProcessed = new(
        "outbox.mark_processed",
        """
        UPDATE fn_outbox_message
        SET ProcessedAtUtc = @Now,
            NextAttemptAtUtc = NULL,
            LockId = NULL,
            LockedUntilUtc = NULL,
            Error = NULL,
            DeadLetteredAtUtc = NULL,
            DeadLetterReasonCode = NULL
        WHERE Id = @Id
          AND LockId = @LockId
          AND ProcessedAtUtc IS NULL
          AND DeadLetteredAtUtc IS NULL;
        """,
        SqlDataScope.HostOnly);

    public static readonly SqlStatement MarkFailed = new(
        "outbox.mark_failed",
        """
        UPDATE fn_outbox_message
        SET NextAttemptAtUtc = @NextAttemptAt,
            LockId = NULL,
            LockedUntilUtc = NULL,
            Error = @Error
        WHERE Id = @Id
          AND LockId = @LockId
          AND ProcessedAtUtc IS NULL
          AND DeadLetteredAtUtc IS NULL;
    """,
        SqlDataScope.HostOnly);

    public static readonly SqlStatement MarkDeadLetter = new(
        "outbox.mark_dead_letter",
        """
        UPDATE fn_outbox_message
        SET DeadLetteredAtUtc = @DeadLetteredAt,
            DeadLetterReasonCode = @DeadLetterReasonCode,
            NextAttemptAtUtc = NULL,
            LockId = NULL,
            LockedUntilUtc = NULL,
            Error = @Error
        WHERE Id = @Id
          AND LockId = @LockId
          AND ProcessedAtUtc IS NULL
          AND DeadLetteredAtUtc IS NULL;
        """,
        SqlDataScope.HostOnly);
    /// <summary>一次分组读取活动 Legacy 流，保留上限哨兵行，不逐流发出查询。</summary>
    public static readonly SqlStatement ReadStreamBacklogsSqlServer = new(
        "outbox.read_stream_backlogs.sql_server",
        """
        SELECT TOP (@MaxStreams) MessageType, SchemaVersion,
               COUNT_BIG(CASE WHEN DeadLetteredAtUtc IS NULL THEN 1 END) AS PendingCount,
               MIN(CASE WHEN DeadLetteredAtUtc IS NULL THEN OccurredAtUtc END) AS OldestOccurredAtUtc,
               COUNT_BIG(CASE WHEN DeadLetteredAtUtc IS NULL AND NextAttemptAtUtc <= @Now AND (LockedUntilUtc IS NULL OR LockedUntilUtc <= @Now) THEN 1 END) AS DueRetryCount,
               COUNT_BIG(CASE WHEN DeadLetteredAtUtc IS NULL AND LockedUntilUtc > @Now THEN 1 END) AS ActiveLeaseCount,
               COUNT_BIG(CASE WHEN DeadLetteredAtUtc IS NOT NULL THEN 1 END) AS DeadLetterCount,
               MIN(DeadLetteredAtUtc) AS OldestDeadLetteredAtUtc
        FROM fn_outbox_message WHERE ProcessedAtUtc IS NULL
        GROUP BY MessageType, SchemaVersion ORDER BY MessageType, SchemaVersion
        """, SqlDataScope.HostOnly);

    /// <summary>一次分组读取活动 Legacy 流，保留上限哨兵行，不逐流发出查询。</summary>
    public static readonly SqlStatement ReadStreamBacklogsMySql = new(
        "outbox.read_stream_backlogs.my_sql",
        """
        SELECT MessageType, SchemaVersion,
               CAST(SUM(CASE WHEN DeadLetteredAtUtc IS NULL THEN 1 ELSE 0 END) AS SIGNED) AS PendingCount,
               MIN(CASE WHEN DeadLetteredAtUtc IS NULL THEN OccurredAtUtc END) AS OldestOccurredAtUtc,
               CAST(SUM(CASE WHEN DeadLetteredAtUtc IS NULL AND NextAttemptAtUtc <= @Now AND (LockedUntilUtc IS NULL OR LockedUntilUtc <= @Now) THEN 1 ELSE 0 END) AS SIGNED) AS DueRetryCount,
               CAST(SUM(CASE WHEN DeadLetteredAtUtc IS NULL AND LockedUntilUtc > @Now THEN 1 ELSE 0 END) AS SIGNED) AS ActiveLeaseCount,
               CAST(SUM(CASE WHEN DeadLetteredAtUtc IS NOT NULL THEN 1 ELSE 0 END) AS SIGNED) AS DeadLetterCount,
               MIN(DeadLetteredAtUtc) AS OldestDeadLetteredAtUtc
        FROM fn_outbox_message WHERE ProcessedAtUtc IS NULL
        GROUP BY MessageType, SchemaVersion ORDER BY MessageType, SchemaVersion LIMIT @MaxStreams
        """, SqlDataScope.HostOnly);

}
