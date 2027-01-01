-- 409：同一租户产品内，按账号和参与者双向核验首次资格，原单与原钱包保持不变。
IF OBJECT_ID(N'dbo.fn_growth_identity', N'U') IS NULL
BEGIN
CREATE TABLE fn_growth_identity (
    Id uniqueidentifier NOT NULL,
    TenantId uniqueidentifier NOT NULL,
    ProductCode nvarchar(48) NOT NULL,
    UserId uniqueidentifier NOT NULL,
    ParticipantId uniqueidentifier NOT NULL,
    SurvivorId uniqueidentifier NULL,
    CreatedAtUtc datetimeoffset(6) NOT NULL,
    MergedAtUtc datetimeoffset(6) NULL,
    CONSTRAINT PK_fn_growth_identity PRIMARY KEY CLUSTERED (Id),
    CONSTRAINT UX_fn_growth_identity_TenantId_ProductCode_ParticipantId UNIQUE (TenantId, ProductCode, ParticipantId),
    CONSTRAINT UX_fn_growth_identity_TenantId_ProductCode_UserId UNIQUE (TenantId, ProductCode, UserId)
);
END;
IF NOT EXISTS (SELECT 1 FROM sys.extended_properties WHERE major_id = OBJECT_ID(N'dbo.fn_growth_identity') AND minor_id = 0 AND name = N'MS_Description')
    EXEC sys.sp_addextendedproperty @name=N'MS_Description', @value=N'首次激活奖励的账号与参与者资格归并记录', @level0type=N'SCHEMA', @level0name=N'dbo', @level1type=N'TABLE', @level1name=N'fn_growth_identity';
IF NOT EXISTS (SELECT 1 FROM sys.extended_properties WHERE major_id = OBJECT_ID(N'dbo.fn_growth_identity') AND minor_id = COLUMNPROPERTY(OBJECT_ID(N'dbo.fn_growth_identity'), N'Id', 'ColumnId') AND name = N'MS_Description')
    EXEC sys.sp_addextendedproperty @name=N'MS_Description', @value=N'应用生成的资格记录标识', @level0type=N'SCHEMA', @level0name=N'dbo', @level1type=N'TABLE', @level1name=N'fn_growth_identity', @level2type=N'COLUMN', @level2name=N'Id';
IF NOT EXISTS (SELECT 1 FROM sys.extended_properties WHERE major_id = OBJECT_ID(N'dbo.fn_growth_identity') AND minor_id = COLUMNPROPERTY(OBJECT_ID(N'dbo.fn_growth_identity'), N'TenantId', 'ColumnId') AND name = N'MS_Description')
    EXEC sys.sp_addextendedproperty @name=N'MS_Description', @value=N'运营租户标识', @level0type=N'SCHEMA', @level0name=N'dbo', @level1type=N'TABLE', @level1name=N'fn_growth_identity', @level2type=N'COLUMN', @level2name=N'TenantId';
IF NOT EXISTS (SELECT 1 FROM sys.extended_properties WHERE major_id = OBJECT_ID(N'dbo.fn_growth_identity') AND minor_id = COLUMNPROPERTY(OBJECT_ID(N'dbo.fn_growth_identity'), N'ProductCode', 'ColumnId') AND name = N'MS_Description')
    EXEC sys.sp_addextendedproperty @name=N'MS_Description', @value=N'可信产品稳定编码', @level0type=N'SCHEMA', @level0name=N'dbo', @level1type=N'TABLE', @level1name=N'fn_growth_identity', @level2type=N'COLUMN', @level2name=N'ProductCode';
IF NOT EXISTS (SELECT 1 FROM sys.extended_properties WHERE major_id = OBJECT_ID(N'dbo.fn_growth_identity') AND minor_id = COLUMNPROPERTY(OBJECT_ID(N'dbo.fn_growth_identity'), N'UserId', 'ColumnId') AND name = N'MS_Description')
    EXEC sys.sp_addextendedproperty @name=N'MS_Description', @value=N'经核实的账号标识', @level0type=N'SCHEMA', @level0name=N'dbo', @level1type=N'TABLE', @level1name=N'fn_growth_identity', @level2type=N'COLUMN', @level2name=N'UserId';
IF NOT EXISTS (SELECT 1 FROM sys.extended_properties WHERE major_id = OBJECT_ID(N'dbo.fn_growth_identity') AND minor_id = COLUMNPROPERTY(OBJECT_ID(N'dbo.fn_growth_identity'), N'ParticipantId', 'ColumnId') AND name = N'MS_Description')
    EXEC sys.sp_addextendedproperty @name=N'MS_Description', @value=N'该账号原有的参与者标识', @level0type=N'SCHEMA', @level0name=N'dbo', @level1type=N'TABLE', @level1name=N'fn_growth_identity', @level2type=N'COLUMN', @level2name=N'ParticipantId';
IF NOT EXISTS (SELECT 1 FROM sys.extended_properties WHERE major_id = OBJECT_ID(N'dbo.fn_growth_identity') AND minor_id = COLUMNPROPERTY(OBJECT_ID(N'dbo.fn_growth_identity'), N'SurvivorId', 'ColumnId') AND name = N'MS_Description')
    EXEC sys.sp_addextendedproperty @name=N'MS_Description', @value=N'归并后保留的参与者标识，未归并时为空', @level0type=N'SCHEMA', @level0name=N'dbo', @level1type=N'TABLE', @level1name=N'fn_growth_identity', @level2type=N'COLUMN', @level2name=N'SurvivorId';
IF NOT EXISTS (SELECT 1 FROM sys.extended_properties WHERE major_id = OBJECT_ID(N'dbo.fn_growth_identity') AND minor_id = COLUMNPROPERTY(OBJECT_ID(N'dbo.fn_growth_identity'), N'CreatedAtUtc', 'ColumnId') AND name = N'MS_Description')
    EXEC sys.sp_addextendedproperty @name=N'MS_Description', @value=N'资格记录建立时间（UTC）', @level0type=N'SCHEMA', @level0name=N'dbo', @level1type=N'TABLE', @level1name=N'fn_growth_identity', @level2type=N'COLUMN', @level2name=N'CreatedAtUtc';
IF NOT EXISTS (SELECT 1 FROM sys.extended_properties WHERE major_id = OBJECT_ID(N'dbo.fn_growth_identity') AND minor_id = COLUMNPROPERTY(OBJECT_ID(N'dbo.fn_growth_identity'), N'MergedAtUtc', 'ColumnId') AND name = N'MS_Description')
    EXEC sys.sp_addextendedproperty @name=N'MS_Description', @value=N'首次确认归并时间（UTC）', @level0type=N'SCHEMA', @level0name=N'dbo', @level1type=N'TABLE', @level1name=N'fn_growth_identity', @level2type=N'COLUMN', @level2name=N'MergedAtUtc';
IF NOT EXISTS (SELECT 1 FROM sys.indexes WHERE object_id = OBJECT_ID(N'dbo.fn_growth_identity') AND name = N'IX_fn_growth_identity_TenantId_ProductCode_SurvivorId')
    CREATE INDEX IX_fn_growth_identity_TenantId_ProductCode_SurvivorId ON fn_growth_identity (TenantId, ProductCode, SurvivorId);
