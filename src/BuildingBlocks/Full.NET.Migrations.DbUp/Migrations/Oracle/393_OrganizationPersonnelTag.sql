-- 每个任职同一标签只保留一条，支持按任职批量读取、按租户和标签反查人员。
CREATE TABLE IF NOT EXISTS fn_organization_position_tag (
    Id RAW(16) NOT NULL,
    TenantId RAW(16) NOT NULL,
    AssignmentId RAW(16) NOT NULL,
    TagName VARCHAR2(32 CHAR) NOT NULL,
    CONSTRAINT PK_fn_organization_position_tag PRIMARY KEY (Id),
    CONSTRAINT UX_fn_organization_position_tag_TenantId_TagName_AssignmentId UNIQUE (TenantId, TagName, AssignmentId)
);
COMMENT ON TABLE fn_organization_position_tag IS '租户内用户任职的人员标签';
COMMENT ON COLUMN fn_organization_position_tag.Id IS '逻辑主键';
COMMENT ON COLUMN fn_organization_position_tag.TenantId IS '租户标识';
COMMENT ON COLUMN fn_organization_position_tag.AssignmentId IS '用户职位隶属标识';
COMMENT ON COLUMN fn_organization_position_tag.TagName IS '人员标签名称，精确匹配';
CREATE INDEX IF NOT EXISTS IX_fn_organization_position_tag_TenantId_AssignmentId ON fn_organization_position_tag (TenantId, AssignmentId);
