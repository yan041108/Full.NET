-- 406：同一奖励同一次处置只允许提交一次，操作记录与回执更新或原件重投一同提交。
IF OBJECT_ID(N'dbo.fn_growth_recovery', N'U') IS NULL
BEGIN
CREATE TABLE fn_growth_recovery (
    Id uniqueidentifier NOT NULL,
    TenantId uniqueidentifier NOT NULL,
    ProductCode nvarchar(48) NOT NULL,
    ProgramId uniqueidentifier NOT NULL,
    RewardId uniqueidentifier NOT NULL,
    TaskCode nvarchar(24) NOT NULL,
    AttemptNo int NOT NULL,
    ActionCode nvarchar(24) NOT NULL,
    PreviousStatus nvarchar(24) NOT NULL,
    NextStatus nvarchar(24) NOT NULL,
    GrantId uniqueidentifier NULL,
    OperatorId uniqueidentifier NOT NULL,
    CreatedAtUtc datetimeoffset(6) NOT NULL,
    CONSTRAINT PK_fn_growth_recovery PRIMARY KEY CLUSTERED (Id),
    CONSTRAINT UX_fn_growth_recovery_TenantId_RewardId_AttemptNo UNIQUE (TenantId, RewardId, AttemptNo)
);
END;
IF NOT EXISTS (SELECT 1 FROM sys.extended_properties WHERE major_id = OBJECT_ID(N'dbo.fn_growth_recovery') AND minor_id = 0 AND name = N'MS_Description')
    EXEC sys.sp_addextendedproperty @name=N'MS_Description', @value=N'增长奖励核查处置记录', @level0type=N'SCHEMA', @level0name=N'dbo', @level1type=N'TABLE', @level1name=N'fn_growth_recovery';
IF NOT EXISTS (SELECT 1 FROM sys.extended_properties WHERE major_id = OBJECT_ID(N'dbo.fn_growth_recovery') AND minor_id = COLUMNPROPERTY(OBJECT_ID(N'dbo.fn_growth_recovery'), N'Id', 'ColumnId') AND name = N'MS_Description')
    EXEC sys.sp_addextendedproperty @name=N'MS_Description', @value=N'核查操作主键', @level0type=N'SCHEMA', @level0name=N'dbo', @level1type=N'TABLE', @level1name=N'fn_growth_recovery', @level2type=N'COLUMN', @level2name=N'Id';
IF NOT EXISTS (SELECT 1 FROM sys.extended_properties WHERE major_id = OBJECT_ID(N'dbo.fn_growth_recovery') AND minor_id = COLUMNPROPERTY(OBJECT_ID(N'dbo.fn_growth_recovery'), N'TenantId', 'ColumnId') AND name = N'MS_Description')
    EXEC sys.sp_addextendedproperty @name=N'MS_Description', @value=N'运营租户标识', @level0type=N'SCHEMA', @level0name=N'dbo', @level1type=N'TABLE', @level1name=N'fn_growth_recovery', @level2type=N'COLUMN', @level2name=N'TenantId';
IF NOT EXISTS (SELECT 1 FROM sys.extended_properties WHERE major_id = OBJECT_ID(N'dbo.fn_growth_recovery') AND minor_id = COLUMNPROPERTY(OBJECT_ID(N'dbo.fn_growth_recovery'), N'ProductCode', 'ColumnId') AND name = N'MS_Description')
    EXEC sys.sp_addextendedproperty @name=N'MS_Description', @value=N'可信产品编码', @level0type=N'SCHEMA', @level0name=N'dbo', @level1type=N'TABLE', @level1name=N'fn_growth_recovery', @level2type=N'COLUMN', @level2name=N'ProductCode';
IF NOT EXISTS (SELECT 1 FROM sys.extended_properties WHERE major_id = OBJECT_ID(N'dbo.fn_growth_recovery') AND minor_id = COLUMNPROPERTY(OBJECT_ID(N'dbo.fn_growth_recovery'), N'ProgramId', 'ColumnId') AND name = N'MS_Description')
    EXEC sys.sp_addextendedproperty @name=N'MS_Description', @value=N'受理积分计划', @level0type=N'SCHEMA', @level0name=N'dbo', @level1type=N'TABLE', @level1name=N'fn_growth_recovery', @level2type=N'COLUMN', @level2name=N'ProgramId';
IF NOT EXISTS (SELECT 1 FROM sys.extended_properties WHERE major_id = OBJECT_ID(N'dbo.fn_growth_recovery') AND minor_id = COLUMNPROPERTY(OBJECT_ID(N'dbo.fn_growth_recovery'), N'RewardId', 'ColumnId') AND name = N'MS_Description')
    EXEC sys.sp_addextendedproperty @name=N'MS_Description', @value=N'增长奖励原件标识', @level0type=N'SCHEMA', @level0name=N'dbo', @level1type=N'TABLE', @level1name=N'fn_growth_recovery', @level2type=N'COLUMN', @level2name=N'RewardId';
IF NOT EXISTS (SELECT 1 FROM sys.extended_properties WHERE major_id = OBJECT_ID(N'dbo.fn_growth_recovery') AND minor_id = COLUMNPROPERTY(OBJECT_ID(N'dbo.fn_growth_recovery'), N'TaskCode', 'ColumnId') AND name = N'MS_Description')
    EXEC sys.sp_addextendedproperty @name=N'MS_Description', @value=N'原件任务类型', @level0type=N'SCHEMA', @level0name=N'dbo', @level1type=N'TABLE', @level1name=N'fn_growth_recovery', @level2type=N'COLUMN', @level2name=N'TaskCode';
IF NOT EXISTS (SELECT 1 FROM sys.extended_properties WHERE major_id = OBJECT_ID(N'dbo.fn_growth_recovery') AND minor_id = COLUMNPROPERTY(OBJECT_ID(N'dbo.fn_growth_recovery'), N'AttemptNo', 'ColumnId') AND name = N'MS_Description')
    EXEC sys.sp_addextendedproperty @name=N'MS_Description', @value=N'同一奖励递增的处置序号', @level0type=N'SCHEMA', @level0name=N'dbo', @level1type=N'TABLE', @level1name=N'fn_growth_recovery', @level2type=N'COLUMN', @level2name=N'AttemptNo';
IF NOT EXISTS (SELECT 1 FROM sys.extended_properties WHERE major_id = OBJECT_ID(N'dbo.fn_growth_recovery') AND minor_id = COLUMNPROPERTY(OBJECT_ID(N'dbo.fn_growth_recovery'), N'ActionCode', 'ColumnId') AND name = N'MS_Description')
    EXEC sys.sp_addextendedproperty @name=N'MS_Description', @value=N'重投原件或同步回执', @level0type=N'SCHEMA', @level0name=N'dbo', @level1type=N'TABLE', @level1name=N'fn_growth_recovery', @level2type=N'COLUMN', @level2name=N'ActionCode';
IF NOT EXISTS (SELECT 1 FROM sys.extended_properties WHERE major_id = OBJECT_ID(N'dbo.fn_growth_recovery') AND minor_id = COLUMNPROPERTY(OBJECT_ID(N'dbo.fn_growth_recovery'), N'PreviousStatus', 'ColumnId') AND name = N'MS_Description')
    EXEC sys.sp_addextendedproperty @name=N'MS_Description', @value=N'处置前的增长状态', @level0type=N'SCHEMA', @level0name=N'dbo', @level1type=N'TABLE', @level1name=N'fn_growth_recovery', @level2type=N'COLUMN', @level2name=N'PreviousStatus';
IF NOT EXISTS (SELECT 1 FROM sys.extended_properties WHERE major_id = OBJECT_ID(N'dbo.fn_growth_recovery') AND minor_id = COLUMNPROPERTY(OBJECT_ID(N'dbo.fn_growth_recovery'), N'NextStatus', 'ColumnId') AND name = N'MS_Description')
    EXEC sys.sp_addextendedproperty @name=N'MS_Description', @value=N'处置后的增长状态', @level0type=N'SCHEMA', @level0name=N'dbo', @level1type=N'TABLE', @level1name=N'fn_growth_recovery', @level2type=N'COLUMN', @level2name=N'NextStatus';
IF NOT EXISTS (SELECT 1 FROM sys.extended_properties WHERE major_id = OBJECT_ID(N'dbo.fn_growth_recovery') AND minor_id = COLUMNPROPERTY(OBJECT_ID(N'dbo.fn_growth_recovery'), N'GrantId', 'ColumnId') AND name = N'MS_Description')
    EXEC sys.sp_addextendedproperty @name=N'MS_Description', @value=N'同步的积分申请凭证', @level0type=N'SCHEMA', @level0name=N'dbo', @level1type=N'TABLE', @level1name=N'fn_growth_recovery', @level2type=N'COLUMN', @level2name=N'GrantId';
IF NOT EXISTS (SELECT 1 FROM sys.extended_properties WHERE major_id = OBJECT_ID(N'dbo.fn_growth_recovery') AND minor_id = COLUMNPROPERTY(OBJECT_ID(N'dbo.fn_growth_recovery'), N'OperatorId', 'ColumnId') AND name = N'MS_Description')
    EXEC sys.sp_addextendedproperty @name=N'MS_Description', @value=N'核查操作人', @level0type=N'SCHEMA', @level0name=N'dbo', @level1type=N'TABLE', @level1name=N'fn_growth_recovery', @level2type=N'COLUMN', @level2name=N'OperatorId';
IF NOT EXISTS (SELECT 1 FROM sys.extended_properties WHERE major_id = OBJECT_ID(N'dbo.fn_growth_recovery') AND minor_id = COLUMNPROPERTY(OBJECT_ID(N'dbo.fn_growth_recovery'), N'CreatedAtUtc', 'ColumnId') AND name = N'MS_Description')
    EXEC sys.sp_addextendedproperty @name=N'MS_Description', @value=N'处置时间（UTC）', @level0type=N'SCHEMA', @level0name=N'dbo', @level1type=N'TABLE', @level1name=N'fn_growth_recovery', @level2type=N'COLUMN', @level2name=N'CreatedAtUtc';
