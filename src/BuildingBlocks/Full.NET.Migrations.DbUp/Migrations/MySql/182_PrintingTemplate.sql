-- 182：Printing 模板与发布版本表。

CREATE TABLE IF NOT EXISTS fn_printing_template (
    Id char(36) NOT NULL COMMENT '逻辑主键',
    TemplateKey varchar(128) NOT NULL COMMENT '模板稳定键',
    Name varchar(128) NOT NULL COMMENT '名称',
    FormSchemaKey varchar(128) NOT NULL COMMENT '表单结构键',
    LayoutHtml longtext NOT NULL COMMENT '布局 HTML',
    LatestPublishedVersionNumber int NOT NULL DEFAULT 0 COMMENT '最新已发布版本号',
    IsEnabled bit(1) NOT NULL DEFAULT 1 COMMENT '是否启用',
    CreatedAtUtc datetime(6) NOT NULL COMMENT '创建时间(UTC)',
    UpdatedAtUtc datetime(6) NULL COMMENT '更新时间(UTC)',
    Version int NOT NULL DEFAULT 1 COMMENT '乐观并发版本号',
    PRIMARY KEY (Id),
    CONSTRAINT CK_fn_printing_template_LatestPublishedVersionNumber CHECK (LatestPublishedVersionNumber >= 0),
    UNIQUE KEY UX_fn_printing_template_TemplateKey (TemplateKey)
) COMMENT='打印模板表' ENGINE=InnoDB DEFAULT CHARSET=utf8mb4 COLLATE=utf8mb4_unicode_ci;

CREATE TABLE IF NOT EXISTS fn_printing_template_version (
    Id char(36) NOT NULL COMMENT '逻辑主键',
    TemplateId char(36) NOT NULL COMMENT '模板标识',
    VersionNumber int NOT NULL COMMENT '版本号',
    LayoutHtml longtext NOT NULL COMMENT '布局 HTML',
    ChangeNote varchar(512) NULL COMMENT '变更说明',
    PublishedByUserId char(36) NOT NULL COMMENT '发布人用户标识',
    PublishedAtUtc datetime(6) NOT NULL COMMENT '发布时间(UTC)',
    PRIMARY KEY (Id),
    CONSTRAINT CK_fn_printing_template_version_VersionNumber CHECK (VersionNumber > 0),
    UNIQUE KEY UX_fn_printing_template_version_TemplateId_VersionNumber (TemplateId, VersionNumber)
) COMMENT='打印模板版本表' ENGINE=InnoDB DEFAULT CHARSET=utf8mb4 COLLATE=utf8mb4_unicode_ci;

-- 兼顾旧脚本在建表或建索引后中断。同名异构索引由 CREATE INDEX 明确拒绝。
SET @IndexMatches = (
    SELECT COUNT(*) = 1 AND MIN(NON_UNIQUE) = 0 AND MAX(NON_UNIQUE) = 0
        AND SUM(SUB_PART IS NOT NULL OR INDEX_TYPE <> 'BTREE' OR IS_VISIBLE <> 'YES') = 0
        AND GROUP_CONCAT(CONCAT(COLUMN_NAME, ':', COLLATION) ORDER BY SEQ_IN_INDEX SEPARATOR ',') = 'TemplateKey:A'
    FROM information_schema.STATISTICS
    WHERE TABLE_SCHEMA = DATABASE() AND TABLE_NAME = 'fn_printing_template'
      AND INDEX_NAME = 'UX_fn_printing_template_TemplateKey'
);
SET @EnsureIndex = IF(@IndexMatches,
    'SELECT 1',
    'CREATE UNIQUE INDEX UX_fn_printing_template_TemplateKey ON fn_printing_template (TemplateKey)');
PREPARE EnsureMigrationIndex FROM @EnsureIndex;
EXECUTE EnsureMigrationIndex;
DEALLOCATE PREPARE EnsureMigrationIndex;

SET @IndexMatches = (
    SELECT COUNT(*) = 2 AND MIN(NON_UNIQUE) = 0 AND MAX(NON_UNIQUE) = 0
        AND SUM(SUB_PART IS NOT NULL OR INDEX_TYPE <> 'BTREE' OR IS_VISIBLE <> 'YES') = 0
        AND GROUP_CONCAT(CONCAT(COLUMN_NAME, ':', COLLATION) ORDER BY SEQ_IN_INDEX SEPARATOR ',') = 'TemplateId:A,VersionNumber:A'
    FROM information_schema.STATISTICS
    WHERE TABLE_SCHEMA = DATABASE() AND TABLE_NAME = 'fn_printing_template_version'
      AND INDEX_NAME = 'UX_fn_printing_template_version_TemplateId_VersionNumber'
);
SET @EnsureIndex = IF(@IndexMatches,
    'SELECT 1',
    'CREATE UNIQUE INDEX UX_fn_printing_template_version_TemplateId_VersionNumber ON fn_printing_template_version (TemplateId, VersionNumber)');
PREPARE EnsureMigrationIndex FROM @EnsureIndex;
EXECUTE EnsureMigrationIndex;
DEALLOCATE PREPARE EnsureMigrationIndex;
