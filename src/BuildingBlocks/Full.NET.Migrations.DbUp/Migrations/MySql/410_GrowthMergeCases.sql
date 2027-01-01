-- 410：工单与原件清单由增长模块同事务写入，不复制账号、参与者和钱包资料。
CREATE TABLE IF NOT EXISTS fn_growth_merge_case (
    Id binary(16) NOT NULL COMMENT '应用生成的逻辑主键',
    TenantId binary(16) NOT NULL COMMENT '运营租户标识',
    ProductCode varchar(48) NOT NULL COMMENT '可信产品稳定编码',
    AnchorId binary(16) NOT NULL COMMENT '原件集合中按应用顺序最小的奖励标识',
    ClaimCount int NOT NULL COMMENT '建单时的原件数量',
    Status varchar(24) NOT NULL COMMENT '待核查、保留原账、待账务核查或已被新单替代',
    CreatedAtUtc datetime(6) NOT NULL COMMENT '建单时间（UTC）',
    ReviewerId binary(16) NULL COMMENT '独立核查人员标识',
    ReviewedAtUtc datetime(6) NULL COMMENT '人工核查时间（UTC）',
    CONSTRAINT PK_fn_growth_merge_case PRIMARY KEY (Id),
    CONSTRAINT UX_fn_growth_merge_case_TenantId_ProductCode_AnchorId_ClaimCount UNIQUE (TenantId, ProductCode, AnchorId, ClaimCount),
    INDEX IX_fn_growth_merge_case_TenantId_ProductCode_Status_Id (TenantId, ProductCode, Status, Id)
) COMMENT='首次激活归并冲突核查工单' ENGINE=InnoDB DEFAULT CHARSET=utf8mb4;

CREATE TABLE IF NOT EXISTS fn_growth_case_item (
    Id binary(16) NOT NULL COMMENT '应用生成的逻辑主键',
    TenantId binary(16) NOT NULL COMMENT '运营租户标识',
    ProductCode varchar(48) NOT NULL COMMENT '可信产品稳定编码',
    CaseId binary(16) NOT NULL COMMENT '归并核查工单标识',
    RewardId binary(16) NOT NULL COMMENT '首次激活奖励原件标识',
    CONSTRAINT PK_fn_growth_case_item PRIMARY KEY (Id),
    CONSTRAINT UX_fn_growth_case_item_TenantId_ProductCode_CaseId_RewardId UNIQUE (TenantId, ProductCode, CaseId, RewardId)
) COMMENT='归并核查工单的原件清单' ENGINE=InnoDB DEFAULT CHARSET=utf8mb4;
