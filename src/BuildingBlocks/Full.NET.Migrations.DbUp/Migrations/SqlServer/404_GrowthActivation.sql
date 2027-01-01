-- 404：首次激活资格按产品和参与者核销，换计划、换账号或重放事实不重置。
IF OBJECT_ID(N'dbo.fn_growth_activation', N'U') IS NULL
BEGIN
CREATE TABLE fn_growth_activation (
    Id uniqueidentifier NOT NULL,
    TenantId uniqueidentifier NOT NULL,
    ProductCode nvarchar(48) NOT NULL,
    ProgramId uniqueidentifier NOT NULL,
    UserId uniqueidentifier NOT NULL,
    ParticipantId uniqueidentifier NOT NULL,
    SourceId uniqueidentifier NOT NULL,
    AdmissionVersion int NOT NULL,
    RuleVersion int NOT NULL,
    TimeZoneId nvarchar(96) NOT NULL,
    ActivityDate int NOT NULL,
    Amount int NOT NULL,
    Status nvarchar(24) NOT NULL,
    GrantId uniqueidentifier NULL,
    OccurredAtUtc datetimeoffset(6) NOT NULL,
    CreatedAtUtc datetimeoffset(6) NOT NULL,
    CONSTRAINT PK_fn_growth_activation PRIMARY KEY CLUSTERED (Id),
    CONSTRAINT UX_fn_growth_activation_TenantId_ProductCode_ParticipantId UNIQUE (TenantId, ProductCode, ParticipantId),
    CONSTRAINT UX_fn_growth_activation_TenantId_ProductCode_SourceId UNIQUE (TenantId, ProductCode, SourceId),
    CONSTRAINT UX_fn_growth_activation_TenantId_ProductCode_UserId UNIQUE (TenantId, ProductCode, UserId)
);
END;
IF NOT EXISTS (SELECT 1 FROM sys.extended_properties WHERE major_id = OBJECT_ID(N'dbo.fn_growth_activation') AND minor_id = 0 AND name = N'MS_Description')
    EXEC sys.sp_addextendedproperty @name=N'MS_Description', @value=N'产品首次激活奖励凭证', @level0type=N'SCHEMA', @level0name=N'dbo', @level1type=N'TABLE', @level1name=N'fn_growth_activation';
IF NOT EXISTS (SELECT 1 FROM sys.extended_properties WHERE major_id = OBJECT_ID(N'dbo.fn_growth_activation') AND minor_id = COLUMNPROPERTY(OBJECT_ID(N'dbo.fn_growth_activation'), N'Id', 'ColumnId') AND name = N'MS_Description')
    EXEC sys.sp_addextendedproperty @name=N'MS_Description', @value=N'应用生成的首次奖励主键', @level0type=N'SCHEMA', @level0name=N'dbo', @level1type=N'TABLE', @level1name=N'fn_growth_activation', @level2type=N'COLUMN', @level2name=N'Id';
IF NOT EXISTS (SELECT 1 FROM sys.extended_properties WHERE major_id = OBJECT_ID(N'dbo.fn_growth_activation') AND minor_id = COLUMNPROPERTY(OBJECT_ID(N'dbo.fn_growth_activation'), N'TenantId', 'ColumnId') AND name = N'MS_Description')
    EXEC sys.sp_addextendedproperty @name=N'MS_Description', @value=N'运营租户标识', @level0type=N'SCHEMA', @level0name=N'dbo', @level1type=N'TABLE', @level1name=N'fn_growth_activation', @level2type=N'COLUMN', @level2name=N'TenantId';
IF NOT EXISTS (SELECT 1 FROM sys.extended_properties WHERE major_id = OBJECT_ID(N'dbo.fn_growth_activation') AND minor_id = COLUMNPROPERTY(OBJECT_ID(N'dbo.fn_growth_activation'), N'ProductCode', 'ColumnId') AND name = N'MS_Description')
    EXEC sys.sp_addextendedproperty @name=N'MS_Description', @value=N'可信产品稳定编码', @level0type=N'SCHEMA', @level0name=N'dbo', @level1type=N'TABLE', @level1name=N'fn_growth_activation', @level2type=N'COLUMN', @level2name=N'ProductCode';
IF NOT EXISTS (SELECT 1 FROM sys.extended_properties WHERE major_id = OBJECT_ID(N'dbo.fn_growth_activation') AND minor_id = COLUMNPROPERTY(OBJECT_ID(N'dbo.fn_growth_activation'), N'ProgramId', 'ColumnId') AND name = N'MS_Description')
    EXEC sys.sp_addextendedproperty @name=N'MS_Description', @value=N'受理时积分计划标识', @level0type=N'SCHEMA', @level0name=N'dbo', @level1type=N'TABLE', @level1name=N'fn_growth_activation', @level2type=N'COLUMN', @level2name=N'ProgramId';
IF NOT EXISTS (SELECT 1 FROM sys.extended_properties WHERE major_id = OBJECT_ID(N'dbo.fn_growth_activation') AND minor_id = COLUMNPROPERTY(OBJECT_ID(N'dbo.fn_growth_activation'), N'UserId', 'ColumnId') AND name = N'MS_Description')
    EXEC sys.sp_addextendedproperty @name=N'MS_Description', @value=N'任务受益人标识', @level0type=N'SCHEMA', @level0name=N'dbo', @level1type=N'TABLE', @level1name=N'fn_growth_activation', @level2type=N'COLUMN', @level2name=N'UserId';
IF NOT EXISTS (SELECT 1 FROM sys.extended_properties WHERE major_id = OBJECT_ID(N'dbo.fn_growth_activation') AND minor_id = COLUMNPROPERTY(OBJECT_ID(N'dbo.fn_growth_activation'), N'ParticipantId', 'ColumnId') AND name = N'MS_Description')
    EXEC sys.sp_addextendedproperty @name=N'MS_Description', @value=N'产品稳定参与者标识', @level0type=N'SCHEMA', @level0name=N'dbo', @level1type=N'TABLE', @level1name=N'fn_growth_activation', @level2type=N'COLUMN', @level2name=N'ParticipantId';
IF NOT EXISTS (SELECT 1 FROM sys.extended_properties WHERE major_id = OBJECT_ID(N'dbo.fn_growth_activation') AND minor_id = COLUMNPROPERTY(OBJECT_ID(N'dbo.fn_growth_activation'), N'SourceId', 'ColumnId') AND name = N'MS_Description')
    EXEC sys.sp_addextendedproperty @name=N'MS_Description', @value=N'产品首次激活事实标识', @level0type=N'SCHEMA', @level0name=N'dbo', @level1type=N'TABLE', @level1name=N'fn_growth_activation', @level2type=N'COLUMN', @level2name=N'SourceId';
IF NOT EXISTS (SELECT 1 FROM sys.extended_properties WHERE major_id = OBJECT_ID(N'dbo.fn_growth_activation') AND minor_id = COLUMNPROPERTY(OBJECT_ID(N'dbo.fn_growth_activation'), N'AdmissionVersion', 'ColumnId') AND name = N'MS_Description')
    EXEC sys.sp_addextendedproperty @name=N'MS_Description', @value=N'受理时产品授权版本', @level0type=N'SCHEMA', @level0name=N'dbo', @level1type=N'TABLE', @level1name=N'fn_growth_activation', @level2type=N'COLUMN', @level2name=N'AdmissionVersion';
IF NOT EXISTS (SELECT 1 FROM sys.extended_properties WHERE major_id = OBJECT_ID(N'dbo.fn_growth_activation') AND minor_id = COLUMNPROPERTY(OBJECT_ID(N'dbo.fn_growth_activation'), N'RuleVersion', 'ColumnId') AND name = N'MS_Description')
    EXEC sys.sp_addextendedproperty @name=N'MS_Description', @value=N'发生时的任务规则版本', @level0type=N'SCHEMA', @level0name=N'dbo', @level1type=N'TABLE', @level1name=N'fn_growth_activation', @level2type=N'COLUMN', @level2name=N'RuleVersion';
IF NOT EXISTS (SELECT 1 FROM sys.extended_properties WHERE major_id = OBJECT_ID(N'dbo.fn_growth_activation') AND minor_id = COLUMNPROPERTY(OBJECT_ID(N'dbo.fn_growth_activation'), N'TimeZoneId', 'ColumnId') AND name = N'MS_Description')
    EXEC sys.sp_addextendedproperty @name=N'MS_Description', @value=N'固定活动时区', @level0type=N'SCHEMA', @level0name=N'dbo', @level1type=N'TABLE', @level1name=N'fn_growth_activation', @level2type=N'COLUMN', @level2name=N'TimeZoneId';
IF NOT EXISTS (SELECT 1 FROM sys.extended_properties WHERE major_id = OBJECT_ID(N'dbo.fn_growth_activation') AND minor_id = COLUMNPROPERTY(OBJECT_ID(N'dbo.fn_growth_activation'), N'ActivityDate', 'ColumnId') AND name = N'MS_Description')
    EXEC sys.sp_addextendedproperty @name=N'MS_Description', @value=N'活动日年月日八位整数', @level0type=N'SCHEMA', @level0name=N'dbo', @level1type=N'TABLE', @level1name=N'fn_growth_activation', @level2type=N'COLUMN', @level2name=N'ActivityDate';
IF NOT EXISTS (SELECT 1 FROM sys.extended_properties WHERE major_id = OBJECT_ID(N'dbo.fn_growth_activation') AND minor_id = COLUMNPROPERTY(OBJECT_ID(N'dbo.fn_growth_activation'), N'Amount', 'ColumnId') AND name = N'MS_Description')
    EXEC sys.sp_addextendedproperty @name=N'MS_Description', @value=N'任务核定积分', @level0type=N'SCHEMA', @level0name=N'dbo', @level1type=N'TABLE', @level1name=N'fn_growth_activation', @level2type=N'COLUMN', @level2name=N'Amount';
IF NOT EXISTS (SELECT 1 FROM sys.extended_properties WHERE major_id = OBJECT_ID(N'dbo.fn_growth_activation') AND minor_id = COLUMNPROPERTY(OBJECT_ID(N'dbo.fn_growth_activation'), N'Status', 'ColumnId') AND name = N'MS_Description')
    EXEC sys.sp_addextendedproperty @name=N'MS_Description', @value=N'奖励申请处理状态', @level0type=N'SCHEMA', @level0name=N'dbo', @level1type=N'TABLE', @level1name=N'fn_growth_activation', @level2type=N'COLUMN', @level2name=N'Status';
IF NOT EXISTS (SELECT 1 FROM sys.extended_properties WHERE major_id = OBJECT_ID(N'dbo.fn_growth_activation') AND minor_id = COLUMNPROPERTY(OBJECT_ID(N'dbo.fn_growth_activation'), N'GrantId', 'ColumnId') AND name = N'MS_Description')
    EXEC sys.sp_addextendedproperty @name=N'MS_Description', @value=N'积分申请凭证标识', @level0type=N'SCHEMA', @level0name=N'dbo', @level1type=N'TABLE', @level1name=N'fn_growth_activation', @level2type=N'COLUMN', @level2name=N'GrantId';
IF NOT EXISTS (SELECT 1 FROM sys.extended_properties WHERE major_id = OBJECT_ID(N'dbo.fn_growth_activation') AND minor_id = COLUMNPROPERTY(OBJECT_ID(N'dbo.fn_growth_activation'), N'OccurredAtUtc', 'ColumnId') AND name = N'MS_Description')
    EXEC sys.sp_addextendedproperty @name=N'MS_Description', @value=N'原始事实发生时间（UTC）', @level0type=N'SCHEMA', @level0name=N'dbo', @level1type=N'TABLE', @level1name=N'fn_growth_activation', @level2type=N'COLUMN', @level2name=N'OccurredAtUtc';
IF NOT EXISTS (SELECT 1 FROM sys.extended_properties WHERE major_id = OBJECT_ID(N'dbo.fn_growth_activation') AND minor_id = COLUMNPROPERTY(OBJECT_ID(N'dbo.fn_growth_activation'), N'CreatedAtUtc', 'ColumnId') AND name = N'MS_Description')
    EXEC sys.sp_addextendedproperty @name=N'MS_Description', @value=N'受理时间（UTC）', @level0type=N'SCHEMA', @level0name=N'dbo', @level1type=N'TABLE', @level1name=N'fn_growth_activation', @level2type=N'COLUMN', @level2name=N'CreatedAtUtc';
