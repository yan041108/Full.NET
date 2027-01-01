-- 每个任职同一标签只保留一条，支持按任职批量读取、按租户和标签反查人员。
CREATE TABLE IF NOT EXISTS fn_organization_position_tag (
    Id binary(16) NOT NULL COMMENT '逻辑主键',
    TenantId binary(16) NOT NULL COMMENT '租户标识',
    AssignmentId binary(16) NOT NULL COMMENT '用户职位隶属标识',
    TagName varchar(32) CHARACTER SET utf8mb4 COLLATE utf8mb4_bin NOT NULL COMMENT '人员标签名称，精确匹配',
    CONSTRAINT PK_fn_organization_position_tag PRIMARY KEY (Id),
    CONSTRAINT UX_fn_organization_position_tag_TenantId_TagName_AssignmentId UNIQUE (TenantId, TagName, AssignmentId),
    INDEX IX_fn_organization_position_tag_TenantId_AssignmentId (TenantId, AssignmentId)
) ENGINE=InnoDB COMMENT='租户内用户任职的人员标签';
