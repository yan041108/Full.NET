-- 442：补签与独立贡献复核使用成长值和原件表。
IF OBJECT_ID(N'dbo.fn_growth_experience', N'U') IS NULL
BEGIN
CREATE TABLE fn_growth_experience (
    Id uniqueidentifier NOT NULL,
    TenantId uniqueidentifier NOT NULL,
    ProductCode nvarchar(48) NOT NULL,
    UserId uniqueidentifier NOT NULL,
    Experience bigint NOT NULL,
    Version int NOT NULL,
    CONSTRAINT PK_fn_growth_experience PRIMARY KEY CLUSTERED (Id),
    CONSTRAINT UX_fn_growth_experience_TenantId_ProductCode_UserId UNIQUE (TenantId, ProductCode, UserId),
    CONSTRAINT CK_fn_growth_experience_Experience CHECK (Experience >= 0),
    CONSTRAINT CK_fn_growth_experience_Version CHECK (Version >= 1)
);
END;
IF NOT EXISTS (SELECT 1 FROM sys.extended_properties WHERE major_id = OBJECT_ID(N'dbo.fn_growth_experience') AND minor_id = 0 AND name = N'MS_Description')
    EXEC sys.sp_addextendedproperty @name=N'MS_Description', @value=N'按租户产品保存与可消费积分独立的个人成长值', @level0type=N'SCHEMA', @level0name=N'dbo', @level1type=N'TABLE', @level1name=N'fn_growth_experience';
IF NOT EXISTS (SELECT 1 FROM sys.extended_properties WHERE major_id = OBJECT_ID(N'dbo.fn_growth_experience') AND minor_id = COLUMNPROPERTY(OBJECT_ID(N'dbo.fn_growth_experience'), N'Id', 'ColumnId') AND name = N'MS_Description')
    EXEC sys.sp_addextendedproperty @name=N'MS_Description', @value=N'应用生成的逻辑主键', @level0type=N'SCHEMA', @level0name=N'dbo', @level1type=N'TABLE', @level1name=N'fn_growth_experience', @level2type=N'COLUMN', @level2name=N'Id';
IF NOT EXISTS (SELECT 1 FROM sys.extended_properties WHERE major_id = OBJECT_ID(N'dbo.fn_growth_experience') AND minor_id = COLUMNPROPERTY(OBJECT_ID(N'dbo.fn_growth_experience'), N'TenantId', 'ColumnId') AND name = N'MS_Description')
    EXEC sys.sp_addextendedproperty @name=N'MS_Description', @value=N'所属租户标识', @level0type=N'SCHEMA', @level0name=N'dbo', @level1type=N'TABLE', @level1name=N'fn_growth_experience', @level2type=N'COLUMN', @level2name=N'TenantId';
IF NOT EXISTS (SELECT 1 FROM sys.extended_properties WHERE major_id = OBJECT_ID(N'dbo.fn_growth_experience') AND minor_id = COLUMNPROPERTY(OBJECT_ID(N'dbo.fn_growth_experience'), N'ProductCode', 'ColumnId') AND name = N'MS_Description')
    EXEC sys.sp_addextendedproperty @name=N'MS_Description', @value=N'可信产品稳定编码', @level0type=N'SCHEMA', @level0name=N'dbo', @level1type=N'TABLE', @level1name=N'fn_growth_experience', @level2type=N'COLUMN', @level2name=N'ProductCode';
IF NOT EXISTS (SELECT 1 FROM sys.extended_properties WHERE major_id = OBJECT_ID(N'dbo.fn_growth_experience') AND minor_id = COLUMNPROPERTY(OBJECT_ID(N'dbo.fn_growth_experience'), N'UserId', 'ColumnId') AND name = N'MS_Description')
    EXEC sys.sp_addextendedproperty @name=N'MS_Description', @value=N'产品内本人标识', @level0type=N'SCHEMA', @level0name=N'dbo', @level1type=N'TABLE', @level1name=N'fn_growth_experience', @level2type=N'COLUMN', @level2name=N'UserId';
IF NOT EXISTS (SELECT 1 FROM sys.extended_properties WHERE major_id = OBJECT_ID(N'dbo.fn_growth_experience') AND minor_id = COLUMNPROPERTY(OBJECT_ID(N'dbo.fn_growth_experience'), N'Experience', 'ColumnId') AND name = N'MS_Description')
    EXEC sys.sp_addextendedproperty @name=N'MS_Description', @value=N'已累计成长值', @level0type=N'SCHEMA', @level0name=N'dbo', @level1type=N'TABLE', @level1name=N'fn_growth_experience', @level2type=N'COLUMN', @level2name=N'Experience';
IF NOT EXISTS (SELECT 1 FROM sys.extended_properties WHERE major_id = OBJECT_ID(N'dbo.fn_growth_experience') AND minor_id = COLUMNPROPERTY(OBJECT_ID(N'dbo.fn_growth_experience'), N'Version', 'ColumnId') AND name = N'MS_Description')
    EXEC sys.sp_addextendedproperty @name=N'MS_Description', @value=N'签到与复核事务写入版本', @level0type=N'SCHEMA', @level0name=N'dbo', @level1type=N'TABLE', @level1name=N'fn_growth_experience', @level2type=N'COLUMN', @level2name=N'Version';
IF OBJECT_ID(N'dbo.fn_growth_contribution', N'U') IS NULL
BEGIN
CREATE TABLE fn_growth_contribution (
    Id uniqueidentifier NOT NULL,
    TenantId uniqueidentifier NOT NULL,
    ProductCode nvarchar(48) NOT NULL,
    UserId uniqueidentifier NOT NULL,
    ProgramId uniqueidentifier NOT NULL,
    SourceId uniqueidentifier NOT NULL,
    Kind nvarchar(24) NOT NULL,
    AuthorId uniqueidentifier NOT NULL,
    ReviewerId uniqueidentifier NULL,
    AdmissionVersion int NOT NULL,
    ActivityDate int NOT NULL,
    Amount int NOT NULL,
    Status nvarchar(24) NOT NULL,
    GrantId uniqueidentifier NULL,
    CreatedAtUtc datetimeoffset(6) NOT NULL,
    ReviewedAtUtc datetimeoffset(6) NULL,
    CONSTRAINT PK_fn_growth_contribution PRIMARY KEY CLUSTERED (Id),
    CONSTRAINT UX_fn_growth_contribution_TenantId_ProductCode_SourceId UNIQUE (TenantId, ProductCode, SourceId),
    CONSTRAINT CK_fn_growth_contribution_Amount CHECK (Amount IN (20, 30, 100))
);
END;
IF NOT EXISTS (SELECT 1 FROM sys.extended_properties WHERE major_id = OBJECT_ID(N'dbo.fn_growth_contribution') AND minor_id = 0 AND name = N'MS_Description')
    EXEC sys.sp_addextendedproperty @name=N'MS_Description', @value=N'产品运营独立复核的贡献原件与积分回执', @level0type=N'SCHEMA', @level0name=N'dbo', @level1type=N'TABLE', @level1name=N'fn_growth_contribution';
IF NOT EXISTS (SELECT 1 FROM sys.extended_properties WHERE major_id = OBJECT_ID(N'dbo.fn_growth_contribution') AND minor_id = COLUMNPROPERTY(OBJECT_ID(N'dbo.fn_growth_contribution'), N'Id', 'ColumnId') AND name = N'MS_Description')
    EXEC sys.sp_addextendedproperty @name=N'MS_Description', @value=N'应用生成的逻辑主键', @level0type=N'SCHEMA', @level0name=N'dbo', @level1type=N'TABLE', @level1name=N'fn_growth_contribution', @level2type=N'COLUMN', @level2name=N'Id';
IF NOT EXISTS (SELECT 1 FROM sys.extended_properties WHERE major_id = OBJECT_ID(N'dbo.fn_growth_contribution') AND minor_id = COLUMNPROPERTY(OBJECT_ID(N'dbo.fn_growth_contribution'), N'TenantId', 'ColumnId') AND name = N'MS_Description')
    EXEC sys.sp_addextendedproperty @name=N'MS_Description', @value=N'所属租户标识', @level0type=N'SCHEMA', @level0name=N'dbo', @level1type=N'TABLE', @level1name=N'fn_growth_contribution', @level2type=N'COLUMN', @level2name=N'TenantId';
IF NOT EXISTS (SELECT 1 FROM sys.extended_properties WHERE major_id = OBJECT_ID(N'dbo.fn_growth_contribution') AND minor_id = COLUMNPROPERTY(OBJECT_ID(N'dbo.fn_growth_contribution'), N'ProductCode', 'ColumnId') AND name = N'MS_Description')
    EXEC sys.sp_addextendedproperty @name=N'MS_Description', @value=N'可信产品稳定编码', @level0type=N'SCHEMA', @level0name=N'dbo', @level1type=N'TABLE', @level1name=N'fn_growth_contribution', @level2type=N'COLUMN', @level2name=N'ProductCode';
IF NOT EXISTS (SELECT 1 FROM sys.extended_properties WHERE major_id = OBJECT_ID(N'dbo.fn_growth_contribution') AND minor_id = COLUMNPROPERTY(OBJECT_ID(N'dbo.fn_growth_contribution'), N'UserId', 'ColumnId') AND name = N'MS_Description')
    EXEC sys.sp_addextendedproperty @name=N'MS_Description', @value=N'产品内本人标识', @level0type=N'SCHEMA', @level0name=N'dbo', @level1type=N'TABLE', @level1name=N'fn_growth_contribution', @level2type=N'COLUMN', @level2name=N'UserId';
IF NOT EXISTS (SELECT 1 FROM sys.extended_properties WHERE major_id = OBJECT_ID(N'dbo.fn_growth_contribution') AND minor_id = COLUMNPROPERTY(OBJECT_ID(N'dbo.fn_growth_contribution'), N'ProgramId', 'ColumnId') AND name = N'MS_Description')
    EXEC sys.sp_addextendedproperty @name=N'MS_Description', @value=N'登记时固定的积分计划', @level0type=N'SCHEMA', @level0name=N'dbo', @level1type=N'TABLE', @level1name=N'fn_growth_contribution', @level2type=N'COLUMN', @level2name=N'ProgramId';
IF NOT EXISTS (SELECT 1 FROM sys.extended_properties WHERE major_id = OBJECT_ID(N'dbo.fn_growth_contribution') AND minor_id = COLUMNPROPERTY(OBJECT_ID(N'dbo.fn_growth_contribution'), N'SourceId', 'ColumnId') AND name = N'MS_Description')
    EXEC sys.sp_addextendedproperty @name=N'MS_Description', @value=N'在产品内去重的贡献原件标识', @level0type=N'SCHEMA', @level0name=N'dbo', @level1type=N'TABLE', @level1name=N'fn_growth_contribution', @level2type=N'COLUMN', @level2name=N'SourceId';
IF NOT EXISTS (SELECT 1 FROM sys.extended_properties WHERE major_id = OBJECT_ID(N'dbo.fn_growth_contribution') AND minor_id = COLUMNPROPERTY(OBJECT_ID(N'dbo.fn_growth_contribution'), N'Kind', 'ColumnId') AND name = N'MS_Description')
    EXEC sys.sp_addextendedproperty @name=N'MS_Description', @value=N'纠错、建议或授权课程的类型码', @level0type=N'SCHEMA', @level0name=N'dbo', @level1type=N'TABLE', @level1name=N'fn_growth_contribution', @level2type=N'COLUMN', @level2name=N'Kind';
IF NOT EXISTS (SELECT 1 FROM sys.extended_properties WHERE major_id = OBJECT_ID(N'dbo.fn_growth_contribution') AND minor_id = COLUMNPROPERTY(OBJECT_ID(N'dbo.fn_growth_contribution'), N'AuthorId', 'ColumnId') AND name = N'MS_Description')
    EXEC sys.sp_addextendedproperty @name=N'MS_Description', @value=N'登记原件的操作人', @level0type=N'SCHEMA', @level0name=N'dbo', @level1type=N'TABLE', @level1name=N'fn_growth_contribution', @level2type=N'COLUMN', @level2name=N'AuthorId';
IF NOT EXISTS (SELECT 1 FROM sys.extended_properties WHERE major_id = OBJECT_ID(N'dbo.fn_growth_contribution') AND minor_id = COLUMNPROPERTY(OBJECT_ID(N'dbo.fn_growth_contribution'), N'ReviewerId', 'ColumnId') AND name = N'MS_Description')
    EXEC sys.sp_addextendedproperty @name=N'MS_Description', @value=N'独立复核操作人', @level0type=N'SCHEMA', @level0name=N'dbo', @level1type=N'TABLE', @level1name=N'fn_growth_contribution', @level2type=N'COLUMN', @level2name=N'ReviewerId';
IF NOT EXISTS (SELECT 1 FROM sys.extended_properties WHERE major_id = OBJECT_ID(N'dbo.fn_growth_contribution') AND minor_id = COLUMNPROPERTY(OBJECT_ID(N'dbo.fn_growth_contribution'), N'AdmissionVersion', 'ColumnId') AND name = N'MS_Description')
    EXEC sys.sp_addextendedproperty @name=N'MS_Description', @value=N'登记时的产品准入版本', @level0type=N'SCHEMA', @level0name=N'dbo', @level1type=N'TABLE', @level1name=N'fn_growth_contribution', @level2type=N'COLUMN', @level2name=N'AdmissionVersion';
IF NOT EXISTS (SELECT 1 FROM sys.extended_properties WHERE major_id = OBJECT_ID(N'dbo.fn_growth_contribution') AND minor_id = COLUMNPROPERTY(OBJECT_ID(N'dbo.fn_growth_contribution'), N'ActivityDate', 'ColumnId') AND name = N'MS_Description')
    EXEC sys.sp_addextendedproperty @name=N'MS_Description', @value=N'登记时的 UTC 日期键', @level0type=N'SCHEMA', @level0name=N'dbo', @level1type=N'TABLE', @level1name=N'fn_growth_contribution', @level2type=N'COLUMN', @level2name=N'ActivityDate';
IF NOT EXISTS (SELECT 1 FROM sys.extended_properties WHERE major_id = OBJECT_ID(N'dbo.fn_growth_contribution') AND minor_id = COLUMNPROPERTY(OBJECT_ID(N'dbo.fn_growth_contribution'), N'Amount', 'ColumnId') AND name = N'MS_Description')
    EXEC sys.sp_addextendedproperty @name=N'MS_Description', @value=N'按照贡献类型冻结的积分金额', @level0type=N'SCHEMA', @level0name=N'dbo', @level1type=N'TABLE', @level1name=N'fn_growth_contribution', @level2type=N'COLUMN', @level2name=N'Amount';
IF NOT EXISTS (SELECT 1 FROM sys.extended_properties WHERE major_id = OBJECT_ID(N'dbo.fn_growth_contribution') AND minor_id = COLUMNPROPERTY(OBJECT_ID(N'dbo.fn_growth_contribution'), N'Status', 'ColumnId') AND name = N'MS_Description')
    EXEC sys.sp_addextendedproperty @name=N'MS_Description', @value=N'独立审核或积分回执状态', @level0type=N'SCHEMA', @level0name=N'dbo', @level1type=N'TABLE', @level1name=N'fn_growth_contribution', @level2type=N'COLUMN', @level2name=N'Status';
IF NOT EXISTS (SELECT 1 FROM sys.extended_properties WHERE major_id = OBJECT_ID(N'dbo.fn_growth_contribution') AND minor_id = COLUMNPROPERTY(OBJECT_ID(N'dbo.fn_growth_contribution'), N'GrantId', 'ColumnId') AND name = N'MS_Description')
    EXEC sys.sp_addextendedproperty @name=N'MS_Description', @value=N'来自积分模块的原单回执标识', @level0type=N'SCHEMA', @level0name=N'dbo', @level1type=N'TABLE', @level1name=N'fn_growth_contribution', @level2type=N'COLUMN', @level2name=N'GrantId';
IF NOT EXISTS (SELECT 1 FROM sys.extended_properties WHERE major_id = OBJECT_ID(N'dbo.fn_growth_contribution') AND minor_id = COLUMNPROPERTY(OBJECT_ID(N'dbo.fn_growth_contribution'), N'CreatedAtUtc', 'ColumnId') AND name = N'MS_Description')
    EXEC sys.sp_addextendedproperty @name=N'MS_Description', @value=N'登记原件时的 UTC 时刻', @level0type=N'SCHEMA', @level0name=N'dbo', @level1type=N'TABLE', @level1name=N'fn_growth_contribution', @level2type=N'COLUMN', @level2name=N'CreatedAtUtc';
IF NOT EXISTS (SELECT 1 FROM sys.extended_properties WHERE major_id = OBJECT_ID(N'dbo.fn_growth_contribution') AND minor_id = COLUMNPROPERTY(OBJECT_ID(N'dbo.fn_growth_contribution'), N'ReviewedAtUtc', 'ColumnId') AND name = N'MS_Description')
    EXEC sys.sp_addextendedproperty @name=N'MS_Description', @value=N'独立复核时的 UTC 时刻', @level0type=N'SCHEMA', @level0name=N'dbo', @level1type=N'TABLE', @level1name=N'fn_growth_contribution', @level2type=N'COLUMN', @level2name=N'ReviewedAtUtc';
