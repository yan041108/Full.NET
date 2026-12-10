-- 144：通知 Intent 邮件附件投影表，供 Files claim 探测与 Worker 有界装载。

CREATE TABLE IF NOT EXISTS fn_notifications_intent_attachment (
    Id BINARY(16) NOT NULL COMMENT '逻辑主键',
    IntentId BINARY(16) NOT NULL COMMENT '通知意图标识',
    FileId BINARY(16) NOT NULL COMMENT '附件文件标识',
    SortOrder int NOT NULL COMMENT '排序序号',
    CreatedAtUtc datetime(6) NOT NULL COMMENT '创建时间(UTC)',
    CONSTRAINT PK_fn_notifications_intent_attachment PRIMARY KEY (Id),
    CONSTRAINT FK_fn_notifications_intent_attachment_Intent
        FOREIGN KEY (IntentId) REFERENCES fn_notifications_intent(Id),
    CONSTRAINT UX_fn_notifications_intent_attachment_IntentFile
        UNIQUE (IntentId, FileId),
    CONSTRAINT CK_fn_notifications_intent_attachment_SortOrder CHECK (SortOrder >= 0),
    KEY IX_fn_notifications_intent_attachment_IntentId (IntentId),
    KEY IX_fn_notifications_intent_attachment_FileId (FileId)
) COMMENT='通知意图邮件附件投影表' ENGINE=InnoDB;

-- 兼顾旧脚本在建表或建索引后中断。同名异构索引由 CREATE INDEX 明确拒绝。
SET @IndexMatches = (
    SELECT COUNT(*) = 1 AND MIN(NON_UNIQUE) = 1 AND MAX(NON_UNIQUE) = 1
        AND SUM(SUB_PART IS NOT NULL OR INDEX_TYPE <> 'BTREE' OR IS_VISIBLE <> 'YES') = 0
        AND GROUP_CONCAT(CONCAT(COLUMN_NAME, ':', COLLATION) ORDER BY SEQ_IN_INDEX SEPARATOR ',') = 'IntentId:A'
    FROM information_schema.STATISTICS
    WHERE TABLE_SCHEMA = DATABASE() AND TABLE_NAME = 'fn_notifications_intent_attachment'
      AND INDEX_NAME = 'IX_fn_notifications_intent_attachment_IntentId'
);
SET @EnsureIndex = IF(@IndexMatches,
    'SELECT 1',
    'CREATE INDEX IX_fn_notifications_intent_attachment_IntentId ON fn_notifications_intent_attachment (IntentId)');
PREPARE EnsureMigrationIndex FROM @EnsureIndex;
EXECUTE EnsureMigrationIndex;
DEALLOCATE PREPARE EnsureMigrationIndex;

SET @IndexMatches = (
    SELECT COUNT(*) = 1 AND MIN(NON_UNIQUE) = 1 AND MAX(NON_UNIQUE) = 1
        AND SUM(SUB_PART IS NOT NULL OR INDEX_TYPE <> 'BTREE' OR IS_VISIBLE <> 'YES') = 0
        AND GROUP_CONCAT(CONCAT(COLUMN_NAME, ':', COLLATION) ORDER BY SEQ_IN_INDEX SEPARATOR ',') = 'FileId:A'
    FROM information_schema.STATISTICS
    WHERE TABLE_SCHEMA = DATABASE() AND TABLE_NAME = 'fn_notifications_intent_attachment'
      AND INDEX_NAME = 'IX_fn_notifications_intent_attachment_FileId'
);
SET @EnsureIndex = IF(@IndexMatches,
    'SELECT 1',
    'CREATE INDEX IX_fn_notifications_intent_attachment_FileId ON fn_notifications_intent_attachment (FileId)');
PREPARE EnsureMigrationIndex FROM @EnsureIndex;
EXECUTE EnsureMigrationIndex;
DEALLOCATE PREPARE EnsureMigrationIndex;
