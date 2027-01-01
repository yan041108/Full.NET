-- 405：版本内容不可覆盖，发布位置唯一约束阻止并发复核插入交叠区间。
IF OBJECT_ID(N'dbo.fn_growth_campaign', N'U') IS NULL
BEGIN
CREATE TABLE fn_growth_campaign (
    Id uniqueidentifier NOT NULL,
    TenantId uniqueidentifier NOT NULL,
    ProductCode nvarchar(48) NOT NULL,
    ProgramId uniqueidentifier NOT NULL,
    RequestId uniqueidentifier NOT NULL,
    SlotId uniqueidentifier NOT NULL,
    VersionNo int NOT NULL,
    AdmissionVersion int NOT NULL,
    SourceVersion int NOT NULL,
    TimeZoneId nvarchar(96) NOT NULL,
    LoginClient nvarchar(64) NULL,
    WorkflowVersionId uniqueidentifier NULL,
    BusinessType nvarchar(64) NULL,
    StartsAtUtc datetimeoffset(6) NOT NULL,
    EndsAtUtc datetimeoffset(6) NOT NULL,
    LoginAmount int NOT NULL,
    WorkflowAmount int NOT NULL,
    Status nvarchar(24) NOT NULL,
    CreatedById uniqueidentifier NOT NULL,
    CreatedAtUtc datetimeoffset(6) NOT NULL,
    SampleLogins bigint NOT NULL,
    SampleWorkflows bigint NOT NULL,
    SimulatedAtUtc datetimeoffset(6) NULL,
    ReviewedById uniqueidentifier NULL,
    ReviewedAtUtc datetimeoffset(6) NULL,
    StoppedById uniqueidentifier NULL,
    StoppedAtUtc datetimeoffset(6) NULL,
    ArchivedById uniqueidentifier NULL,
    ArchivedAtUtc datetimeoffset(6) NULL,
    CONSTRAINT PK_fn_growth_campaign PRIMARY KEY CLUSTERED (Id),
    CONSTRAINT UX_fn_growth_campaign_TenantId_ProductCode_RequestId UNIQUE (TenantId, ProductCode, RequestId),
    CONSTRAINT UX_fn_growth_campaign_TenantId_ProductCode_VersionNo UNIQUE (TenantId, ProductCode, VersionNo),
    CONSTRAINT UX_fn_growth_campaign_TenantId_ProductCode_SlotId UNIQUE (TenantId, ProductCode, SlotId)
);
END;
IF NOT EXISTS (SELECT 1 FROM sys.extended_properties WHERE major_id = OBJECT_ID(N'dbo.fn_growth_campaign') AND minor_id = 0 AND name = N'MS_Description')
    EXEC sys.sp_addextendedproperty @name=N'MS_Description', @value=N'每日任务活动规则与复核记录', @level0type=N'SCHEMA', @level0name=N'dbo', @level1type=N'TABLE', @level1name=N'fn_growth_campaign';
IF NOT EXISTS (SELECT 1 FROM sys.extended_properties WHERE major_id = OBJECT_ID(N'dbo.fn_growth_campaign') AND minor_id = COLUMNPROPERTY(OBJECT_ID(N'dbo.fn_growth_campaign'), N'Id', 'ColumnId') AND name = N'MS_Description')
    EXEC sys.sp_addextendedproperty @name=N'MS_Description', @value=N'活动版本主键', @level0type=N'SCHEMA', @level0name=N'dbo', @level1type=N'TABLE', @level1name=N'fn_growth_campaign', @level2type=N'COLUMN', @level2name=N'Id';
IF NOT EXISTS (SELECT 1 FROM sys.extended_properties WHERE major_id = OBJECT_ID(N'dbo.fn_growth_campaign') AND minor_id = COLUMNPROPERTY(OBJECT_ID(N'dbo.fn_growth_campaign'), N'TenantId', 'ColumnId') AND name = N'MS_Description')
    EXEC sys.sp_addextendedproperty @name=N'MS_Description', @value=N'运营租户标识', @level0type=N'SCHEMA', @level0name=N'dbo', @level1type=N'TABLE', @level1name=N'fn_growth_campaign', @level2type=N'COLUMN', @level2name=N'TenantId';
IF NOT EXISTS (SELECT 1 FROM sys.extended_properties WHERE major_id = OBJECT_ID(N'dbo.fn_growth_campaign') AND minor_id = COLUMNPROPERTY(OBJECT_ID(N'dbo.fn_growth_campaign'), N'ProductCode', 'ColumnId') AND name = N'MS_Description')
    EXEC sys.sp_addextendedproperty @name=N'MS_Description', @value=N'可信产品编码', @level0type=N'SCHEMA', @level0name=N'dbo', @level1type=N'TABLE', @level1name=N'fn_growth_campaign', @level2type=N'COLUMN', @level2name=N'ProductCode';
IF NOT EXISTS (SELECT 1 FROM sys.extended_properties WHERE major_id = OBJECT_ID(N'dbo.fn_growth_campaign') AND minor_id = COLUMNPROPERTY(OBJECT_ID(N'dbo.fn_growth_campaign'), N'ProgramId', 'ColumnId') AND name = N'MS_Description')
    EXEC sys.sp_addextendedproperty @name=N'MS_Description', @value=N'积分计划标识', @level0type=N'SCHEMA', @level0name=N'dbo', @level1type=N'TABLE', @level1name=N'fn_growth_campaign', @level2type=N'COLUMN', @level2name=N'ProgramId';
IF NOT EXISTS (SELECT 1 FROM sys.extended_properties WHERE major_id = OBJECT_ID(N'dbo.fn_growth_campaign') AND minor_id = COLUMNPROPERTY(OBJECT_ID(N'dbo.fn_growth_campaign'), N'RequestId', 'ColumnId') AND name = N'MS_Description')
    EXEC sys.sp_addextendedproperty @name=N'MS_Description', @value=N'创建请求幂等键', @level0type=N'SCHEMA', @level0name=N'dbo', @level1type=N'TABLE', @level1name=N'fn_growth_campaign', @level2type=N'COLUMN', @level2name=N'RequestId';
IF NOT EXISTS (SELECT 1 FROM sys.extended_properties WHERE major_id = OBJECT_ID(N'dbo.fn_growth_campaign') AND minor_id = COLUMNPROPERTY(OBJECT_ID(N'dbo.fn_growth_campaign'), N'SlotId', 'ColumnId') AND name = N'MS_Description')
    EXEC sys.sp_addextendedproperty @name=N'MS_Description', @value=N'发布前为自身标识发布后为前一已发布版本或租户标识', @level0type=N'SCHEMA', @level0name=N'dbo', @level1type=N'TABLE', @level1name=N'fn_growth_campaign', @level2type=N'COLUMN', @level2name=N'SlotId';
IF NOT EXISTS (SELECT 1 FROM sys.extended_properties WHERE major_id = OBJECT_ID(N'dbo.fn_growth_campaign') AND minor_id = COLUMNPROPERTY(OBJECT_ID(N'dbo.fn_growth_campaign'), N'VersionNo', 'ColumnId') AND name = N'MS_Description')
    EXEC sys.sp_addextendedproperty @name=N'MS_Description', @value=N'产品范围内递增的活动版本', @level0type=N'SCHEMA', @level0name=N'dbo', @level1type=N'TABLE', @level1name=N'fn_growth_campaign', @level2type=N'COLUMN', @level2name=N'VersionNo';
IF NOT EXISTS (SELECT 1 FROM sys.extended_properties WHERE major_id = OBJECT_ID(N'dbo.fn_growth_campaign') AND minor_id = COLUMNPROPERTY(OBJECT_ID(N'dbo.fn_growth_campaign'), N'AdmissionVersion', 'ColumnId') AND name = N'MS_Description')
    EXEC sys.sp_addextendedproperty @name=N'MS_Description', @value=N'受理时准入版本', @level0type=N'SCHEMA', @level0name=N'dbo', @level1type=N'TABLE', @level1name=N'fn_growth_campaign', @level2type=N'COLUMN', @level2name=N'AdmissionVersion';
IF NOT EXISTS (SELECT 1 FROM sys.extended_properties WHERE major_id = OBJECT_ID(N'dbo.fn_growth_campaign') AND minor_id = COLUMNPROPERTY(OBJECT_ID(N'dbo.fn_growth_campaign'), N'SourceVersion', 'ColumnId') AND name = N'MS_Description')
    EXEC sys.sp_addextendedproperty @name=N'MS_Description', @value=N'部署来源版本', @level0type=N'SCHEMA', @level0name=N'dbo', @level1type=N'TABLE', @level1name=N'fn_growth_campaign', @level2type=N'COLUMN', @level2name=N'SourceVersion';
IF NOT EXISTS (SELECT 1 FROM sys.extended_properties WHERE major_id = OBJECT_ID(N'dbo.fn_growth_campaign') AND minor_id = COLUMNPROPERTY(OBJECT_ID(N'dbo.fn_growth_campaign'), N'TimeZoneId', 'ColumnId') AND name = N'MS_Description')
    EXEC sys.sp_addextendedproperty @name=N'MS_Description', @value=N'固定活动时区', @level0type=N'SCHEMA', @level0name=N'dbo', @level1type=N'TABLE', @level1name=N'fn_growth_campaign', @level2type=N'COLUMN', @level2name=N'TimeZoneId';
IF NOT EXISTS (SELECT 1 FROM sys.extended_properties WHERE major_id = OBJECT_ID(N'dbo.fn_growth_campaign') AND minor_id = COLUMNPROPERTY(OBJECT_ID(N'dbo.fn_growth_campaign'), N'LoginClient', 'ColumnId') AND name = N'MS_Description')
    EXEC sys.sp_addextendedproperty @name=N'MS_Description', @value=N'允许的交互登录客户端', @level0type=N'SCHEMA', @level0name=N'dbo', @level1type=N'TABLE', @level1name=N'fn_growth_campaign', @level2type=N'COLUMN', @level2name=N'LoginClient';
IF NOT EXISTS (SELECT 1 FROM sys.extended_properties WHERE major_id = OBJECT_ID(N'dbo.fn_growth_campaign') AND minor_id = COLUMNPROPERTY(OBJECT_ID(N'dbo.fn_growth_campaign'), N'WorkflowVersionId', 'ColumnId') AND name = N'MS_Description')
    EXEC sys.sp_addextendedproperty @name=N'MS_Description', @value=N'已授权工作流定义版本', @level0type=N'SCHEMA', @level0name=N'dbo', @level1type=N'TABLE', @level1name=N'fn_growth_campaign', @level2type=N'COLUMN', @level2name=N'WorkflowVersionId';
IF NOT EXISTS (SELECT 1 FROM sys.extended_properties WHERE major_id = OBJECT_ID(N'dbo.fn_growth_campaign') AND minor_id = COLUMNPROPERTY(OBJECT_ID(N'dbo.fn_growth_campaign'), N'BusinessType', 'ColumnId') AND name = N'MS_Description')
    EXEC sys.sp_addextendedproperty @name=N'MS_Description', @value=N'已授权业务类型', @level0type=N'SCHEMA', @level0name=N'dbo', @level1type=N'TABLE', @level1name=N'fn_growth_campaign', @level2type=N'COLUMN', @level2name=N'BusinessType';
IF NOT EXISTS (SELECT 1 FROM sys.extended_properties WHERE major_id = OBJECT_ID(N'dbo.fn_growth_campaign') AND minor_id = COLUMNPROPERTY(OBJECT_ID(N'dbo.fn_growth_campaign'), N'StartsAtUtc', 'ColumnId') AND name = N'MS_Description')
    EXEC sys.sp_addextendedproperty @name=N'MS_Description', @value=N'计划生效时刻（UTC）', @level0type=N'SCHEMA', @level0name=N'dbo', @level1type=N'TABLE', @level1name=N'fn_growth_campaign', @level2type=N'COLUMN', @level2name=N'StartsAtUtc';
IF NOT EXISTS (SELECT 1 FROM sys.extended_properties WHERE major_id = OBJECT_ID(N'dbo.fn_growth_campaign') AND minor_id = COLUMNPROPERTY(OBJECT_ID(N'dbo.fn_growth_campaign'), N'EndsAtUtc', 'ColumnId') AND name = N'MS_Description')
    EXEC sys.sp_addextendedproperty @name=N'MS_Description', @value=N'计划结束时刻（UTC）', @level0type=N'SCHEMA', @level0name=N'dbo', @level1type=N'TABLE', @level1name=N'fn_growth_campaign', @level2type=N'COLUMN', @level2name=N'EndsAtUtc';
IF NOT EXISTS (SELECT 1 FROM sys.extended_properties WHERE major_id = OBJECT_ID(N'dbo.fn_growth_campaign') AND minor_id = COLUMNPROPERTY(OBJECT_ID(N'dbo.fn_growth_campaign'), N'LoginAmount', 'ColumnId') AND name = N'MS_Description')
    EXEC sys.sp_addextendedproperty @name=N'MS_Description', @value=N'每日登录奖励积分', @level0type=N'SCHEMA', @level0name=N'dbo', @level1type=N'TABLE', @level1name=N'fn_growth_campaign', @level2type=N'COLUMN', @level2name=N'LoginAmount';
IF NOT EXISTS (SELECT 1 FROM sys.extended_properties WHERE major_id = OBJECT_ID(N'dbo.fn_growth_campaign') AND minor_id = COLUMNPROPERTY(OBJECT_ID(N'dbo.fn_growth_campaign'), N'WorkflowAmount', 'ColumnId') AND name = N'MS_Description')
    EXEC sys.sp_addextendedproperty @name=N'MS_Description', @value=N'每日工作流奖励积分', @level0type=N'SCHEMA', @level0name=N'dbo', @level1type=N'TABLE', @level1name=N'fn_growth_campaign', @level2type=N'COLUMN', @level2name=N'WorkflowAmount';
IF NOT EXISTS (SELECT 1 FROM sys.extended_properties WHERE major_id = OBJECT_ID(N'dbo.fn_growth_campaign') AND minor_id = COLUMNPROPERTY(OBJECT_ID(N'dbo.fn_growth_campaign'), N'Status', 'ColumnId') AND name = N'MS_Description')
    EXEC sys.sp_addextendedproperty @name=N'MS_Description', @value=N'规则生命周期状态', @level0type=N'SCHEMA', @level0name=N'dbo', @level1type=N'TABLE', @level1name=N'fn_growth_campaign', @level2type=N'COLUMN', @level2name=N'Status';
IF NOT EXISTS (SELECT 1 FROM sys.extended_properties WHERE major_id = OBJECT_ID(N'dbo.fn_growth_campaign') AND minor_id = COLUMNPROPERTY(OBJECT_ID(N'dbo.fn_growth_campaign'), N'CreatedById', 'ColumnId') AND name = N'MS_Description')
    EXEC sys.sp_addextendedproperty @name=N'MS_Description', @value=N'草稿发起人', @level0type=N'SCHEMA', @level0name=N'dbo', @level1type=N'TABLE', @level1name=N'fn_growth_campaign', @level2type=N'COLUMN', @level2name=N'CreatedById';
IF NOT EXISTS (SELECT 1 FROM sys.extended_properties WHERE major_id = OBJECT_ID(N'dbo.fn_growth_campaign') AND minor_id = COLUMNPROPERTY(OBJECT_ID(N'dbo.fn_growth_campaign'), N'CreatedAtUtc', 'ColumnId') AND name = N'MS_Description')
    EXEC sys.sp_addextendedproperty @name=N'MS_Description', @value=N'草稿创建时刻（UTC）', @level0type=N'SCHEMA', @level0name=N'dbo', @level1type=N'TABLE', @level1name=N'fn_growth_campaign', @level2type=N'COLUMN', @level2name=N'CreatedAtUtc';
IF NOT EXISTS (SELECT 1 FROM sys.extended_properties WHERE major_id = OBJECT_ID(N'dbo.fn_growth_campaign') AND minor_id = COLUMNPROPERTY(OBJECT_ID(N'dbo.fn_growth_campaign'), N'SampleLogins', 'ColumnId') AND name = N'MS_Description')
    EXEC sys.sp_addextendedproperty @name=N'MS_Description', @value=N'试算样本的登录次数', @level0type=N'SCHEMA', @level0name=N'dbo', @level1type=N'TABLE', @level1name=N'fn_growth_campaign', @level2type=N'COLUMN', @level2name=N'SampleLogins';
IF NOT EXISTS (SELECT 1 FROM sys.extended_properties WHERE major_id = OBJECT_ID(N'dbo.fn_growth_campaign') AND minor_id = COLUMNPROPERTY(OBJECT_ID(N'dbo.fn_growth_campaign'), N'SampleWorkflows', 'ColumnId') AND name = N'MS_Description')
    EXEC sys.sp_addextendedproperty @name=N'MS_Description', @value=N'试算样本的工作流次数', @level0type=N'SCHEMA', @level0name=N'dbo', @level1type=N'TABLE', @level1name=N'fn_growth_campaign', @level2type=N'COLUMN', @level2name=N'SampleWorkflows';
IF NOT EXISTS (SELECT 1 FROM sys.extended_properties WHERE major_id = OBJECT_ID(N'dbo.fn_growth_campaign') AND minor_id = COLUMNPROPERTY(OBJECT_ID(N'dbo.fn_growth_campaign'), N'SimulatedAtUtc', 'ColumnId') AND name = N'MS_Description')
    EXEC sys.sp_addextendedproperty @name=N'MS_Description', @value=N'作者试算时刻（UTC）', @level0type=N'SCHEMA', @level0name=N'dbo', @level1type=N'TABLE', @level1name=N'fn_growth_campaign', @level2type=N'COLUMN', @level2name=N'SimulatedAtUtc';
IF NOT EXISTS (SELECT 1 FROM sys.extended_properties WHERE major_id = OBJECT_ID(N'dbo.fn_growth_campaign') AND minor_id = COLUMNPROPERTY(OBJECT_ID(N'dbo.fn_growth_campaign'), N'ReviewedById', 'ColumnId') AND name = N'MS_Description')
    EXEC sys.sp_addextendedproperty @name=N'MS_Description', @value=N'独立复核人', @level0type=N'SCHEMA', @level0name=N'dbo', @level1type=N'TABLE', @level1name=N'fn_growth_campaign', @level2type=N'COLUMN', @level2name=N'ReviewedById';
IF NOT EXISTS (SELECT 1 FROM sys.extended_properties WHERE major_id = OBJECT_ID(N'dbo.fn_growth_campaign') AND minor_id = COLUMNPROPERTY(OBJECT_ID(N'dbo.fn_growth_campaign'), N'ReviewedAtUtc', 'ColumnId') AND name = N'MS_Description')
    EXEC sys.sp_addextendedproperty @name=N'MS_Description', @value=N'复核时刻（UTC）', @level0type=N'SCHEMA', @level0name=N'dbo', @level1type=N'TABLE', @level1name=N'fn_growth_campaign', @level2type=N'COLUMN', @level2name=N'ReviewedAtUtc';
IF NOT EXISTS (SELECT 1 FROM sys.extended_properties WHERE major_id = OBJECT_ID(N'dbo.fn_growth_campaign') AND minor_id = COLUMNPROPERTY(OBJECT_ID(N'dbo.fn_growth_campaign'), N'StoppedById', 'ColumnId') AND name = N'MS_Description')
    EXEC sys.sp_addextendedproperty @name=N'MS_Description', @value=N'暂停操作人', @level0type=N'SCHEMA', @level0name=N'dbo', @level1type=N'TABLE', @level1name=N'fn_growth_campaign', @level2type=N'COLUMN', @level2name=N'StoppedById';
IF NOT EXISTS (SELECT 1 FROM sys.extended_properties WHERE major_id = OBJECT_ID(N'dbo.fn_growth_campaign') AND minor_id = COLUMNPROPERTY(OBJECT_ID(N'dbo.fn_growth_campaign'), N'StoppedAtUtc', 'ColumnId') AND name = N'MS_Description')
    EXEC sys.sp_addextendedproperty @name=N'MS_Description', @value=N'停止接收新事实时刻（UTC）', @level0type=N'SCHEMA', @level0name=N'dbo', @level1type=N'TABLE', @level1name=N'fn_growth_campaign', @level2type=N'COLUMN', @level2name=N'StoppedAtUtc';
IF NOT EXISTS (SELECT 1 FROM sys.extended_properties WHERE major_id = OBJECT_ID(N'dbo.fn_growth_campaign') AND minor_id = COLUMNPROPERTY(OBJECT_ID(N'dbo.fn_growth_campaign'), N'ArchivedById', 'ColumnId') AND name = N'MS_Description')
    EXEC sys.sp_addextendedproperty @name=N'MS_Description', @value=N'归档操作人', @level0type=N'SCHEMA', @level0name=N'dbo', @level1type=N'TABLE', @level1name=N'fn_growth_campaign', @level2type=N'COLUMN', @level2name=N'ArchivedById';
IF NOT EXISTS (SELECT 1 FROM sys.extended_properties WHERE major_id = OBJECT_ID(N'dbo.fn_growth_campaign') AND minor_id = COLUMNPROPERTY(OBJECT_ID(N'dbo.fn_growth_campaign'), N'ArchivedAtUtc', 'ColumnId') AND name = N'MS_Description')
    EXEC sys.sp_addextendedproperty @name=N'MS_Description', @value=N'归档时刻（UTC）', @level0type=N'SCHEMA', @level0name=N'dbo', @level1type=N'TABLE', @level1name=N'fn_growth_campaign', @level2type=N'COLUMN', @level2name=N'ArchivedAtUtc';
