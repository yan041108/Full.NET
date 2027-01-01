-- 每个任职同一标签只保留一条，支持按任职批量读取、按租户和标签反查人员。
IF OBJECT_ID(N'dbo.fn_organization_position_tag', N'U') IS NULL
BEGIN
    CREATE TABLE dbo.fn_organization_position_tag (
        Id uniqueidentifier NOT NULL,
        TenantId uniqueidentifier NOT NULL,
        AssignmentId uniqueidentifier NOT NULL,
        TagName nvarchar(32) COLLATE Latin1_General_100_BIN2 NOT NULL,
        CONSTRAINT PK_fn_organization_position_tag PRIMARY KEY CLUSTERED (Id),
        CONSTRAINT UX_fn_organization_position_tag_TenantId_TagName_AssignmentId UNIQUE (TenantId, TagName, AssignmentId)
    );
    CREATE INDEX IX_fn_organization_position_tag_TenantId_AssignmentId ON dbo.fn_organization_position_tag (TenantId, AssignmentId);
    EXEC sys.sp_addextendedproperty @name=N'MS_Description', @value=N'租户内用户任职的人员标签', @level0type=N'SCHEMA', @level0name=N'dbo', @level1type=N'TABLE', @level1name=N'fn_organization_position_tag';
    EXEC sys.sp_addextendedproperty @name=N'MS_Description', @value=N'逻辑主键', @level0type=N'SCHEMA', @level0name=N'dbo', @level1type=N'TABLE', @level1name=N'fn_organization_position_tag', @level2type=N'COLUMN', @level2name=N'Id';
    EXEC sys.sp_addextendedproperty @name=N'MS_Description', @value=N'租户标识', @level0type=N'SCHEMA', @level0name=N'dbo', @level1type=N'TABLE', @level1name=N'fn_organization_position_tag', @level2type=N'COLUMN', @level2name=N'TenantId';
    EXEC sys.sp_addextendedproperty @name=N'MS_Description', @value=N'用户职位隶属标识', @level0type=N'SCHEMA', @level0name=N'dbo', @level1type=N'TABLE', @level1name=N'fn_organization_position_tag', @level2type=N'COLUMN', @level2name=N'AssignmentId';
    EXEC sys.sp_addextendedproperty @name=N'MS_Description', @value=N'人员标签名称，精确匹配', @level0type=N'SCHEMA', @level0name=N'dbo', @level1type=N'TABLE', @level1name=N'fn_organization_position_tag', @level2type=N'COLUMN', @level2name=N'TagName';
END;
