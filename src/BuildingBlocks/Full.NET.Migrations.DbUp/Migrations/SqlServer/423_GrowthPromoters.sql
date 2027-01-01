-- 423：同一参与者的申请可追溯，每次处置与状态版本同事务提交。
IF OBJECT_ID(N'dbo.fn_growth_promoter_application', N'U') IS NULL
BEGIN
CREATE TABLE fn_growth_promoter_application (
    Id uniqueidentifier NOT NULL,
    TenantId uniqueidentifier NOT NULL,
    ProductCode nvarchar(48) NOT NULL,
    UserId uniqueidentifier NOT NULL,
    ParticipantId uniqueidentifier NOT NULL,
    RequestId uniqueidentifier NOT NULL,
    ApplicationNo int NOT NULL,
    TermsVersion int NOT NULL,
    AdmissionVersion int NOT NULL,
    Status nvarchar(16) NOT NULL,
    Version int NOT NULL,
    CreatedAtUtc datetimeoffset(6) NOT NULL,
    CONSTRAINT PK_fn_growth_promoter_application PRIMARY KEY CLUSTERED (Id),
    CONSTRAINT UX_fn_growth_promoter_application_TenantId_ProductCode_RequestId UNIQUE (TenantId, ProductCode, RequestId),
    CONSTRAINT UX_fn_growth_promoter_application_TenantId_ProductCode__5ee4ec13 UNIQUE (TenantId, ProductCode, ParticipantId, ApplicationNo)
);
END;
IF NOT EXISTS (SELECT 1 FROM sys.extended_properties WHERE major_id = OBJECT_ID(N'dbo.fn_growth_promoter_application') AND minor_id = 0 AND name = N'MS_Description')
    EXEC sys.sp_addextendedproperty @name=N'MS_Description', @value=N'产品推广资格申请及当前状态', @level0type=N'SCHEMA', @level0name=N'dbo', @level1type=N'TABLE', @level1name=N'fn_growth_promoter_application';
IF NOT EXISTS (SELECT 1 FROM sys.extended_properties WHERE major_id = OBJECT_ID(N'dbo.fn_growth_promoter_application') AND minor_id = COLUMNPROPERTY(OBJECT_ID(N'dbo.fn_growth_promoter_application'), N'Id', 'ColumnId') AND name = N'MS_Description')
    EXEC sys.sp_addextendedproperty @name=N'MS_Description', @value=N'申请标识', @level0type=N'SCHEMA', @level0name=N'dbo', @level1type=N'TABLE', @level1name=N'fn_growth_promoter_application', @level2type=N'COLUMN', @level2name=N'Id';
IF NOT EXISTS (SELECT 1 FROM sys.extended_properties WHERE major_id = OBJECT_ID(N'dbo.fn_growth_promoter_application') AND minor_id = COLUMNPROPERTY(OBJECT_ID(N'dbo.fn_growth_promoter_application'), N'TenantId', 'ColumnId') AND name = N'MS_Description')
    EXEC sys.sp_addextendedproperty @name=N'MS_Description', @value=N'所属租户标识', @level0type=N'SCHEMA', @level0name=N'dbo', @level1type=N'TABLE', @level1name=N'fn_growth_promoter_application', @level2type=N'COLUMN', @level2name=N'TenantId';
IF NOT EXISTS (SELECT 1 FROM sys.extended_properties WHERE major_id = OBJECT_ID(N'dbo.fn_growth_promoter_application') AND minor_id = COLUMNPROPERTY(OBJECT_ID(N'dbo.fn_growth_promoter_application'), N'ProductCode', 'ColumnId') AND name = N'MS_Description')
    EXEC sys.sp_addextendedproperty @name=N'MS_Description', @value=N'可信产品编码', @level0type=N'SCHEMA', @level0name=N'dbo', @level1type=N'TABLE', @level1name=N'fn_growth_promoter_application', @level2type=N'COLUMN', @level2name=N'ProductCode';
IF NOT EXISTS (SELECT 1 FROM sys.extended_properties WHERE major_id = OBJECT_ID(N'dbo.fn_growth_promoter_application') AND minor_id = COLUMNPROPERTY(OBJECT_ID(N'dbo.fn_growth_promoter_application'), N'UserId', 'ColumnId') AND name = N'MS_Description')
    EXEC sys.sp_addextendedproperty @name=N'MS_Description', @value=N'当前申请人账号', @level0type=N'SCHEMA', @level0name=N'dbo', @level1type=N'TABLE', @level1name=N'fn_growth_promoter_application', @level2type=N'COLUMN', @level2name=N'UserId';
IF NOT EXISTS (SELECT 1 FROM sys.extended_properties WHERE major_id = OBJECT_ID(N'dbo.fn_growth_promoter_application') AND minor_id = COLUMNPROPERTY(OBJECT_ID(N'dbo.fn_growth_promoter_application'), N'ParticipantId', 'ColumnId') AND name = N'MS_Description')
    EXEC sys.sp_addextendedproperty @name=N'MS_Description', @value=N'核实的产品参与者标识', @level0type=N'SCHEMA', @level0name=N'dbo', @level1type=N'TABLE', @level1name=N'fn_growth_promoter_application', @level2type=N'COLUMN', @level2name=N'ParticipantId';
IF NOT EXISTS (SELECT 1 FROM sys.extended_properties WHERE major_id = OBJECT_ID(N'dbo.fn_growth_promoter_application') AND minor_id = COLUMNPROPERTY(OBJECT_ID(N'dbo.fn_growth_promoter_application'), N'RequestId', 'ColumnId') AND name = N'MS_Description')
    EXEC sys.sp_addextendedproperty @name=N'MS_Description', @value=N'本人申请重试键', @level0type=N'SCHEMA', @level0name=N'dbo', @level1type=N'TABLE', @level1name=N'fn_growth_promoter_application', @level2type=N'COLUMN', @level2name=N'RequestId';
IF NOT EXISTS (SELECT 1 FROM sys.extended_properties WHERE major_id = OBJECT_ID(N'dbo.fn_growth_promoter_application') AND minor_id = COLUMNPROPERTY(OBJECT_ID(N'dbo.fn_growth_promoter_application'), N'ApplicationNo', 'ColumnId') AND name = N'MS_Description')
    EXEC sys.sp_addextendedproperty @name=N'MS_Description', @value=N'参与者申请序号', @level0type=N'SCHEMA', @level0name=N'dbo', @level1type=N'TABLE', @level1name=N'fn_growth_promoter_application', @level2type=N'COLUMN', @level2name=N'ApplicationNo';
IF NOT EXISTS (SELECT 1 FROM sys.extended_properties WHERE major_id = OBJECT_ID(N'dbo.fn_growth_promoter_application') AND minor_id = COLUMNPROPERTY(OBJECT_ID(N'dbo.fn_growth_promoter_application'), N'TermsVersion', 'ColumnId') AND name = N'MS_Description')
    EXEC sys.sp_addextendedproperty @name=N'MS_Description', @value=N'确认的条款版本', @level0type=N'SCHEMA', @level0name=N'dbo', @level1type=N'TABLE', @level1name=N'fn_growth_promoter_application', @level2type=N'COLUMN', @level2name=N'TermsVersion';
IF NOT EXISTS (SELECT 1 FROM sys.extended_properties WHERE major_id = OBJECT_ID(N'dbo.fn_growth_promoter_application') AND minor_id = COLUMNPROPERTY(OBJECT_ID(N'dbo.fn_growth_promoter_application'), N'AdmissionVersion', 'ColumnId') AND name = N'MS_Description')
    EXEC sys.sp_addextendedproperty @name=N'MS_Description', @value=N'提交时产品准入版本', @level0type=N'SCHEMA', @level0name=N'dbo', @level1type=N'TABLE', @level1name=N'fn_growth_promoter_application', @level2type=N'COLUMN', @level2name=N'AdmissionVersion';
IF NOT EXISTS (SELECT 1 FROM sys.extended_properties WHERE major_id = OBJECT_ID(N'dbo.fn_growth_promoter_application') AND minor_id = COLUMNPROPERTY(OBJECT_ID(N'dbo.fn_growth_promoter_application'), N'Status', 'ColumnId') AND name = N'MS_Description')
    EXEC sys.sp_addextendedproperty @name=N'MS_Description', @value=N'申请当前状态', @level0type=N'SCHEMA', @level0name=N'dbo', @level1type=N'TABLE', @level1name=N'fn_growth_promoter_application', @level2type=N'COLUMN', @level2name=N'Status';
IF NOT EXISTS (SELECT 1 FROM sys.extended_properties WHERE major_id = OBJECT_ID(N'dbo.fn_growth_promoter_application') AND minor_id = COLUMNPROPERTY(OBJECT_ID(N'dbo.fn_growth_promoter_application'), N'Version', 'ColumnId') AND name = N'MS_Description')
    EXEC sys.sp_addextendedproperty @name=N'MS_Description', @value=N'状态版本', @level0type=N'SCHEMA', @level0name=N'dbo', @level1type=N'TABLE', @level1name=N'fn_growth_promoter_application', @level2type=N'COLUMN', @level2name=N'Version';
IF NOT EXISTS (SELECT 1 FROM sys.extended_properties WHERE major_id = OBJECT_ID(N'dbo.fn_growth_promoter_application') AND minor_id = COLUMNPROPERTY(OBJECT_ID(N'dbo.fn_growth_promoter_application'), N'CreatedAtUtc', 'ColumnId') AND name = N'MS_Description')
    EXEC sys.sp_addextendedproperty @name=N'MS_Description', @value=N'本人确认条款及提交时间', @level0type=N'SCHEMA', @level0name=N'dbo', @level1type=N'TABLE', @level1name=N'fn_growth_promoter_application', @level2type=N'COLUMN', @level2name=N'CreatedAtUtc';

IF OBJECT_ID(N'dbo.fn_growth_promoter_action', N'U') IS NULL
BEGIN
CREATE TABLE fn_growth_promoter_action (
    Id uniqueidentifier NOT NULL,
    TenantId uniqueidentifier NOT NULL,
    ProductCode nvarchar(48) NOT NULL,
    ApplicationId uniqueidentifier NOT NULL,
    Version int NOT NULL,
    ActorId uniqueidentifier NOT NULL,
    Status nvarchar(16) NOT NULL,
    Note nvarchar(240) NOT NULL,
    CreatedAtUtc datetimeoffset(6) NOT NULL,
    CONSTRAINT PK_fn_growth_promoter_action PRIMARY KEY CLUSTERED (Id),
    CONSTRAINT UX_fn_growth_promoter_action_TenantId_ProductCode_Appli_a4f2ab69 UNIQUE (TenantId, ProductCode, ApplicationId, Version)
);
END;
IF NOT EXISTS (SELECT 1 FROM sys.extended_properties WHERE major_id = OBJECT_ID(N'dbo.fn_growth_promoter_action') AND minor_id = 0 AND name = N'MS_Description')
    EXEC sys.sp_addextendedproperty @name=N'MS_Description', @value=N'推广资格独立复核和处置记录', @level0type=N'SCHEMA', @level0name=N'dbo', @level1type=N'TABLE', @level1name=N'fn_growth_promoter_action';
IF NOT EXISTS (SELECT 1 FROM sys.extended_properties WHERE major_id = OBJECT_ID(N'dbo.fn_growth_promoter_action') AND minor_id = COLUMNPROPERTY(OBJECT_ID(N'dbo.fn_growth_promoter_action'), N'Id', 'ColumnId') AND name = N'MS_Description')
    EXEC sys.sp_addextendedproperty @name=N'MS_Description', @value=N'处置记录标识', @level0type=N'SCHEMA', @level0name=N'dbo', @level1type=N'TABLE', @level1name=N'fn_growth_promoter_action', @level2type=N'COLUMN', @level2name=N'Id';
IF NOT EXISTS (SELECT 1 FROM sys.extended_properties WHERE major_id = OBJECT_ID(N'dbo.fn_growth_promoter_action') AND minor_id = COLUMNPROPERTY(OBJECT_ID(N'dbo.fn_growth_promoter_action'), N'TenantId', 'ColumnId') AND name = N'MS_Description')
    EXEC sys.sp_addextendedproperty @name=N'MS_Description', @value=N'所属租户标识', @level0type=N'SCHEMA', @level0name=N'dbo', @level1type=N'TABLE', @level1name=N'fn_growth_promoter_action', @level2type=N'COLUMN', @level2name=N'TenantId';
IF NOT EXISTS (SELECT 1 FROM sys.extended_properties WHERE major_id = OBJECT_ID(N'dbo.fn_growth_promoter_action') AND minor_id = COLUMNPROPERTY(OBJECT_ID(N'dbo.fn_growth_promoter_action'), N'ProductCode', 'ColumnId') AND name = N'MS_Description')
    EXEC sys.sp_addextendedproperty @name=N'MS_Description', @value=N'可信产品编码', @level0type=N'SCHEMA', @level0name=N'dbo', @level1type=N'TABLE', @level1name=N'fn_growth_promoter_action', @level2type=N'COLUMN', @level2name=N'ProductCode';
IF NOT EXISTS (SELECT 1 FROM sys.extended_properties WHERE major_id = OBJECT_ID(N'dbo.fn_growth_promoter_action') AND minor_id = COLUMNPROPERTY(OBJECT_ID(N'dbo.fn_growth_promoter_action'), N'ApplicationId', 'ColumnId') AND name = N'MS_Description')
    EXEC sys.sp_addextendedproperty @name=N'MS_Description', @value=N'原申请标识', @level0type=N'SCHEMA', @level0name=N'dbo', @level1type=N'TABLE', @level1name=N'fn_growth_promoter_action', @level2type=N'COLUMN', @level2name=N'ApplicationId';
IF NOT EXISTS (SELECT 1 FROM sys.extended_properties WHERE major_id = OBJECT_ID(N'dbo.fn_growth_promoter_action') AND minor_id = COLUMNPROPERTY(OBJECT_ID(N'dbo.fn_growth_promoter_action'), N'Version', 'ColumnId') AND name = N'MS_Description')
    EXEC sys.sp_addextendedproperty @name=N'MS_Description', @value=N'处置后的状态版本', @level0type=N'SCHEMA', @level0name=N'dbo', @level1type=N'TABLE', @level1name=N'fn_growth_promoter_action', @level2type=N'COLUMN', @level2name=N'Version';
IF NOT EXISTS (SELECT 1 FROM sys.extended_properties WHERE major_id = OBJECT_ID(N'dbo.fn_growth_promoter_action') AND minor_id = COLUMNPROPERTY(OBJECT_ID(N'dbo.fn_growth_promoter_action'), N'ActorId', 'ColumnId') AND name = N'MS_Description')
    EXEC sys.sp_addextendedproperty @name=N'MS_Description', @value=N'执行处置的运营账号', @level0type=N'SCHEMA', @level0name=N'dbo', @level1type=N'TABLE', @level1name=N'fn_growth_promoter_action', @level2type=N'COLUMN', @level2name=N'ActorId';
IF NOT EXISTS (SELECT 1 FROM sys.extended_properties WHERE major_id = OBJECT_ID(N'dbo.fn_growth_promoter_action') AND minor_id = COLUMNPROPERTY(OBJECT_ID(N'dbo.fn_growth_promoter_action'), N'Status', 'ColumnId') AND name = N'MS_Description')
    EXEC sys.sp_addextendedproperty @name=N'MS_Description', @value=N'处置结果', @level0type=N'SCHEMA', @level0name=N'dbo', @level1type=N'TABLE', @level1name=N'fn_growth_promoter_action', @level2type=N'COLUMN', @level2name=N'Status';
IF NOT EXISTS (SELECT 1 FROM sys.extended_properties WHERE major_id = OBJECT_ID(N'dbo.fn_growth_promoter_action') AND minor_id = COLUMNPROPERTY(OBJECT_ID(N'dbo.fn_growth_promoter_action'), N'Note', 'ColumnId') AND name = N'MS_Description')
    EXEC sys.sp_addextendedproperty @name=N'MS_Description', @value=N'向本人展示的处置依据', @level0type=N'SCHEMA', @level0name=N'dbo', @level1type=N'TABLE', @level1name=N'fn_growth_promoter_action', @level2type=N'COLUMN', @level2name=N'Note';
IF NOT EXISTS (SELECT 1 FROM sys.extended_properties WHERE major_id = OBJECT_ID(N'dbo.fn_growth_promoter_action') AND minor_id = COLUMNPROPERTY(OBJECT_ID(N'dbo.fn_growth_promoter_action'), N'CreatedAtUtc', 'ColumnId') AND name = N'MS_Description')
    EXEC sys.sp_addextendedproperty @name=N'MS_Description', @value=N'处置时间', @level0type=N'SCHEMA', @level0name=N'dbo', @level1type=N'TABLE', @level1name=N'fn_growth_promoter_action', @level2type=N'COLUMN', @level2name=N'CreatedAtUtc';
