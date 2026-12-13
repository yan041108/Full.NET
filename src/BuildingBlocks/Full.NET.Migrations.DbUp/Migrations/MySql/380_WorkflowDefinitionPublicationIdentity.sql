-- 对完整发布输入去重；标题按原文计算摘要，空标题采用统一的空字符串。
SET @ddl := IF(EXISTS (
    SELECT 1 FROM information_schema.COLUMNS WHERE TABLE_SCHEMA = DATABASE()
        AND TABLE_NAME = 'fn_workflow_definition_version' AND COLUMN_NAME = 'PublicationTitleHash'),
    'SELECT 1',
    'ALTER TABLE fn_workflow_definition_version ADD COLUMN PublicationTitleHash BINARY(32) GENERATED ALWAYS AS (UNHEX(SHA2(COALESCE(BusinessTitleTemplate, ''''), 256))) STORED COMMENT ''发布标题原文摘要''');
PREPARE stmt FROM @ddl;
EXECUTE stmt;
DEALLOCATE PREPARE stmt;

SET @ddl := IF(EXISTS (
    SELECT 1 FROM information_schema.STATISTICS WHERE TABLE_SCHEMA = DATABASE()
        AND TABLE_NAME = 'fn_workflow_definition_version' AND INDEX_NAME = 'UX_fn_workflow_definition_version_Publication'),
    'SELECT 1',
    'CREATE UNIQUE INDEX UX_fn_workflow_definition_version_Publication ON fn_workflow_definition_version(DefinitionId, ContentHash, FormVersionId, PublicationTitleHash)');
PREPARE stmt FROM @ddl;
EXECUTE stmt;
DEALLOCATE PREPARE stmt;

-- 确认新约束已建立后才移除旧约束；DDL 各步可从中断处恢复。
SET @ddl := IF(EXISTS (
    SELECT 1 FROM information_schema.STATISTICS WHERE TABLE_SCHEMA = DATABASE()
        AND TABLE_NAME = 'fn_workflow_definition_version' AND INDEX_NAME = 'UX_fn_workflow_definition_version_Definition_Hash'),
    'DROP INDEX UX_fn_workflow_definition_version_Definition_Hash ON fn_workflow_definition_version',
    'SELECT 1');
PREPARE stmt FROM @ddl;
EXECUTE stmt;
DEALLOCATE PREPARE stmt;
