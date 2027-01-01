-- SQL Server 的 029 已按时间降序、Id 升序建立收件人索引。热点实测未支持额外的作用域索引。
-- 正常部署只验证现有键方向。单独恢复缺失的索引时，保留 029 的既有对象名。
DECLARE @inbox int = OBJECT_ID(N'dbo.fn_notifications_inbox_message', N'U');
IF NOT EXISTS (SELECT 1 FROM sys.indexes WHERE object_id = @inbox
    AND name = N'IX_fn_notifications_inbox_message_RecipientCreatedAtUtc')
BEGIN
    CREATE INDEX IX_fn_notifications_inbox_message_RecipientCreatedAtUtc
        ON dbo.fn_notifications_inbox_message (RecipientUserId, CreatedAtUtc DESC, Id);
END;

IF NOT EXISTS (
    SELECT 1
    FROM sys.indexes AS ix
    JOIN sys.index_columns AS ic ON ix.object_id = ic.object_id AND ix.index_id = ic.index_id
    JOIN sys.columns AS col ON col.object_id = ic.object_id AND col.column_id = ic.column_id
    WHERE ix.object_id = @inbox AND ix.name = N'IX_fn_notifications_inbox_message_RecipientCreatedAtUtc'
      AND ix.is_disabled = 0 AND ix.has_filter = 0 AND ic.key_ordinal > 0
    GROUP BY ix.index_id
    HAVING COUNT(*) = 3 AND SUM(CASE
        WHEN ic.key_ordinal = 1 AND col.name = N'RecipientUserId' AND ic.is_descending_key = 0 THEN 1
        WHEN ic.key_ordinal = 2 AND col.name = N'CreatedAtUtc' AND ic.is_descending_key = 1 THEN 1
        WHEN ic.key_ordinal = 3 AND col.name = N'Id' AND ic.is_descending_key = 0 THEN 1
        ELSE 0 END) = 3
)
    THROW 50441, N'Inbox cursor index definition mismatch.', 1;
