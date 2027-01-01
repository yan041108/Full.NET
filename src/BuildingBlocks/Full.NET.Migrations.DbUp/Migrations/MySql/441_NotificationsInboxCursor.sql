-- 站内信按作用域和收件人等值定位，时间降序、同一时间按 Id 升序。
-- 未记账重放时先确认新索引可见且键方向正确，只有新索引可用时才退役旧索引。
DROP PROCEDURE IF EXISTS fn_notifications_inbox_cursor_441;
DELIMITER $$
CREATE PROCEDURE fn_notifications_inbox_cursor_441()
BEGIN
    IF NOT EXISTS (
        SELECT 1 FROM information_schema.STATISTICS
        WHERE TABLE_SCHEMA = DATABASE() AND TABLE_NAME = 'fn_notifications_inbox_message'
          AND INDEX_NAME = 'IX_fn_notifications_inbox_message_TenantScopeKey_Recipi_00cc8738'
    ) THEN
        ALTER TABLE fn_notifications_inbox_message
            ADD INDEX IX_fn_notifications_inbox_message_TenantScopeKey_Recipi_00cc8738 (TenantScopeKey, RecipientUserId, CreatedAtUtc DESC, Id ASC),
            ALGORITHM=INPLACE, LOCK=NONE;
    END IF;
    IF NOT EXISTS (
        SELECT 1 FROM information_schema.STATISTICS
        WHERE TABLE_SCHEMA = DATABASE() AND TABLE_NAME = 'fn_notifications_inbox_message'
          AND INDEX_NAME = 'IX_fn_notifications_inbox_message_TenantScopeKey_Recipi_00cc8738'
        GROUP BY INDEX_NAME
        HAVING COUNT(*) = 4 AND MIN(NON_UNIQUE) = 1 AND COUNT(SUB_PART) = 0 AND MIN(IS_VISIBLE) = 'YES'
           AND GROUP_CONCAT(CONCAT(COLUMN_NAME, ':', COLLATION) ORDER BY SEQ_IN_INDEX)
               = 'TenantScopeKey:A,RecipientUserId:A,CreatedAtUtc:D,Id:A'
    ) THEN
        SIGNAL SQLSTATE '45000' SET MESSAGE_TEXT = 'Inbox cursor index definition mismatch.';
    END IF;
    IF EXISTS (
        SELECT 1 FROM information_schema.STATISTICS
        WHERE TABLE_SCHEMA = DATABASE() AND TABLE_NAME = 'fn_notifications_inbox_message'
          AND INDEX_NAME = 'IX_fn_notifications_inbox_message_RecipientCreatedAtUtc'
    ) THEN
        ALTER TABLE fn_notifications_inbox_message DROP INDEX IX_fn_notifications_inbox_message_RecipientCreatedAtUtc;
    END IF;
END$$
DELIMITER ;
CALL fn_notifications_inbox_cursor_441();
DROP PROCEDURE IF EXISTS fn_notifications_inbox_cursor_441;
