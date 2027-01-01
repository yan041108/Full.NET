-- 402：同一来源只受理一次，同一产品的当日同类任务只奖励一次。
IF OBJECT_ID(N'dbo.fn_growth_task', N'U') IS NULL
BEGIN
CREATE TABLE fn_growth_task (
    Id uniqueidentifier NOT NULL,
    TenantId uniqueidentifier NOT NULL,
    ProductCode nvarchar(48) NOT NULL,
    ProgramId uniqueidentifier NOT NULL,
    UserId uniqueidentifier NOT NULL,
    Kind nvarchar(24) NOT NULL,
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
    CONSTRAINT PK_fn_growth_task PRIMARY KEY CLUSTERED (Id),
    CONSTRAINT UX_fn_growth_task_TenantId_ProductCode_UserId_Kind_ActivityDate UNIQUE (TenantId, ProductCode, UserId, Kind, ActivityDate),
    CONSTRAINT UX_fn_growth_task_TenantId_Kind_SourceId UNIQUE (TenantId, Kind, SourceId)
);
END;
IF NOT EXISTS (SELECT 1 FROM sys.extended_properties WHERE major_id = OBJECT_ID(N'dbo.fn_growth_task') AND minor_id = 0 AND name = N'MS_Description')
    EXEC sys.sp_addextendedproperty @name=N'MS_Description', @value=N'每日任务事实与奖励申请凭证', @level0type=N'SCHEMA', @level0name=N'dbo', @level1type=N'TABLE', @level1name=N'fn_growth_task';
IF NOT EXISTS (SELECT 1 FROM sys.extended_properties WHERE major_id = OBJECT_ID(N'dbo.fn_growth_task') AND minor_id = COLUMNPROPERTY(OBJECT_ID(N'dbo.fn_growth_task'), N'Id', 'ColumnId') AND name = N'MS_Description')
    EXEC sys.sp_addextendedproperty @name=N'MS_Description', @value=N'应用生成的任务主键', @level0type=N'SCHEMA', @level0name=N'dbo', @level1type=N'TABLE', @level1name=N'fn_growth_task', @level2type=N'COLUMN', @level2name=N'Id';
IF NOT EXISTS (SELECT 1 FROM sys.extended_properties WHERE major_id = OBJECT_ID(N'dbo.fn_growth_task') AND minor_id = COLUMNPROPERTY(OBJECT_ID(N'dbo.fn_growth_task'), N'TenantId', 'ColumnId') AND name = N'MS_Description')
    EXEC sys.sp_addextendedproperty @name=N'MS_Description', @value=N'运营租户标识', @level0type=N'SCHEMA', @level0name=N'dbo', @level1type=N'TABLE', @level1name=N'fn_growth_task', @level2type=N'COLUMN', @level2name=N'TenantId';
IF NOT EXISTS (SELECT 1 FROM sys.extended_properties WHERE major_id = OBJECT_ID(N'dbo.fn_growth_task') AND minor_id = COLUMNPROPERTY(OBJECT_ID(N'dbo.fn_growth_task'), N'ProductCode', 'ColumnId') AND name = N'MS_Description')
    EXEC sys.sp_addextendedproperty @name=N'MS_Description', @value=N'可信产品稳定编码', @level0type=N'SCHEMA', @level0name=N'dbo', @level1type=N'TABLE', @level1name=N'fn_growth_task', @level2type=N'COLUMN', @level2name=N'ProductCode';
IF NOT EXISTS (SELECT 1 FROM sys.extended_properties WHERE major_id = OBJECT_ID(N'dbo.fn_growth_task') AND minor_id = COLUMNPROPERTY(OBJECT_ID(N'dbo.fn_growth_task'), N'ProgramId', 'ColumnId') AND name = N'MS_Description')
    EXEC sys.sp_addextendedproperty @name=N'MS_Description', @value=N'受理时积分计划标识', @level0type=N'SCHEMA', @level0name=N'dbo', @level1type=N'TABLE', @level1name=N'fn_growth_task', @level2type=N'COLUMN', @level2name=N'ProgramId';
IF NOT EXISTS (SELECT 1 FROM sys.extended_properties WHERE major_id = OBJECT_ID(N'dbo.fn_growth_task') AND minor_id = COLUMNPROPERTY(OBJECT_ID(N'dbo.fn_growth_task'), N'UserId', 'ColumnId') AND name = N'MS_Description')
    EXEC sys.sp_addextendedproperty @name=N'MS_Description', @value=N'任务受益人标识', @level0type=N'SCHEMA', @level0name=N'dbo', @level1type=N'TABLE', @level1name=N'fn_growth_task', @level2type=N'COLUMN', @level2name=N'UserId';
IF NOT EXISTS (SELECT 1 FROM sys.extended_properties WHERE major_id = OBJECT_ID(N'dbo.fn_growth_task') AND minor_id = COLUMNPROPERTY(OBJECT_ID(N'dbo.fn_growth_task'), N'Kind', 'ColumnId') AND name = N'MS_Description')
    EXEC sys.sp_addextendedproperty @name=N'MS_Description', @value=N'每日任务类型', @level0type=N'SCHEMA', @level0name=N'dbo', @level1type=N'TABLE', @level1name=N'fn_growth_task', @level2type=N'COLUMN', @level2name=N'Kind';
IF NOT EXISTS (SELECT 1 FROM sys.extended_properties WHERE major_id = OBJECT_ID(N'dbo.fn_growth_task') AND minor_id = COLUMNPROPERTY(OBJECT_ID(N'dbo.fn_growth_task'), N'SourceId', 'ColumnId') AND name = N'MS_Description')
    EXEC sys.sp_addextendedproperty @name=N'MS_Description', @value=N'交互登录或工作流实例标识', @level0type=N'SCHEMA', @level0name=N'dbo', @level1type=N'TABLE', @level1name=N'fn_growth_task', @level2type=N'COLUMN', @level2name=N'SourceId';
IF NOT EXISTS (SELECT 1 FROM sys.extended_properties WHERE major_id = OBJECT_ID(N'dbo.fn_growth_task') AND minor_id = COLUMNPROPERTY(OBJECT_ID(N'dbo.fn_growth_task'), N'AdmissionVersion', 'ColumnId') AND name = N'MS_Description')
    EXEC sys.sp_addextendedproperty @name=N'MS_Description', @value=N'受理时产品授权版本', @level0type=N'SCHEMA', @level0name=N'dbo', @level1type=N'TABLE', @level1name=N'fn_growth_task', @level2type=N'COLUMN', @level2name=N'AdmissionVersion';
IF NOT EXISTS (SELECT 1 FROM sys.extended_properties WHERE major_id = OBJECT_ID(N'dbo.fn_growth_task') AND minor_id = COLUMNPROPERTY(OBJECT_ID(N'dbo.fn_growth_task'), N'RuleVersion', 'ColumnId') AND name = N'MS_Description')
    EXEC sys.sp_addextendedproperty @name=N'MS_Description', @value=N'发生时的任务规则版本', @level0type=N'SCHEMA', @level0name=N'dbo', @level1type=N'TABLE', @level1name=N'fn_growth_task', @level2type=N'COLUMN', @level2name=N'RuleVersion';
IF NOT EXISTS (SELECT 1 FROM sys.extended_properties WHERE major_id = OBJECT_ID(N'dbo.fn_growth_task') AND minor_id = COLUMNPROPERTY(OBJECT_ID(N'dbo.fn_growth_task'), N'TimeZoneId', 'ColumnId') AND name = N'MS_Description')
    EXEC sys.sp_addextendedproperty @name=N'MS_Description', @value=N'固定活动时区', @level0type=N'SCHEMA', @level0name=N'dbo', @level1type=N'TABLE', @level1name=N'fn_growth_task', @level2type=N'COLUMN', @level2name=N'TimeZoneId';
IF NOT EXISTS (SELECT 1 FROM sys.extended_properties WHERE major_id = OBJECT_ID(N'dbo.fn_growth_task') AND minor_id = COLUMNPROPERTY(OBJECT_ID(N'dbo.fn_growth_task'), N'ActivityDate', 'ColumnId') AND name = N'MS_Description')
    EXEC sys.sp_addextendedproperty @name=N'MS_Description', @value=N'活动日年月日八位整数', @level0type=N'SCHEMA', @level0name=N'dbo', @level1type=N'TABLE', @level1name=N'fn_growth_task', @level2type=N'COLUMN', @level2name=N'ActivityDate';
IF NOT EXISTS (SELECT 1 FROM sys.extended_properties WHERE major_id = OBJECT_ID(N'dbo.fn_growth_task') AND minor_id = COLUMNPROPERTY(OBJECT_ID(N'dbo.fn_growth_task'), N'Amount', 'ColumnId') AND name = N'MS_Description')
    EXEC sys.sp_addextendedproperty @name=N'MS_Description', @value=N'任务核定积分', @level0type=N'SCHEMA', @level0name=N'dbo', @level1type=N'TABLE', @level1name=N'fn_growth_task', @level2type=N'COLUMN', @level2name=N'Amount';
IF NOT EXISTS (SELECT 1 FROM sys.extended_properties WHERE major_id = OBJECT_ID(N'dbo.fn_growth_task') AND minor_id = COLUMNPROPERTY(OBJECT_ID(N'dbo.fn_growth_task'), N'Status', 'ColumnId') AND name = N'MS_Description')
    EXEC sys.sp_addextendedproperty @name=N'MS_Description', @value=N'奖励申请处理状态', @level0type=N'SCHEMA', @level0name=N'dbo', @level1type=N'TABLE', @level1name=N'fn_growth_task', @level2type=N'COLUMN', @level2name=N'Status';
IF NOT EXISTS (SELECT 1 FROM sys.extended_properties WHERE major_id = OBJECT_ID(N'dbo.fn_growth_task') AND minor_id = COLUMNPROPERTY(OBJECT_ID(N'dbo.fn_growth_task'), N'GrantId', 'ColumnId') AND name = N'MS_Description')
    EXEC sys.sp_addextendedproperty @name=N'MS_Description', @value=N'积分申请凭证标识', @level0type=N'SCHEMA', @level0name=N'dbo', @level1type=N'TABLE', @level1name=N'fn_growth_task', @level2type=N'COLUMN', @level2name=N'GrantId';
IF NOT EXISTS (SELECT 1 FROM sys.extended_properties WHERE major_id = OBJECT_ID(N'dbo.fn_growth_task') AND minor_id = COLUMNPROPERTY(OBJECT_ID(N'dbo.fn_growth_task'), N'OccurredAtUtc', 'ColumnId') AND name = N'MS_Description')
    EXEC sys.sp_addextendedproperty @name=N'MS_Description', @value=N'原始事实发生时间（UTC）', @level0type=N'SCHEMA', @level0name=N'dbo', @level1type=N'TABLE', @level1name=N'fn_growth_task', @level2type=N'COLUMN', @level2name=N'OccurredAtUtc';
IF NOT EXISTS (SELECT 1 FROM sys.extended_properties WHERE major_id = OBJECT_ID(N'dbo.fn_growth_task') AND minor_id = COLUMNPROPERTY(OBJECT_ID(N'dbo.fn_growth_task'), N'CreatedAtUtc', 'ColumnId') AND name = N'MS_Description')
    EXEC sys.sp_addextendedproperty @name=N'MS_Description', @value=N'受理时间（UTC）', @level0type=N'SCHEMA', @level0name=N'dbo', @level1type=N'TABLE', @level1name=N'fn_growth_task', @level2type=N'COLUMN', @level2name=N'CreatedAtUtc';
