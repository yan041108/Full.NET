-- 400：计划审批、钱包、唯一申请、奖励批次和追加流水由积分模块独占。
CREATE TABLE IF NOT EXISTS fn_points_program (
    Id uuid NOT NULL,
    TenantId uuid NOT NULL,
    ProductCode varchar(48) NOT NULL,
    SlotId uuid NOT NULL,
    RequestId uuid NOT NULL,
    CreatedById uuid NOT NULL,
    ApprovedById uuid NULL,
    BudgetLimit bigint NOT NULL,
    Reserved bigint NOT NULL,
    Issued bigint NOT NULL,
    ValidDays integer NOT NULL,
    Status varchar(24) NOT NULL,
    AdmissionVersion integer NOT NULL,
    Version integer NOT NULL,
    CreatedAtUtc timestamptz(6) NOT NULL,
    CONSTRAINT PK_fn_points_program PRIMARY KEY (Id),
    CONSTRAINT UX_fn_points_program_TenantId_ProductCode_SlotId UNIQUE (TenantId, ProductCode, SlotId),
    CONSTRAINT UX_fn_points_program_TenantId_ProductCode_RequestId UNIQUE (TenantId, ProductCode, RequestId)
);
COMMENT ON TABLE fn_points_program IS '计划及审批预算';
COMMENT ON COLUMN fn_points_program.Id IS '应用生成的逻辑主键';
COMMENT ON COLUMN fn_points_program.TenantId IS '运营租户标识';
COMMENT ON COLUMN fn_points_program.ProductCode IS '可信产品稳定编码';
COMMENT ON COLUMN fn_points_program.SlotId IS '生效或暂停时使用租户标识，其余使用计划标识';
COMMENT ON COLUMN fn_points_program.RequestId IS '业务操作幂等键';
COMMENT ON COLUMN fn_points_program.CreatedById IS '经办人账号';
COMMENT ON COLUMN fn_points_program.ApprovedById IS '独立复核人账号';
COMMENT ON COLUMN fn_points_program.BudgetLimit IS '审批预算上限（分）';
COMMENT ON COLUMN fn_points_program.Reserved IS '待复核预占积分';
COMMENT ON COLUMN fn_points_program.Issued IS '已核销预算积分';
COMMENT ON COLUMN fn_points_program.ValidDays IS '核准后的有效天数';
COMMENT ON COLUMN fn_points_program.Status IS '当前处理状态';
COMMENT ON COLUMN fn_points_program.AdmissionVersion IS '受理时的产品授权版本';
COMMENT ON COLUMN fn_points_program.Version IS '乐观并发版本';
COMMENT ON COLUMN fn_points_program.CreatedAtUtc IS '受理时间（UTC）';
CREATE TABLE IF NOT EXISTS fn_points_account (
    Id uuid NOT NULL,
    TenantId uuid NOT NULL,
    ProductCode varchar(48) NOT NULL,
    ProgramId uuid NOT NULL,
    UserId uuid NOT NULL,
    Available bigint NOT NULL,
    Pending bigint NOT NULL,
    SequenceNo bigint NOT NULL,
    IsBlocked integer NOT NULL,
    Version integer NOT NULL,
    CONSTRAINT PK_fn_points_account PRIMARY KEY (Id),
    CONSTRAINT UX_fn_points_account_TenantId_ProgramId_UserId UNIQUE (TenantId, ProgramId, UserId)
);
COMMENT ON TABLE fn_points_account IS '个人积分钱包与对账状态';
COMMENT ON COLUMN fn_points_account.Id IS '应用生成的逻辑主键';
COMMENT ON COLUMN fn_points_account.TenantId IS '运营租户标识';
COMMENT ON COLUMN fn_points_account.ProductCode IS '可信产品稳定编码';
COMMENT ON COLUMN fn_points_account.ProgramId IS '积分所属计划标识';
COMMENT ON COLUMN fn_points_account.UserId IS '个人钱包所属账号';
COMMENT ON COLUMN fn_points_account.Available IS '账面可用积分，消费前另扣未扫描到期额';
COMMENT ON COLUMN fn_points_account.Pending IS '待复核积分';
COMMENT ON COLUMN fn_points_account.SequenceNo IS '钱包内连续流水序号';
COMMENT ON COLUMN fn_points_account.IsBlocked IS '账实差异冻结标志';
COMMENT ON COLUMN fn_points_account.Version IS '乐观并发版本';
CREATE TABLE IF NOT EXISTS fn_points_grant_request (
    Id uuid NOT NULL,
    TenantId uuid NOT NULL,
    ProductCode varchar(48) NOT NULL,
    ProgramId uuid NOT NULL,
    UserId uuid NOT NULL,
    RequestId uuid NOT NULL,
    OperationKind varchar(24) NOT NULL,
    OriginalId uuid NULL,
    Amount bigint NOT NULL,
    Reason varchar(160) NOT NULL,
    CreatedById uuid NOT NULL,
    ApprovedById uuid NULL,
    Status varchar(24) NOT NULL,
    AdmissionVersion integer NOT NULL,
    CreatedAtUtc timestamptz(6) NOT NULL,
    DecisionAtUtc timestamptz(6) NULL,
    CONSTRAINT PK_fn_points_grant_request PRIMARY KEY (Id),
    CONSTRAINT UX_fn_points_grant_request_TenantId_ProgramId_RequestId UNIQUE (TenantId, ProgramId, RequestId)
);
COMMENT ON TABLE fn_points_grant_request IS '积分发放与更正的不可变申请及复核结论';
COMMENT ON COLUMN fn_points_grant_request.Id IS '应用生成的逻辑主键';
COMMENT ON COLUMN fn_points_grant_request.TenantId IS '运营租户标识';
COMMENT ON COLUMN fn_points_grant_request.ProductCode IS '可信产品稳定编码';
COMMENT ON COLUMN fn_points_grant_request.ProgramId IS '积分所属计划标识';
COMMENT ON COLUMN fn_points_grant_request.UserId IS '个人钱包所属账号';
COMMENT ON COLUMN fn_points_grant_request.RequestId IS '业务操作幂等键';
COMMENT ON COLUMN fn_points_grant_request.OperationKind IS '发放或更正操作类型';
COMMENT ON COLUMN fn_points_grant_request.OriginalId IS '纠正时关联原奖励';
COMMENT ON COLUMN fn_points_grant_request.Amount IS '申请积分值';
COMMENT ON COLUMN fn_points_grant_request.Reason IS '业务凭证说明';
COMMENT ON COLUMN fn_points_grant_request.CreatedById IS '经办人账号';
COMMENT ON COLUMN fn_points_grant_request.ApprovedById IS '独立复核人账号';
COMMENT ON COLUMN fn_points_grant_request.Status IS '当前处理状态';
COMMENT ON COLUMN fn_points_grant_request.AdmissionVersion IS '受理时的产品授权版本';
COMMENT ON COLUMN fn_points_grant_request.CreatedAtUtc IS '受理时间（UTC）';
COMMENT ON COLUMN fn_points_grant_request.DecisionAtUtc IS '审核时间（UTC）';
CREATE TABLE IF NOT EXISTS fn_points_batch (
    Id uuid NOT NULL,
    TenantId uuid NOT NULL,
    ProductCode varchar(48) NOT NULL,
    ProgramId uuid NOT NULL,
    UserId uuid NOT NULL,
    GrantId uuid NOT NULL,
    Remaining bigint NOT NULL,
    ExpiresAtUtc timestamptz(6) NOT NULL,
    CONSTRAINT PK_fn_points_batch PRIMARY KEY (Id),
    CONSTRAINT UX_fn_points_batch_TenantId_GrantId UNIQUE (TenantId, GrantId)
);
COMMENT ON TABLE fn_points_batch IS '逐笔奖励到期与冲正分摊';
COMMENT ON COLUMN fn_points_batch.Id IS '应用生成的逻辑主键';
COMMENT ON COLUMN fn_points_batch.TenantId IS '运营租户标识';
COMMENT ON COLUMN fn_points_batch.ProductCode IS '可信产品稳定编码';
COMMENT ON COLUMN fn_points_batch.ProgramId IS '积分所属计划标识';
COMMENT ON COLUMN fn_points_batch.UserId IS '个人钱包所属账号';
COMMENT ON COLUMN fn_points_batch.GrantId IS '关联奖励申请';
COMMENT ON COLUMN fn_points_batch.Remaining IS '批次未过期且未撤销的账面余量';
COMMENT ON COLUMN fn_points_batch.ExpiresAtUtc IS '批次不可再使用的起始时间（UTC）';
CREATE TABLE IF NOT EXISTS fn_points_ledger (
    Id uuid NOT NULL,
    TenantId uuid NOT NULL,
    ProductCode varchar(48) NOT NULL,
    ProgramId uuid NOT NULL,
    UserId uuid NOT NULL,
    AccountId uuid NOT NULL,
    SequenceNo bigint NOT NULL,
    ActionId uuid NOT NULL,
    ActorId uuid NULL,
    EntryKind varchar(24) NOT NULL,
    AvailableDelta bigint NOT NULL,
    PendingDelta bigint NOT NULL,
    CreatedAtUtc timestamptz(6) NOT NULL,
    CONSTRAINT PK_fn_points_ledger PRIMARY KEY (Id),
    CONSTRAINT UX_fn_points_ledger_TenantId_AccountId_SequenceNo UNIQUE (TenantId, AccountId, SequenceNo)
);
COMMENT ON TABLE fn_points_ledger IS '按钱包序号重放的追加式积分流水';
COMMENT ON COLUMN fn_points_ledger.Id IS '应用生成的逻辑主键';
COMMENT ON COLUMN fn_points_ledger.TenantId IS '运营租户标识';
COMMENT ON COLUMN fn_points_ledger.ProductCode IS '可信产品稳定编码';
COMMENT ON COLUMN fn_points_ledger.ProgramId IS '积分所属计划标识';
COMMENT ON COLUMN fn_points_ledger.UserId IS '个人钱包所属账号';
COMMENT ON COLUMN fn_points_ledger.AccountId IS '关联原钱包';
COMMENT ON COLUMN fn_points_ledger.SequenceNo IS '钱包内连续流水序号';
COMMENT ON COLUMN fn_points_ledger.ActionId IS '对应业务操作标识';
COMMENT ON COLUMN fn_points_ledger.ActorId IS '经办或复核人，系统到期为空';
COMMENT ON COLUMN fn_points_ledger.EntryKind IS '账本记账原因';
COMMENT ON COLUMN fn_points_ledger.AvailableDelta IS '可用积分变动量';
COMMENT ON COLUMN fn_points_ledger.PendingDelta IS '待生效积分变动量';
COMMENT ON COLUMN fn_points_ledger.CreatedAtUtc IS '受理时间（UTC）';
CREATE INDEX IF NOT EXISTS IX_fn_points_grant_request_TenantId_ProgramId_Status_Cr_e51c4329 ON fn_points_grant_request (TenantId, ProgramId, Status, CreatedAtUtc);
CREATE INDEX IF NOT EXISTS IX_fn_points_batch_TenantId_ProductCode_ExpiresAtUtc_Id ON fn_points_batch (TenantId, ProductCode, ExpiresAtUtc, Id);
CREATE INDEX IF NOT EXISTS IX_fn_points_batch_TenantId_ProgramId_UserId_ExpiresAtUtc ON fn_points_batch (TenantId, ProgramId, UserId, ExpiresAtUtc);
CREATE INDEX IF NOT EXISTS IX_fn_points_ledger_TenantId_ProgramId_UserId_SequenceNo ON fn_points_ledger (TenantId, ProgramId, UserId, SequenceNo);
