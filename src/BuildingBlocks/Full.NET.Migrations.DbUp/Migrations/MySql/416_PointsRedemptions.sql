-- 416：数字兑换原单、批次分摊和结算证据。升级前账本没有冻结积分。
CREATE TABLE IF NOT EXISTS fn_points_hold (
    Id binary(16) NOT NULL COMMENT '应用生成的逻辑主键',
    TenantId binary(16) NOT NULL COMMENT '运营租户标识',
    ProductCode varchar(48) NOT NULL COMMENT '可信产品稳定编码',
    ProgramId binary(16) NOT NULL COMMENT '积分所属计划标识',
    UserId binary(16) NOT NULL COMMENT '个人钱包所属账号',
    OrderId binary(16) NOT NULL COMMENT '原商城订单标识',
    Amount bigint NOT NULL COMMENT '订单冻结积分总额',
    Status varchar(24) NOT NULL COMMENT '冻结受理与最终处置状态',
    CreatedAtUtc datetime(6) NOT NULL COMMENT '受理时间（UTC）',
    CONSTRAINT PK_fn_points_hold PRIMARY KEY (Id),
    CONSTRAINT UX_fn_points_hold_TenantId_ProductCode_OrderId UNIQUE (TenantId, ProductCode, OrderId)
) COMMENT='按商城订单唯一的积分冻结与结算状态' ENGINE=InnoDB DEFAULT CHARSET=utf8mb4;
CREATE TABLE IF NOT EXISTS fn_points_allocation (
    Id binary(16) NOT NULL COMMENT '应用生成的逻辑主键',
    TenantId binary(16) NOT NULL COMMENT '运营租户标识',
    ProductCode varchar(48) NOT NULL COMMENT '可信产品稳定编码',
    HoldId binary(16) NOT NULL COMMENT '原冻结标识',
    BatchId binary(16) NOT NULL COMMENT '原奖励批次标识',
    Amount bigint NOT NULL COMMENT '该批次被占用的积分',
    CONSTRAINT PK_fn_points_allocation PRIMARY KEY (Id),
    CONSTRAINT UX_fn_points_allocation_TenantId_HoldId_BatchId UNIQUE (TenantId, HoldId, BatchId)
) COMMENT='冻结时按原奖励批次确定的积分分摊' ENGINE=InnoDB DEFAULT CHARSET=utf8mb4;
CREATE TABLE IF NOT EXISTS fn_points_proof (
    Id binary(16) NOT NULL COMMENT '应用生成的逻辑主键',
    TenantId binary(16) NOT NULL COMMENT '运营租户标识',
    ProductCode varchar(48) NOT NULL COMMENT '可信产品稳定编码',
    HoldId binary(16) NOT NULL COMMENT '原冻结标识',
    EvidenceId binary(16) NOT NULL COMMENT '履约结论或独立售后单标识',
    Kind varchar(24) NOT NULL COMMENT '确认、释放或退分',
    CreatedAtUtc datetime(6) NOT NULL COMMENT '处置时间（UTC）',
    CONSTRAINT PK_fn_points_proof PRIMARY KEY (Id),
    CONSTRAINT UX_fn_points_proof_TenantId_ProductCode_EvidenceId UNIQUE (TenantId, ProductCode, EvidenceId),
    CONSTRAINT UX_fn_points_proof_TenantId_HoldId_Kind UNIQUE (TenantId, HoldId, Kind)
) COMMENT='积分结算与售后使用的唯一业务凭证' ENGINE=InnoDB DEFAULT CHARSET=utf8mb4;
DROP PROCEDURE IF EXISTS fn_points_add_frozen;
DELIMITER $$
CREATE PROCEDURE fn_points_add_frozen()
BEGIN
    IF NOT EXISTS (SELECT 1 FROM information_schema.COLUMNS
        WHERE TABLE_SCHEMA = DATABASE() AND TABLE_NAME = 'fn_points_account' AND COLUMN_NAME = 'Frozen') THEN
        ALTER TABLE fn_points_account ADD COLUMN Frozen bigint DEFAULT 0 NOT NULL COMMENT '未结订单冻结积分';
    END IF;
    IF NOT EXISTS (SELECT 1 FROM information_schema.COLUMNS
        WHERE TABLE_SCHEMA = DATABASE() AND TABLE_NAME = 'fn_points_ledger' AND COLUMN_NAME = 'FrozenDelta') THEN
        ALTER TABLE fn_points_ledger ADD COLUMN FrozenDelta bigint DEFAULT 0 NOT NULL COMMENT '冻结积分变动量';
    END IF;
    IF NOT EXISTS (SELECT 1 FROM information_schema.COLUMNS
        WHERE TABLE_SCHEMA = DATABASE() AND TABLE_NAME = 'fn_points_ledger' AND COLUMN_NAME = 'ExpiredAmount') THEN
        ALTER TABLE fn_points_ledger ADD COLUMN ExpiredAmount bigint DEFAULT 0 NOT NULL COMMENT '本次处置计入过期的积分';
    END IF;
END$$
DELIMITER ;
CALL fn_points_add_frozen();
DROP PROCEDURE IF EXISTS fn_points_add_frozen;
