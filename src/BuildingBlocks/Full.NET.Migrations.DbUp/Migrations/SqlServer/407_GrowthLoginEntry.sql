-- 407：产品进入凭证按登录原件及产品活动日分别去重，切换积分计划不能重置资格。
IF OBJECT_ID(N'dbo.fn_growth_entry', N'U') IS NULL
BEGIN
CREATE TABLE fn_growth_entry (
    Id uniqueidentifier NOT NULL,
    TenantId uniqueidentifier NOT NULL,
    ProductCode nvarchar(48) NOT NULL,
    ProgramId uniqueidentifier NOT NULL,
    UserId uniqueidentifier NOT NULL,
    SourceId uniqueidentifier NOT NULL,
    AdmissionVersion int NOT NULL,
    RuleVersion int NOT NULL,
    ActivityDate int NOT NULL,
    OccurredAtUtc datetimeoffset(6) NOT NULL,
    CreatedAtUtc datetimeoffset(6) NOT NULL,
    CONSTRAINT PK_fn_growth_entry PRIMARY KEY CLUSTERED (Id),
    CONSTRAINT UX_fn_growth_entry_TenantId_ProductCode_UserId_ActivityDate UNIQUE (TenantId, ProductCode, UserId, ActivityDate),
    CONSTRAINT UX_fn_growth_entry_TenantId_SourceId UNIQUE (TenantId, SourceId)
);
END;
IF NOT EXISTS (SELECT 1 FROM sys.extended_properties WHERE major_id = OBJECT_ID(N'dbo.fn_growth_entry') AND minor_id = 0 AND name = N'MS_Description')
    EXEC sys.sp_addextendedproperty @name=N'MS_Description', @value=N'交互登录进入产品的持久凭证', @level0type=N'SCHEMA', @level0name=N'dbo', @level1type=N'TABLE', @level1name=N'fn_growth_entry';
IF NOT EXISTS (SELECT 1 FROM sys.extended_properties WHERE major_id = OBJECT_ID(N'dbo.fn_growth_entry') AND minor_id = COLUMNPROPERTY(OBJECT_ID(N'dbo.fn_growth_entry'), N'Id', 'ColumnId') AND name = N'MS_Description')
    EXEC sys.sp_addextendedproperty @name=N'MS_Description', @value=N'产品进入凭证主键', @level0type=N'SCHEMA', @level0name=N'dbo', @level1type=N'TABLE', @level1name=N'fn_growth_entry', @level2type=N'COLUMN', @level2name=N'Id';
IF NOT EXISTS (SELECT 1 FROM sys.extended_properties WHERE major_id = OBJECT_ID(N'dbo.fn_growth_entry') AND minor_id = COLUMNPROPERTY(OBJECT_ID(N'dbo.fn_growth_entry'), N'TenantId', 'ColumnId') AND name = N'MS_Description')
    EXEC sys.sp_addextendedproperty @name=N'MS_Description', @value=N'登录奖励租户标识', @level0type=N'SCHEMA', @level0name=N'dbo', @level1type=N'TABLE', @level1name=N'fn_growth_entry', @level2type=N'COLUMN', @level2name=N'TenantId';
IF NOT EXISTS (SELECT 1 FROM sys.extended_properties WHERE major_id = OBJECT_ID(N'dbo.fn_growth_entry') AND minor_id = COLUMNPROPERTY(OBJECT_ID(N'dbo.fn_growth_entry'), N'ProductCode', 'ColumnId') AND name = N'MS_Description')
    EXEC sys.sp_addextendedproperty @name=N'MS_Description', @value=N'受信产品编码', @level0type=N'SCHEMA', @level0name=N'dbo', @level1type=N'TABLE', @level1name=N'fn_growth_entry', @level2type=N'COLUMN', @level2name=N'ProductCode';
IF NOT EXISTS (SELECT 1 FROM sys.extended_properties WHERE major_id = OBJECT_ID(N'dbo.fn_growth_entry') AND minor_id = COLUMNPROPERTY(OBJECT_ID(N'dbo.fn_growth_entry'), N'ProgramId', 'ColumnId') AND name = N'MS_Description')
    EXEC sys.sp_addextendedproperty @name=N'MS_Description', @value=N'进入时的积分计划', @level0type=N'SCHEMA', @level0name=N'dbo', @level1type=N'TABLE', @level1name=N'fn_growth_entry', @level2type=N'COLUMN', @level2name=N'ProgramId';
IF NOT EXISTS (SELECT 1 FROM sys.extended_properties WHERE major_id = OBJECT_ID(N'dbo.fn_growth_entry') AND minor_id = COLUMNPROPERTY(OBJECT_ID(N'dbo.fn_growth_entry'), N'UserId', 'ColumnId') AND name = N'MS_Description')
    EXEC sys.sp_addextendedproperty @name=N'MS_Description', @value=N'交互认证用户', @level0type=N'SCHEMA', @level0name=N'dbo', @level1type=N'TABLE', @level1name=N'fn_growth_entry', @level2type=N'COLUMN', @level2name=N'UserId';
IF NOT EXISTS (SELECT 1 FROM sys.extended_properties WHERE major_id = OBJECT_ID(N'dbo.fn_growth_entry') AND minor_id = COLUMNPROPERTY(OBJECT_ID(N'dbo.fn_growth_entry'), N'SourceId', 'ColumnId') AND name = N'MS_Description')
    EXEC sys.sp_addextendedproperty @name=N'MS_Description', @value=N'原始密码登录标识', @level0type=N'SCHEMA', @level0name=N'dbo', @level1type=N'TABLE', @level1name=N'fn_growth_entry', @level2type=N'COLUMN', @level2name=N'SourceId';
IF NOT EXISTS (SELECT 1 FROM sys.extended_properties WHERE major_id = OBJECT_ID(N'dbo.fn_growth_entry') AND minor_id = COLUMNPROPERTY(OBJECT_ID(N'dbo.fn_growth_entry'), N'AdmissionVersion', 'ColumnId') AND name = N'MS_Description')
    EXEC sys.sp_addextendedproperty @name=N'MS_Description', @value=N'产品准入版本', @level0type=N'SCHEMA', @level0name=N'dbo', @level1type=N'TABLE', @level1name=N'fn_growth_entry', @level2type=N'COLUMN', @level2name=N'AdmissionVersion';
IF NOT EXISTS (SELECT 1 FROM sys.extended_properties WHERE major_id = OBJECT_ID(N'dbo.fn_growth_entry') AND minor_id = COLUMNPROPERTY(OBJECT_ID(N'dbo.fn_growth_entry'), N'RuleVersion', 'ColumnId') AND name = N'MS_Description')
    EXEC sys.sp_addextendedproperty @name=N'MS_Description', @value=N'进入时核实的活动版本', @level0type=N'SCHEMA', @level0name=N'dbo', @level1type=N'TABLE', @level1name=N'fn_growth_entry', @level2type=N'COLUMN', @level2name=N'RuleVersion';
IF NOT EXISTS (SELECT 1 FROM sys.extended_properties WHERE major_id = OBJECT_ID(N'dbo.fn_growth_entry') AND minor_id = COLUMNPROPERTY(OBJECT_ID(N'dbo.fn_growth_entry'), N'ActivityDate', 'ColumnId') AND name = N'MS_Description')
    EXEC sys.sp_addextendedproperty @name=N'MS_Description', @value=N'登录所属活动日', @level0type=N'SCHEMA', @level0name=N'dbo', @level1type=N'TABLE', @level1name=N'fn_growth_entry', @level2type=N'COLUMN', @level2name=N'ActivityDate';
IF NOT EXISTS (SELECT 1 FROM sys.extended_properties WHERE major_id = OBJECT_ID(N'dbo.fn_growth_entry') AND minor_id = COLUMNPROPERTY(OBJECT_ID(N'dbo.fn_growth_entry'), N'OccurredAtUtc', 'ColumnId') AND name = N'MS_Description')
    EXEC sys.sp_addextendedproperty @name=N'MS_Description', @value=N'交互认证完成时刻（UTC）', @level0type=N'SCHEMA', @level0name=N'dbo', @level1type=N'TABLE', @level1name=N'fn_growth_entry', @level2type=N'COLUMN', @level2name=N'OccurredAtUtc';
IF NOT EXISTS (SELECT 1 FROM sys.extended_properties WHERE major_id = OBJECT_ID(N'dbo.fn_growth_entry') AND minor_id = COLUMNPROPERTY(OBJECT_ID(N'dbo.fn_growth_entry'), N'CreatedAtUtc', 'ColumnId') AND name = N'MS_Description')
    EXEC sys.sp_addextendedproperty @name=N'MS_Description', @value=N'进入产品的确认时刻（UTC）', @level0type=N'SCHEMA', @level0name=N'dbo', @level1type=N'TABLE', @level1name=N'fn_growth_entry', @level2type=N'COLUMN', @level2name=N'CreatedAtUtc';
