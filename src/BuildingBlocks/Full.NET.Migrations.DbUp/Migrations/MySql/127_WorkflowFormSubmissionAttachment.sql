-- 127：工作流表单提交附件投影表，供 Files claim 探测与运行时授权校验。

CREATE TABLE IF NOT EXISTS fn_workflow_form_submission_attachment (
    Id BINARY(16) NOT NULL COMMENT '逻辑主键',
    SubmissionId BINARY(16) NOT NULL COMMENT '表单提交标识',
    InstanceId BINARY(16) NOT NULL COMMENT '流程实例标识',
    FieldKey varchar(64) CHARACTER SET utf8mb4 COLLATE utf8mb4_bin NOT NULL COMMENT '字段键',
    FileId BINARY(16) NOT NULL COMMENT '附件文件标识',
    TenantScopeKey varchar(128) CHARACTER SET utf8mb4 COLLATE utf8mb4_bin NOT NULL COMMENT '租户作用域键',
    CreatedAtUtc datetime(6) NOT NULL COMMENT '创建时间(UTC)',
    CONSTRAINT PK_fn_workflow_form_submission_attachment PRIMARY KEY (Id),
    CONSTRAINT FK_fn_workflow_form_submission_attachment_Submission
        FOREIGN KEY (SubmissionId) REFERENCES fn_workflow_form_submission(Id),
    CONSTRAINT FK_fn_workflow_form_submission_attachment_Instance
        FOREIGN KEY (InstanceId) REFERENCES fn_workflow_instance(Id),
    CONSTRAINT UX_fn_workflow_form_submission_attachment_SubmissionFieldFile
        UNIQUE (SubmissionId, FieldKey, FileId),
    KEY IX_fn_workflow_form_submission_attachment_SubmissionId (SubmissionId),
    KEY IX_fn_workflow_form_submission_attachment_FileId (FileId)
) COMMENT='工作流表单提交附件投影表' ENGINE=InnoDB;

-- 兼顾旧脚本在建表或建索引后中断。同名异构索引由 CREATE INDEX 明确拒绝。
SET @IndexMatches = (
    SELECT COUNT(*) = 1 AND MIN(NON_UNIQUE) = 1 AND MAX(NON_UNIQUE) = 1
        AND SUM(SUB_PART IS NOT NULL OR INDEX_TYPE <> 'BTREE' OR IS_VISIBLE <> 'YES') = 0
        AND GROUP_CONCAT(CONCAT(COLUMN_NAME, ':', COLLATION) ORDER BY SEQ_IN_INDEX SEPARATOR ',') = 'SubmissionId:A'
    FROM information_schema.STATISTICS
    WHERE TABLE_SCHEMA = DATABASE() AND TABLE_NAME = 'fn_workflow_form_submission_attachment'
      AND INDEX_NAME = 'IX_fn_workflow_form_submission_attachment_SubmissionId'
);
SET @EnsureIndex = IF(@IndexMatches,
    'SELECT 1',
    'CREATE INDEX IX_fn_workflow_form_submission_attachment_SubmissionId ON fn_workflow_form_submission_attachment (SubmissionId)');
PREPARE EnsureMigrationIndex FROM @EnsureIndex;
EXECUTE EnsureMigrationIndex;
DEALLOCATE PREPARE EnsureMigrationIndex;

SET @IndexMatches = (
    SELECT COUNT(*) = 1 AND MIN(NON_UNIQUE) = 1 AND MAX(NON_UNIQUE) = 1
        AND SUM(SUB_PART IS NOT NULL OR INDEX_TYPE <> 'BTREE' OR IS_VISIBLE <> 'YES') = 0
        AND GROUP_CONCAT(CONCAT(COLUMN_NAME, ':', COLLATION) ORDER BY SEQ_IN_INDEX SEPARATOR ',') = 'FileId:A'
    FROM information_schema.STATISTICS
    WHERE TABLE_SCHEMA = DATABASE() AND TABLE_NAME = 'fn_workflow_form_submission_attachment'
      AND INDEX_NAME = 'IX_fn_workflow_form_submission_attachment_FileId'
);
SET @EnsureIndex = IF(@IndexMatches,
    'SELECT 1',
    'CREATE INDEX IX_fn_workflow_form_submission_attachment_FileId ON fn_workflow_form_submission_attachment (FileId)');
PREPARE EnsureMigrationIndex FROM @EnsureIndex;
EXECUTE EnsureMigrationIndex;
DEALLOCATE PREPARE EnsureMigrationIndex;
