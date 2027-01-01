-- 400：计划审批、钱包、唯一申请、奖励批次和追加流水由积分模块独占。
IF OBJECT_ID(N'dbo.fn_points_program', N'U') IS NULL
BEGIN
CREATE TABLE fn_points_program (
    Id uniqueidentifier NOT NULL,
    TenantId uniqueidentifier NOT NULL,
    ProductCode nvarchar(48) NOT NULL,
    SlotId uniqueidentifier NOT NULL,
    RequestId uniqueidentifier NOT NULL,
    CreatedById uniqueidentifier NOT NULL,
    ApprovedById uniqueidentifier NULL,
    BudgetLimit bigint NOT NULL,
    Reserved bigint NOT NULL,
    Issued bigint NOT NULL,
    ValidDays int NOT NULL,
    Status nvarchar(24) NOT NULL,
    AdmissionVersion int NOT NULL,
    Version int NOT NULL,
    CreatedAtUtc datetimeoffset(6) NOT NULL,
    CONSTRAINT PK_fn_points_program PRIMARY KEY CLUSTERED (Id),
    CONSTRAINT UX_fn_points_program_TenantId_ProductCode_SlotId UNIQUE (TenantId, ProductCode, SlotId),
    CONSTRAINT UX_fn_points_program_TenantId_ProductCode_RequestId UNIQUE (TenantId, ProductCode, RequestId)
);
END;
IF NOT EXISTS (SELECT 1 FROM sys.extended_properties WHERE major_id = OBJECT_ID(N'dbo.fn_points_program') AND minor_id = 0 AND name = N'MS_Description')
    EXEC sys.sp_addextendedproperty @name=N'MS_Description', @value=N'计划及审批预算', @level0type=N'SCHEMA', @level0name=N'dbo', @level1type=N'TABLE', @level1name=N'fn_points_program';
IF NOT EXISTS (SELECT 1 FROM sys.extended_properties WHERE major_id = OBJECT_ID(N'dbo.fn_points_program') AND minor_id = COLUMNPROPERTY(OBJECT_ID(N'dbo.fn_points_program'), N'Id', 'ColumnId') AND name = N'MS_Description')
    EXEC sys.sp_addextendedproperty @name=N'MS_Description', @value=N'应用生成的逻辑主键', @level0type=N'SCHEMA', @level0name=N'dbo', @level1type=N'TABLE', @level1name=N'fn_points_program', @level2type=N'COLUMN', @level2name=N'Id';
IF NOT EXISTS (SELECT 1 FROM sys.extended_properties WHERE major_id = OBJECT_ID(N'dbo.fn_points_program') AND minor_id = COLUMNPROPERTY(OBJECT_ID(N'dbo.fn_points_program'), N'TenantId', 'ColumnId') AND name = N'MS_Description')
    EXEC sys.sp_addextendedproperty @name=N'MS_Description', @value=N'运营租户标识', @level0type=N'SCHEMA', @level0name=N'dbo', @level1type=N'TABLE', @level1name=N'fn_points_program', @level2type=N'COLUMN', @level2name=N'TenantId';
IF NOT EXISTS (SELECT 1 FROM sys.extended_properties WHERE major_id = OBJECT_ID(N'dbo.fn_points_program') AND minor_id = COLUMNPROPERTY(OBJECT_ID(N'dbo.fn_points_program'), N'ProductCode', 'ColumnId') AND name = N'MS_Description')
    EXEC sys.sp_addextendedproperty @name=N'MS_Description', @value=N'可信产品稳定编码', @level0type=N'SCHEMA', @level0name=N'dbo', @level1type=N'TABLE', @level1name=N'fn_points_program', @level2type=N'COLUMN', @level2name=N'ProductCode';
IF NOT EXISTS (SELECT 1 FROM sys.extended_properties WHERE major_id = OBJECT_ID(N'dbo.fn_points_program') AND minor_id = COLUMNPROPERTY(OBJECT_ID(N'dbo.fn_points_program'), N'SlotId', 'ColumnId') AND name = N'MS_Description')
    EXEC sys.sp_addextendedproperty @name=N'MS_Description', @value=N'生效或暂停时使用租户标识，其余使用计划标识', @level0type=N'SCHEMA', @level0name=N'dbo', @level1type=N'TABLE', @level1name=N'fn_points_program', @level2type=N'COLUMN', @level2name=N'SlotId';
IF NOT EXISTS (SELECT 1 FROM sys.extended_properties WHERE major_id = OBJECT_ID(N'dbo.fn_points_program') AND minor_id = COLUMNPROPERTY(OBJECT_ID(N'dbo.fn_points_program'), N'RequestId', 'ColumnId') AND name = N'MS_Description')
    EXEC sys.sp_addextendedproperty @name=N'MS_Description', @value=N'业务操作幂等键', @level0type=N'SCHEMA', @level0name=N'dbo', @level1type=N'TABLE', @level1name=N'fn_points_program', @level2type=N'COLUMN', @level2name=N'RequestId';
IF NOT EXISTS (SELECT 1 FROM sys.extended_properties WHERE major_id = OBJECT_ID(N'dbo.fn_points_program') AND minor_id = COLUMNPROPERTY(OBJECT_ID(N'dbo.fn_points_program'), N'CreatedById', 'ColumnId') AND name = N'MS_Description')
    EXEC sys.sp_addextendedproperty @name=N'MS_Description', @value=N'经办人账号', @level0type=N'SCHEMA', @level0name=N'dbo', @level1type=N'TABLE', @level1name=N'fn_points_program', @level2type=N'COLUMN', @level2name=N'CreatedById';
IF NOT EXISTS (SELECT 1 FROM sys.extended_properties WHERE major_id = OBJECT_ID(N'dbo.fn_points_program') AND minor_id = COLUMNPROPERTY(OBJECT_ID(N'dbo.fn_points_program'), N'ApprovedById', 'ColumnId') AND name = N'MS_Description')
    EXEC sys.sp_addextendedproperty @name=N'MS_Description', @value=N'独立复核人账号', @level0type=N'SCHEMA', @level0name=N'dbo', @level1type=N'TABLE', @level1name=N'fn_points_program', @level2type=N'COLUMN', @level2name=N'ApprovedById';
IF NOT EXISTS (SELECT 1 FROM sys.extended_properties WHERE major_id = OBJECT_ID(N'dbo.fn_points_program') AND minor_id = COLUMNPROPERTY(OBJECT_ID(N'dbo.fn_points_program'), N'BudgetLimit', 'ColumnId') AND name = N'MS_Description')
    EXEC sys.sp_addextendedproperty @name=N'MS_Description', @value=N'审批预算上限（分）', @level0type=N'SCHEMA', @level0name=N'dbo', @level1type=N'TABLE', @level1name=N'fn_points_program', @level2type=N'COLUMN', @level2name=N'BudgetLimit';
IF NOT EXISTS (SELECT 1 FROM sys.extended_properties WHERE major_id = OBJECT_ID(N'dbo.fn_points_program') AND minor_id = COLUMNPROPERTY(OBJECT_ID(N'dbo.fn_points_program'), N'Reserved', 'ColumnId') AND name = N'MS_Description')
    EXEC sys.sp_addextendedproperty @name=N'MS_Description', @value=N'待复核预占积分', @level0type=N'SCHEMA', @level0name=N'dbo', @level1type=N'TABLE', @level1name=N'fn_points_program', @level2type=N'COLUMN', @level2name=N'Reserved';
IF NOT EXISTS (SELECT 1 FROM sys.extended_properties WHERE major_id = OBJECT_ID(N'dbo.fn_points_program') AND minor_id = COLUMNPROPERTY(OBJECT_ID(N'dbo.fn_points_program'), N'Issued', 'ColumnId') AND name = N'MS_Description')
    EXEC sys.sp_addextendedproperty @name=N'MS_Description', @value=N'已核销预算积分', @level0type=N'SCHEMA', @level0name=N'dbo', @level1type=N'TABLE', @level1name=N'fn_points_program', @level2type=N'COLUMN', @level2name=N'Issued';
IF NOT EXISTS (SELECT 1 FROM sys.extended_properties WHERE major_id = OBJECT_ID(N'dbo.fn_points_program') AND minor_id = COLUMNPROPERTY(OBJECT_ID(N'dbo.fn_points_program'), N'ValidDays', 'ColumnId') AND name = N'MS_Description')
    EXEC sys.sp_addextendedproperty @name=N'MS_Description', @value=N'核准后的有效天数', @level0type=N'SCHEMA', @level0name=N'dbo', @level1type=N'TABLE', @level1name=N'fn_points_program', @level2type=N'COLUMN', @level2name=N'ValidDays';
IF NOT EXISTS (SELECT 1 FROM sys.extended_properties WHERE major_id = OBJECT_ID(N'dbo.fn_points_program') AND minor_id = COLUMNPROPERTY(OBJECT_ID(N'dbo.fn_points_program'), N'Status', 'ColumnId') AND name = N'MS_Description')
    EXEC sys.sp_addextendedproperty @name=N'MS_Description', @value=N'当前处理状态', @level0type=N'SCHEMA', @level0name=N'dbo', @level1type=N'TABLE', @level1name=N'fn_points_program', @level2type=N'COLUMN', @level2name=N'Status';
IF NOT EXISTS (SELECT 1 FROM sys.extended_properties WHERE major_id = OBJECT_ID(N'dbo.fn_points_program') AND minor_id = COLUMNPROPERTY(OBJECT_ID(N'dbo.fn_points_program'), N'AdmissionVersion', 'ColumnId') AND name = N'MS_Description')
    EXEC sys.sp_addextendedproperty @name=N'MS_Description', @value=N'受理时的产品授权版本', @level0type=N'SCHEMA', @level0name=N'dbo', @level1type=N'TABLE', @level1name=N'fn_points_program', @level2type=N'COLUMN', @level2name=N'AdmissionVersion';
IF NOT EXISTS (SELECT 1 FROM sys.extended_properties WHERE major_id = OBJECT_ID(N'dbo.fn_points_program') AND minor_id = COLUMNPROPERTY(OBJECT_ID(N'dbo.fn_points_program'), N'Version', 'ColumnId') AND name = N'MS_Description')
    EXEC sys.sp_addextendedproperty @name=N'MS_Description', @value=N'乐观并发版本', @level0type=N'SCHEMA', @level0name=N'dbo', @level1type=N'TABLE', @level1name=N'fn_points_program', @level2type=N'COLUMN', @level2name=N'Version';
IF NOT EXISTS (SELECT 1 FROM sys.extended_properties WHERE major_id = OBJECT_ID(N'dbo.fn_points_program') AND minor_id = COLUMNPROPERTY(OBJECT_ID(N'dbo.fn_points_program'), N'CreatedAtUtc', 'ColumnId') AND name = N'MS_Description')
    EXEC sys.sp_addextendedproperty @name=N'MS_Description', @value=N'受理时间（UTC）', @level0type=N'SCHEMA', @level0name=N'dbo', @level1type=N'TABLE', @level1name=N'fn_points_program', @level2type=N'COLUMN', @level2name=N'CreatedAtUtc';
IF OBJECT_ID(N'dbo.fn_points_account', N'U') IS NULL
BEGIN
CREATE TABLE fn_points_account (
    Id uniqueidentifier NOT NULL,
    TenantId uniqueidentifier NOT NULL,
    ProductCode nvarchar(48) NOT NULL,
    ProgramId uniqueidentifier NOT NULL,
    UserId uniqueidentifier NOT NULL,
    Available bigint NOT NULL,
    Pending bigint NOT NULL,
    SequenceNo bigint NOT NULL,
    IsBlocked int NOT NULL,
    Version int NOT NULL,
    CONSTRAINT PK_fn_points_account PRIMARY KEY CLUSTERED (Id),
    CONSTRAINT UX_fn_points_account_TenantId_ProgramId_UserId UNIQUE (TenantId, ProgramId, UserId)
);
END;
IF NOT EXISTS (SELECT 1 FROM sys.extended_properties WHERE major_id = OBJECT_ID(N'dbo.fn_points_account') AND minor_id = 0 AND name = N'MS_Description')
    EXEC sys.sp_addextendedproperty @name=N'MS_Description', @value=N'个人积分钱包与对账状态', @level0type=N'SCHEMA', @level0name=N'dbo', @level1type=N'TABLE', @level1name=N'fn_points_account';
IF NOT EXISTS (SELECT 1 FROM sys.extended_properties WHERE major_id = OBJECT_ID(N'dbo.fn_points_account') AND minor_id = COLUMNPROPERTY(OBJECT_ID(N'dbo.fn_points_account'), N'Id', 'ColumnId') AND name = N'MS_Description')
    EXEC sys.sp_addextendedproperty @name=N'MS_Description', @value=N'应用生成的逻辑主键', @level0type=N'SCHEMA', @level0name=N'dbo', @level1type=N'TABLE', @level1name=N'fn_points_account', @level2type=N'COLUMN', @level2name=N'Id';
IF NOT EXISTS (SELECT 1 FROM sys.extended_properties WHERE major_id = OBJECT_ID(N'dbo.fn_points_account') AND minor_id = COLUMNPROPERTY(OBJECT_ID(N'dbo.fn_points_account'), N'TenantId', 'ColumnId') AND name = N'MS_Description')
    EXEC sys.sp_addextendedproperty @name=N'MS_Description', @value=N'运营租户标识', @level0type=N'SCHEMA', @level0name=N'dbo', @level1type=N'TABLE', @level1name=N'fn_points_account', @level2type=N'COLUMN', @level2name=N'TenantId';
IF NOT EXISTS (SELECT 1 FROM sys.extended_properties WHERE major_id = OBJECT_ID(N'dbo.fn_points_account') AND minor_id = COLUMNPROPERTY(OBJECT_ID(N'dbo.fn_points_account'), N'ProductCode', 'ColumnId') AND name = N'MS_Description')
    EXEC sys.sp_addextendedproperty @name=N'MS_Description', @value=N'可信产品稳定编码', @level0type=N'SCHEMA', @level0name=N'dbo', @level1type=N'TABLE', @level1name=N'fn_points_account', @level2type=N'COLUMN', @level2name=N'ProductCode';
IF NOT EXISTS (SELECT 1 FROM sys.extended_properties WHERE major_id = OBJECT_ID(N'dbo.fn_points_account') AND minor_id = COLUMNPROPERTY(OBJECT_ID(N'dbo.fn_points_account'), N'ProgramId', 'ColumnId') AND name = N'MS_Description')
    EXEC sys.sp_addextendedproperty @name=N'MS_Description', @value=N'积分所属计划标识', @level0type=N'SCHEMA', @level0name=N'dbo', @level1type=N'TABLE', @level1name=N'fn_points_account', @level2type=N'COLUMN', @level2name=N'ProgramId';
IF NOT EXISTS (SELECT 1 FROM sys.extended_properties WHERE major_id = OBJECT_ID(N'dbo.fn_points_account') AND minor_id = COLUMNPROPERTY(OBJECT_ID(N'dbo.fn_points_account'), N'UserId', 'ColumnId') AND name = N'MS_Description')
    EXEC sys.sp_addextendedproperty @name=N'MS_Description', @value=N'个人钱包所属账号', @level0type=N'SCHEMA', @level0name=N'dbo', @level1type=N'TABLE', @level1name=N'fn_points_account', @level2type=N'COLUMN', @level2name=N'UserId';
IF NOT EXISTS (SELECT 1 FROM sys.extended_properties WHERE major_id = OBJECT_ID(N'dbo.fn_points_account') AND minor_id = COLUMNPROPERTY(OBJECT_ID(N'dbo.fn_points_account'), N'Available', 'ColumnId') AND name = N'MS_Description')
    EXEC sys.sp_addextendedproperty @name=N'MS_Description', @value=N'账面可用积分，消费前另扣未扫描到期额', @level0type=N'SCHEMA', @level0name=N'dbo', @level1type=N'TABLE', @level1name=N'fn_points_account', @level2type=N'COLUMN', @level2name=N'Available';
IF NOT EXISTS (SELECT 1 FROM sys.extended_properties WHERE major_id = OBJECT_ID(N'dbo.fn_points_account') AND minor_id = COLUMNPROPERTY(OBJECT_ID(N'dbo.fn_points_account'), N'Pending', 'ColumnId') AND name = N'MS_Description')
    EXEC sys.sp_addextendedproperty @name=N'MS_Description', @value=N'待复核积分', @level0type=N'SCHEMA', @level0name=N'dbo', @level1type=N'TABLE', @level1name=N'fn_points_account', @level2type=N'COLUMN', @level2name=N'Pending';
IF NOT EXISTS (SELECT 1 FROM sys.extended_properties WHERE major_id = OBJECT_ID(N'dbo.fn_points_account') AND minor_id = COLUMNPROPERTY(OBJECT_ID(N'dbo.fn_points_account'), N'SequenceNo', 'ColumnId') AND name = N'MS_Description')
    EXEC sys.sp_addextendedproperty @name=N'MS_Description', @value=N'钱包内连续流水序号', @level0type=N'SCHEMA', @level0name=N'dbo', @level1type=N'TABLE', @level1name=N'fn_points_account', @level2type=N'COLUMN', @level2name=N'SequenceNo';
IF NOT EXISTS (SELECT 1 FROM sys.extended_properties WHERE major_id = OBJECT_ID(N'dbo.fn_points_account') AND minor_id = COLUMNPROPERTY(OBJECT_ID(N'dbo.fn_points_account'), N'IsBlocked', 'ColumnId') AND name = N'MS_Description')
    EXEC sys.sp_addextendedproperty @name=N'MS_Description', @value=N'账实差异冻结标志', @level0type=N'SCHEMA', @level0name=N'dbo', @level1type=N'TABLE', @level1name=N'fn_points_account', @level2type=N'COLUMN', @level2name=N'IsBlocked';
IF NOT EXISTS (SELECT 1 FROM sys.extended_properties WHERE major_id = OBJECT_ID(N'dbo.fn_points_account') AND minor_id = COLUMNPROPERTY(OBJECT_ID(N'dbo.fn_points_account'), N'Version', 'ColumnId') AND name = N'MS_Description')
    EXEC sys.sp_addextendedproperty @name=N'MS_Description', @value=N'乐观并发版本', @level0type=N'SCHEMA', @level0name=N'dbo', @level1type=N'TABLE', @level1name=N'fn_points_account', @level2type=N'COLUMN', @level2name=N'Version';
IF OBJECT_ID(N'dbo.fn_points_grant_request', N'U') IS NULL
BEGIN
CREATE TABLE fn_points_grant_request (
    Id uniqueidentifier NOT NULL,
    TenantId uniqueidentifier NOT NULL,
    ProductCode nvarchar(48) NOT NULL,
    ProgramId uniqueidentifier NOT NULL,
    UserId uniqueidentifier NOT NULL,
    RequestId uniqueidentifier NOT NULL,
    OperationKind nvarchar(24) NOT NULL,
    OriginalId uniqueidentifier NULL,
    Amount bigint NOT NULL,
    Reason nvarchar(160) NOT NULL,
    CreatedById uniqueidentifier NOT NULL,
    ApprovedById uniqueidentifier NULL,
    Status nvarchar(24) NOT NULL,
    AdmissionVersion int NOT NULL,
    CreatedAtUtc datetimeoffset(6) NOT NULL,
    DecisionAtUtc datetimeoffset(6) NULL,
    CONSTRAINT PK_fn_points_grant_request PRIMARY KEY CLUSTERED (Id),
    CONSTRAINT UX_fn_points_grant_request_TenantId_ProgramId_RequestId UNIQUE (TenantId, ProgramId, RequestId)
);
END;
IF NOT EXISTS (SELECT 1 FROM sys.extended_properties WHERE major_id = OBJECT_ID(N'dbo.fn_points_grant_request') AND minor_id = 0 AND name = N'MS_Description')
    EXEC sys.sp_addextendedproperty @name=N'MS_Description', @value=N'积分发放与更正的不可变申请及复核结论', @level0type=N'SCHEMA', @level0name=N'dbo', @level1type=N'TABLE', @level1name=N'fn_points_grant_request';
IF NOT EXISTS (SELECT 1 FROM sys.extended_properties WHERE major_id = OBJECT_ID(N'dbo.fn_points_grant_request') AND minor_id = COLUMNPROPERTY(OBJECT_ID(N'dbo.fn_points_grant_request'), N'Id', 'ColumnId') AND name = N'MS_Description')
    EXEC sys.sp_addextendedproperty @name=N'MS_Description', @value=N'应用生成的逻辑主键', @level0type=N'SCHEMA', @level0name=N'dbo', @level1type=N'TABLE', @level1name=N'fn_points_grant_request', @level2type=N'COLUMN', @level2name=N'Id';
IF NOT EXISTS (SELECT 1 FROM sys.extended_properties WHERE major_id = OBJECT_ID(N'dbo.fn_points_grant_request') AND minor_id = COLUMNPROPERTY(OBJECT_ID(N'dbo.fn_points_grant_request'), N'TenantId', 'ColumnId') AND name = N'MS_Description')
    EXEC sys.sp_addextendedproperty @name=N'MS_Description', @value=N'运营租户标识', @level0type=N'SCHEMA', @level0name=N'dbo', @level1type=N'TABLE', @level1name=N'fn_points_grant_request', @level2type=N'COLUMN', @level2name=N'TenantId';
IF NOT EXISTS (SELECT 1 FROM sys.extended_properties WHERE major_id = OBJECT_ID(N'dbo.fn_points_grant_request') AND minor_id = COLUMNPROPERTY(OBJECT_ID(N'dbo.fn_points_grant_request'), N'ProductCode', 'ColumnId') AND name = N'MS_Description')
    EXEC sys.sp_addextendedproperty @name=N'MS_Description', @value=N'可信产品稳定编码', @level0type=N'SCHEMA', @level0name=N'dbo', @level1type=N'TABLE', @level1name=N'fn_points_grant_request', @level2type=N'COLUMN', @level2name=N'ProductCode';
IF NOT EXISTS (SELECT 1 FROM sys.extended_properties WHERE major_id = OBJECT_ID(N'dbo.fn_points_grant_request') AND minor_id = COLUMNPROPERTY(OBJECT_ID(N'dbo.fn_points_grant_request'), N'ProgramId', 'ColumnId') AND name = N'MS_Description')
    EXEC sys.sp_addextendedproperty @name=N'MS_Description', @value=N'积分所属计划标识', @level0type=N'SCHEMA', @level0name=N'dbo', @level1type=N'TABLE', @level1name=N'fn_points_grant_request', @level2type=N'COLUMN', @level2name=N'ProgramId';
IF NOT EXISTS (SELECT 1 FROM sys.extended_properties WHERE major_id = OBJECT_ID(N'dbo.fn_points_grant_request') AND minor_id = COLUMNPROPERTY(OBJECT_ID(N'dbo.fn_points_grant_request'), N'UserId', 'ColumnId') AND name = N'MS_Description')
    EXEC sys.sp_addextendedproperty @name=N'MS_Description', @value=N'个人钱包所属账号', @level0type=N'SCHEMA', @level0name=N'dbo', @level1type=N'TABLE', @level1name=N'fn_points_grant_request', @level2type=N'COLUMN', @level2name=N'UserId';
IF NOT EXISTS (SELECT 1 FROM sys.extended_properties WHERE major_id = OBJECT_ID(N'dbo.fn_points_grant_request') AND minor_id = COLUMNPROPERTY(OBJECT_ID(N'dbo.fn_points_grant_request'), N'RequestId', 'ColumnId') AND name = N'MS_Description')
    EXEC sys.sp_addextendedproperty @name=N'MS_Description', @value=N'业务操作幂等键', @level0type=N'SCHEMA', @level0name=N'dbo', @level1type=N'TABLE', @level1name=N'fn_points_grant_request', @level2type=N'COLUMN', @level2name=N'RequestId';
IF NOT EXISTS (SELECT 1 FROM sys.extended_properties WHERE major_id = OBJECT_ID(N'dbo.fn_points_grant_request') AND minor_id = COLUMNPROPERTY(OBJECT_ID(N'dbo.fn_points_grant_request'), N'OperationKind', 'ColumnId') AND name = N'MS_Description')
    EXEC sys.sp_addextendedproperty @name=N'MS_Description', @value=N'发放或更正操作类型', @level0type=N'SCHEMA', @level0name=N'dbo', @level1type=N'TABLE', @level1name=N'fn_points_grant_request', @level2type=N'COLUMN', @level2name=N'OperationKind';
IF NOT EXISTS (SELECT 1 FROM sys.extended_properties WHERE major_id = OBJECT_ID(N'dbo.fn_points_grant_request') AND minor_id = COLUMNPROPERTY(OBJECT_ID(N'dbo.fn_points_grant_request'), N'OriginalId', 'ColumnId') AND name = N'MS_Description')
    EXEC sys.sp_addextendedproperty @name=N'MS_Description', @value=N'纠正时关联原奖励', @level0type=N'SCHEMA', @level0name=N'dbo', @level1type=N'TABLE', @level1name=N'fn_points_grant_request', @level2type=N'COLUMN', @level2name=N'OriginalId';
IF NOT EXISTS (SELECT 1 FROM sys.extended_properties WHERE major_id = OBJECT_ID(N'dbo.fn_points_grant_request') AND minor_id = COLUMNPROPERTY(OBJECT_ID(N'dbo.fn_points_grant_request'), N'Amount', 'ColumnId') AND name = N'MS_Description')
    EXEC sys.sp_addextendedproperty @name=N'MS_Description', @value=N'申请积分值', @level0type=N'SCHEMA', @level0name=N'dbo', @level1type=N'TABLE', @level1name=N'fn_points_grant_request', @level2type=N'COLUMN', @level2name=N'Amount';
IF NOT EXISTS (SELECT 1 FROM sys.extended_properties WHERE major_id = OBJECT_ID(N'dbo.fn_points_grant_request') AND minor_id = COLUMNPROPERTY(OBJECT_ID(N'dbo.fn_points_grant_request'), N'Reason', 'ColumnId') AND name = N'MS_Description')
    EXEC sys.sp_addextendedproperty @name=N'MS_Description', @value=N'业务凭证说明', @level0type=N'SCHEMA', @level0name=N'dbo', @level1type=N'TABLE', @level1name=N'fn_points_grant_request', @level2type=N'COLUMN', @level2name=N'Reason';
IF NOT EXISTS (SELECT 1 FROM sys.extended_properties WHERE major_id = OBJECT_ID(N'dbo.fn_points_grant_request') AND minor_id = COLUMNPROPERTY(OBJECT_ID(N'dbo.fn_points_grant_request'), N'CreatedById', 'ColumnId') AND name = N'MS_Description')
    EXEC sys.sp_addextendedproperty @name=N'MS_Description', @value=N'经办人账号', @level0type=N'SCHEMA', @level0name=N'dbo', @level1type=N'TABLE', @level1name=N'fn_points_grant_request', @level2type=N'COLUMN', @level2name=N'CreatedById';
IF NOT EXISTS (SELECT 1 FROM sys.extended_properties WHERE major_id = OBJECT_ID(N'dbo.fn_points_grant_request') AND minor_id = COLUMNPROPERTY(OBJECT_ID(N'dbo.fn_points_grant_request'), N'ApprovedById', 'ColumnId') AND name = N'MS_Description')
    EXEC sys.sp_addextendedproperty @name=N'MS_Description', @value=N'独立复核人账号', @level0type=N'SCHEMA', @level0name=N'dbo', @level1type=N'TABLE', @level1name=N'fn_points_grant_request', @level2type=N'COLUMN', @level2name=N'ApprovedById';
IF NOT EXISTS (SELECT 1 FROM sys.extended_properties WHERE major_id = OBJECT_ID(N'dbo.fn_points_grant_request') AND minor_id = COLUMNPROPERTY(OBJECT_ID(N'dbo.fn_points_grant_request'), N'Status', 'ColumnId') AND name = N'MS_Description')
    EXEC sys.sp_addextendedproperty @name=N'MS_Description', @value=N'当前处理状态', @level0type=N'SCHEMA', @level0name=N'dbo', @level1type=N'TABLE', @level1name=N'fn_points_grant_request', @level2type=N'COLUMN', @level2name=N'Status';
IF NOT EXISTS (SELECT 1 FROM sys.extended_properties WHERE major_id = OBJECT_ID(N'dbo.fn_points_grant_request') AND minor_id = COLUMNPROPERTY(OBJECT_ID(N'dbo.fn_points_grant_request'), N'AdmissionVersion', 'ColumnId') AND name = N'MS_Description')
    EXEC sys.sp_addextendedproperty @name=N'MS_Description', @value=N'受理时的产品授权版本', @level0type=N'SCHEMA', @level0name=N'dbo', @level1type=N'TABLE', @level1name=N'fn_points_grant_request', @level2type=N'COLUMN', @level2name=N'AdmissionVersion';
IF NOT EXISTS (SELECT 1 FROM sys.extended_properties WHERE major_id = OBJECT_ID(N'dbo.fn_points_grant_request') AND minor_id = COLUMNPROPERTY(OBJECT_ID(N'dbo.fn_points_grant_request'), N'CreatedAtUtc', 'ColumnId') AND name = N'MS_Description')
    EXEC sys.sp_addextendedproperty @name=N'MS_Description', @value=N'受理时间（UTC）', @level0type=N'SCHEMA', @level0name=N'dbo', @level1type=N'TABLE', @level1name=N'fn_points_grant_request', @level2type=N'COLUMN', @level2name=N'CreatedAtUtc';
IF NOT EXISTS (SELECT 1 FROM sys.extended_properties WHERE major_id = OBJECT_ID(N'dbo.fn_points_grant_request') AND minor_id = COLUMNPROPERTY(OBJECT_ID(N'dbo.fn_points_grant_request'), N'DecisionAtUtc', 'ColumnId') AND name = N'MS_Description')
    EXEC sys.sp_addextendedproperty @name=N'MS_Description', @value=N'审核时间（UTC）', @level0type=N'SCHEMA', @level0name=N'dbo', @level1type=N'TABLE', @level1name=N'fn_points_grant_request', @level2type=N'COLUMN', @level2name=N'DecisionAtUtc';
IF OBJECT_ID(N'dbo.fn_points_batch', N'U') IS NULL
BEGIN
CREATE TABLE fn_points_batch (
    Id uniqueidentifier NOT NULL,
    TenantId uniqueidentifier NOT NULL,
    ProductCode nvarchar(48) NOT NULL,
    ProgramId uniqueidentifier NOT NULL,
    UserId uniqueidentifier NOT NULL,
    GrantId uniqueidentifier NOT NULL,
    Remaining bigint NOT NULL,
    ExpiresAtUtc datetimeoffset(6) NOT NULL,
    CONSTRAINT PK_fn_points_batch PRIMARY KEY CLUSTERED (Id),
    CONSTRAINT UX_fn_points_batch_TenantId_GrantId UNIQUE (TenantId, GrantId)
);
END;
IF NOT EXISTS (SELECT 1 FROM sys.extended_properties WHERE major_id = OBJECT_ID(N'dbo.fn_points_batch') AND minor_id = 0 AND name = N'MS_Description')
    EXEC sys.sp_addextendedproperty @name=N'MS_Description', @value=N'逐笔奖励到期与冲正分摊', @level0type=N'SCHEMA', @level0name=N'dbo', @level1type=N'TABLE', @level1name=N'fn_points_batch';
IF NOT EXISTS (SELECT 1 FROM sys.extended_properties WHERE major_id = OBJECT_ID(N'dbo.fn_points_batch') AND minor_id = COLUMNPROPERTY(OBJECT_ID(N'dbo.fn_points_batch'), N'Id', 'ColumnId') AND name = N'MS_Description')
    EXEC sys.sp_addextendedproperty @name=N'MS_Description', @value=N'应用生成的逻辑主键', @level0type=N'SCHEMA', @level0name=N'dbo', @level1type=N'TABLE', @level1name=N'fn_points_batch', @level2type=N'COLUMN', @level2name=N'Id';
IF NOT EXISTS (SELECT 1 FROM sys.extended_properties WHERE major_id = OBJECT_ID(N'dbo.fn_points_batch') AND minor_id = COLUMNPROPERTY(OBJECT_ID(N'dbo.fn_points_batch'), N'TenantId', 'ColumnId') AND name = N'MS_Description')
    EXEC sys.sp_addextendedproperty @name=N'MS_Description', @value=N'运营租户标识', @level0type=N'SCHEMA', @level0name=N'dbo', @level1type=N'TABLE', @level1name=N'fn_points_batch', @level2type=N'COLUMN', @level2name=N'TenantId';
IF NOT EXISTS (SELECT 1 FROM sys.extended_properties WHERE major_id = OBJECT_ID(N'dbo.fn_points_batch') AND minor_id = COLUMNPROPERTY(OBJECT_ID(N'dbo.fn_points_batch'), N'ProductCode', 'ColumnId') AND name = N'MS_Description')
    EXEC sys.sp_addextendedproperty @name=N'MS_Description', @value=N'可信产品稳定编码', @level0type=N'SCHEMA', @level0name=N'dbo', @level1type=N'TABLE', @level1name=N'fn_points_batch', @level2type=N'COLUMN', @level2name=N'ProductCode';
IF NOT EXISTS (SELECT 1 FROM sys.extended_properties WHERE major_id = OBJECT_ID(N'dbo.fn_points_batch') AND minor_id = COLUMNPROPERTY(OBJECT_ID(N'dbo.fn_points_batch'), N'ProgramId', 'ColumnId') AND name = N'MS_Description')
    EXEC sys.sp_addextendedproperty @name=N'MS_Description', @value=N'积分所属计划标识', @level0type=N'SCHEMA', @level0name=N'dbo', @level1type=N'TABLE', @level1name=N'fn_points_batch', @level2type=N'COLUMN', @level2name=N'ProgramId';
IF NOT EXISTS (SELECT 1 FROM sys.extended_properties WHERE major_id = OBJECT_ID(N'dbo.fn_points_batch') AND minor_id = COLUMNPROPERTY(OBJECT_ID(N'dbo.fn_points_batch'), N'UserId', 'ColumnId') AND name = N'MS_Description')
    EXEC sys.sp_addextendedproperty @name=N'MS_Description', @value=N'个人钱包所属账号', @level0type=N'SCHEMA', @level0name=N'dbo', @level1type=N'TABLE', @level1name=N'fn_points_batch', @level2type=N'COLUMN', @level2name=N'UserId';
IF NOT EXISTS (SELECT 1 FROM sys.extended_properties WHERE major_id = OBJECT_ID(N'dbo.fn_points_batch') AND minor_id = COLUMNPROPERTY(OBJECT_ID(N'dbo.fn_points_batch'), N'GrantId', 'ColumnId') AND name = N'MS_Description')
    EXEC sys.sp_addextendedproperty @name=N'MS_Description', @value=N'关联奖励申请', @level0type=N'SCHEMA', @level0name=N'dbo', @level1type=N'TABLE', @level1name=N'fn_points_batch', @level2type=N'COLUMN', @level2name=N'GrantId';
IF NOT EXISTS (SELECT 1 FROM sys.extended_properties WHERE major_id = OBJECT_ID(N'dbo.fn_points_batch') AND minor_id = COLUMNPROPERTY(OBJECT_ID(N'dbo.fn_points_batch'), N'Remaining', 'ColumnId') AND name = N'MS_Description')
    EXEC sys.sp_addextendedproperty @name=N'MS_Description', @value=N'批次未过期且未撤销的账面余量', @level0type=N'SCHEMA', @level0name=N'dbo', @level1type=N'TABLE', @level1name=N'fn_points_batch', @level2type=N'COLUMN', @level2name=N'Remaining';
IF NOT EXISTS (SELECT 1 FROM sys.extended_properties WHERE major_id = OBJECT_ID(N'dbo.fn_points_batch') AND minor_id = COLUMNPROPERTY(OBJECT_ID(N'dbo.fn_points_batch'), N'ExpiresAtUtc', 'ColumnId') AND name = N'MS_Description')
    EXEC sys.sp_addextendedproperty @name=N'MS_Description', @value=N'批次不可再使用的起始时间（UTC）', @level0type=N'SCHEMA', @level0name=N'dbo', @level1type=N'TABLE', @level1name=N'fn_points_batch', @level2type=N'COLUMN', @level2name=N'ExpiresAtUtc';
IF OBJECT_ID(N'dbo.fn_points_ledger', N'U') IS NULL
BEGIN
CREATE TABLE fn_points_ledger (
    Id uniqueidentifier NOT NULL,
    TenantId uniqueidentifier NOT NULL,
    ProductCode nvarchar(48) NOT NULL,
    ProgramId uniqueidentifier NOT NULL,
    UserId uniqueidentifier NOT NULL,
    AccountId uniqueidentifier NOT NULL,
    SequenceNo bigint NOT NULL,
    ActionId uniqueidentifier NOT NULL,
    ActorId uniqueidentifier NULL,
    EntryKind nvarchar(24) NOT NULL,
    AvailableDelta bigint NOT NULL,
    PendingDelta bigint NOT NULL,
    CreatedAtUtc datetimeoffset(6) NOT NULL,
    CONSTRAINT PK_fn_points_ledger PRIMARY KEY NONCLUSTERED (Id),
    CONSTRAINT UX_fn_points_ledger_TenantId_AccountId_SequenceNo UNIQUE CLUSTERED (TenantId, AccountId, SequenceNo)
);
END;
IF NOT EXISTS (SELECT 1 FROM sys.extended_properties WHERE major_id = OBJECT_ID(N'dbo.fn_points_ledger') AND minor_id = 0 AND name = N'MS_Description')
    EXEC sys.sp_addextendedproperty @name=N'MS_Description', @value=N'按钱包序号重放的追加式积分流水', @level0type=N'SCHEMA', @level0name=N'dbo', @level1type=N'TABLE', @level1name=N'fn_points_ledger';
IF NOT EXISTS (SELECT 1 FROM sys.extended_properties WHERE major_id = OBJECT_ID(N'dbo.fn_points_ledger') AND minor_id = COLUMNPROPERTY(OBJECT_ID(N'dbo.fn_points_ledger'), N'Id', 'ColumnId') AND name = N'MS_Description')
    EXEC sys.sp_addextendedproperty @name=N'MS_Description', @value=N'应用生成的逻辑主键', @level0type=N'SCHEMA', @level0name=N'dbo', @level1type=N'TABLE', @level1name=N'fn_points_ledger', @level2type=N'COLUMN', @level2name=N'Id';
IF NOT EXISTS (SELECT 1 FROM sys.extended_properties WHERE major_id = OBJECT_ID(N'dbo.fn_points_ledger') AND minor_id = COLUMNPROPERTY(OBJECT_ID(N'dbo.fn_points_ledger'), N'TenantId', 'ColumnId') AND name = N'MS_Description')
    EXEC sys.sp_addextendedproperty @name=N'MS_Description', @value=N'运营租户标识', @level0type=N'SCHEMA', @level0name=N'dbo', @level1type=N'TABLE', @level1name=N'fn_points_ledger', @level2type=N'COLUMN', @level2name=N'TenantId';
IF NOT EXISTS (SELECT 1 FROM sys.extended_properties WHERE major_id = OBJECT_ID(N'dbo.fn_points_ledger') AND minor_id = COLUMNPROPERTY(OBJECT_ID(N'dbo.fn_points_ledger'), N'ProductCode', 'ColumnId') AND name = N'MS_Description')
    EXEC sys.sp_addextendedproperty @name=N'MS_Description', @value=N'可信产品稳定编码', @level0type=N'SCHEMA', @level0name=N'dbo', @level1type=N'TABLE', @level1name=N'fn_points_ledger', @level2type=N'COLUMN', @level2name=N'ProductCode';
IF NOT EXISTS (SELECT 1 FROM sys.extended_properties WHERE major_id = OBJECT_ID(N'dbo.fn_points_ledger') AND minor_id = COLUMNPROPERTY(OBJECT_ID(N'dbo.fn_points_ledger'), N'ProgramId', 'ColumnId') AND name = N'MS_Description')
    EXEC sys.sp_addextendedproperty @name=N'MS_Description', @value=N'积分所属计划标识', @level0type=N'SCHEMA', @level0name=N'dbo', @level1type=N'TABLE', @level1name=N'fn_points_ledger', @level2type=N'COLUMN', @level2name=N'ProgramId';
IF NOT EXISTS (SELECT 1 FROM sys.extended_properties WHERE major_id = OBJECT_ID(N'dbo.fn_points_ledger') AND minor_id = COLUMNPROPERTY(OBJECT_ID(N'dbo.fn_points_ledger'), N'UserId', 'ColumnId') AND name = N'MS_Description')
    EXEC sys.sp_addextendedproperty @name=N'MS_Description', @value=N'个人钱包所属账号', @level0type=N'SCHEMA', @level0name=N'dbo', @level1type=N'TABLE', @level1name=N'fn_points_ledger', @level2type=N'COLUMN', @level2name=N'UserId';
IF NOT EXISTS (SELECT 1 FROM sys.extended_properties WHERE major_id = OBJECT_ID(N'dbo.fn_points_ledger') AND minor_id = COLUMNPROPERTY(OBJECT_ID(N'dbo.fn_points_ledger'), N'AccountId', 'ColumnId') AND name = N'MS_Description')
    EXEC sys.sp_addextendedproperty @name=N'MS_Description', @value=N'关联原钱包', @level0type=N'SCHEMA', @level0name=N'dbo', @level1type=N'TABLE', @level1name=N'fn_points_ledger', @level2type=N'COLUMN', @level2name=N'AccountId';
IF NOT EXISTS (SELECT 1 FROM sys.extended_properties WHERE major_id = OBJECT_ID(N'dbo.fn_points_ledger') AND minor_id = COLUMNPROPERTY(OBJECT_ID(N'dbo.fn_points_ledger'), N'SequenceNo', 'ColumnId') AND name = N'MS_Description')
    EXEC sys.sp_addextendedproperty @name=N'MS_Description', @value=N'钱包内连续流水序号', @level0type=N'SCHEMA', @level0name=N'dbo', @level1type=N'TABLE', @level1name=N'fn_points_ledger', @level2type=N'COLUMN', @level2name=N'SequenceNo';
IF NOT EXISTS (SELECT 1 FROM sys.extended_properties WHERE major_id = OBJECT_ID(N'dbo.fn_points_ledger') AND minor_id = COLUMNPROPERTY(OBJECT_ID(N'dbo.fn_points_ledger'), N'ActionId', 'ColumnId') AND name = N'MS_Description')
    EXEC sys.sp_addextendedproperty @name=N'MS_Description', @value=N'对应业务操作标识', @level0type=N'SCHEMA', @level0name=N'dbo', @level1type=N'TABLE', @level1name=N'fn_points_ledger', @level2type=N'COLUMN', @level2name=N'ActionId';
IF NOT EXISTS (SELECT 1 FROM sys.extended_properties WHERE major_id = OBJECT_ID(N'dbo.fn_points_ledger') AND minor_id = COLUMNPROPERTY(OBJECT_ID(N'dbo.fn_points_ledger'), N'ActorId', 'ColumnId') AND name = N'MS_Description')
    EXEC sys.sp_addextendedproperty @name=N'MS_Description', @value=N'经办或复核人，系统到期为空', @level0type=N'SCHEMA', @level0name=N'dbo', @level1type=N'TABLE', @level1name=N'fn_points_ledger', @level2type=N'COLUMN', @level2name=N'ActorId';
IF NOT EXISTS (SELECT 1 FROM sys.extended_properties WHERE major_id = OBJECT_ID(N'dbo.fn_points_ledger') AND minor_id = COLUMNPROPERTY(OBJECT_ID(N'dbo.fn_points_ledger'), N'EntryKind', 'ColumnId') AND name = N'MS_Description')
    EXEC sys.sp_addextendedproperty @name=N'MS_Description', @value=N'账本记账原因', @level0type=N'SCHEMA', @level0name=N'dbo', @level1type=N'TABLE', @level1name=N'fn_points_ledger', @level2type=N'COLUMN', @level2name=N'EntryKind';
IF NOT EXISTS (SELECT 1 FROM sys.extended_properties WHERE major_id = OBJECT_ID(N'dbo.fn_points_ledger') AND minor_id = COLUMNPROPERTY(OBJECT_ID(N'dbo.fn_points_ledger'), N'AvailableDelta', 'ColumnId') AND name = N'MS_Description')
    EXEC sys.sp_addextendedproperty @name=N'MS_Description', @value=N'可用积分变动量', @level0type=N'SCHEMA', @level0name=N'dbo', @level1type=N'TABLE', @level1name=N'fn_points_ledger', @level2type=N'COLUMN', @level2name=N'AvailableDelta';
IF NOT EXISTS (SELECT 1 FROM sys.extended_properties WHERE major_id = OBJECT_ID(N'dbo.fn_points_ledger') AND minor_id = COLUMNPROPERTY(OBJECT_ID(N'dbo.fn_points_ledger'), N'PendingDelta', 'ColumnId') AND name = N'MS_Description')
    EXEC sys.sp_addextendedproperty @name=N'MS_Description', @value=N'待生效积分变动量', @level0type=N'SCHEMA', @level0name=N'dbo', @level1type=N'TABLE', @level1name=N'fn_points_ledger', @level2type=N'COLUMN', @level2name=N'PendingDelta';
IF NOT EXISTS (SELECT 1 FROM sys.extended_properties WHERE major_id = OBJECT_ID(N'dbo.fn_points_ledger') AND minor_id = COLUMNPROPERTY(OBJECT_ID(N'dbo.fn_points_ledger'), N'CreatedAtUtc', 'ColumnId') AND name = N'MS_Description')
    EXEC sys.sp_addextendedproperty @name=N'MS_Description', @value=N'受理时间（UTC）', @level0type=N'SCHEMA', @level0name=N'dbo', @level1type=N'TABLE', @level1name=N'fn_points_ledger', @level2type=N'COLUMN', @level2name=N'CreatedAtUtc';
IF NOT EXISTS (SELECT 1 FROM sys.indexes WHERE object_id = OBJECT_ID(N'dbo.fn_points_grant_request') AND name = N'IX_fn_points_grant_request_TenantId_ProgramId_Status_Cr_e51c4329')
    CREATE INDEX IX_fn_points_grant_request_TenantId_ProgramId_Status_Cr_e51c4329 ON fn_points_grant_request (TenantId, ProgramId, Status, CreatedAtUtc);
IF NOT EXISTS (SELECT 1 FROM sys.indexes WHERE object_id = OBJECT_ID(N'dbo.fn_points_batch') AND name = N'IX_fn_points_batch_TenantId_ProductCode_ExpiresAtUtc_Id')
    CREATE INDEX IX_fn_points_batch_TenantId_ProductCode_ExpiresAtUtc_Id ON fn_points_batch (TenantId, ProductCode, ExpiresAtUtc, Id);
IF NOT EXISTS (SELECT 1 FROM sys.indexes WHERE object_id = OBJECT_ID(N'dbo.fn_points_batch') AND name = N'IX_fn_points_batch_TenantId_ProgramId_UserId_ExpiresAtUtc')
    CREATE INDEX IX_fn_points_batch_TenantId_ProgramId_UserId_ExpiresAtUtc ON fn_points_batch (TenantId, ProgramId, UserId, ExpiresAtUtc);
IF NOT EXISTS (SELECT 1 FROM sys.indexes WHERE object_id = OBJECT_ID(N'dbo.fn_points_ledger') AND name = N'IX_fn_points_ledger_TenantId_ProgramId_UserId_SequenceNo')
    CREATE INDEX IX_fn_points_ledger_TenantId_ProgramId_UserId_SequenceNo ON fn_points_ledger (TenantId, ProgramId, UserId, SequenceNo);
