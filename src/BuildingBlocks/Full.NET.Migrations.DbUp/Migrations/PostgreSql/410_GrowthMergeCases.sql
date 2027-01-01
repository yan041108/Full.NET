-- 410：工单与原件清单由增长模块同事务写入，不复制账号、参与者和钱包资料。
CREATE TABLE IF NOT EXISTS fn_growth_merge_case (
    Id uuid NOT NULL,
    TenantId uuid NOT NULL,
    ProductCode varchar(48) NOT NULL,
    AnchorId uuid NOT NULL,
    ClaimCount integer NOT NULL,
    Status varchar(24) NOT NULL,
    CreatedAtUtc timestamptz(6) NOT NULL,
    ReviewerId uuid NULL,
    ReviewedAtUtc timestamptz(6) NULL,
    CONSTRAINT PK_fn_growth_merge_case PRIMARY KEY (Id),
    CONSTRAINT UX_fn_growth_merge_case_TenantId_ProductCode_AnchorId_ClaimCount UNIQUE (TenantId, ProductCode, AnchorId, ClaimCount)
);
COMMENT ON TABLE fn_growth_merge_case IS '首次激活归并冲突核查工单';
COMMENT ON COLUMN fn_growth_merge_case.Id IS '应用生成的逻辑主键';
COMMENT ON COLUMN fn_growth_merge_case.TenantId IS '运营租户标识';
COMMENT ON COLUMN fn_growth_merge_case.ProductCode IS '可信产品稳定编码';
COMMENT ON COLUMN fn_growth_merge_case.AnchorId IS '原件集合中按应用顺序最小的奖励标识';
COMMENT ON COLUMN fn_growth_merge_case.ClaimCount IS '建单时的原件数量';
COMMENT ON COLUMN fn_growth_merge_case.Status IS '待核查、保留原账、待账务核查或已被新单替代';
COMMENT ON COLUMN fn_growth_merge_case.CreatedAtUtc IS '建单时间（UTC）';
COMMENT ON COLUMN fn_growth_merge_case.ReviewerId IS '独立核查人员标识';
COMMENT ON COLUMN fn_growth_merge_case.ReviewedAtUtc IS '人工核查时间（UTC）';
CREATE INDEX IF NOT EXISTS IX_fn_growth_merge_case_TenantId_ProductCode_Status_Id ON fn_growth_merge_case (TenantId, ProductCode, Status, Id);

CREATE TABLE IF NOT EXISTS fn_growth_case_item (
    Id uuid NOT NULL,
    TenantId uuid NOT NULL,
    ProductCode varchar(48) NOT NULL,
    CaseId uuid NOT NULL,
    RewardId uuid NOT NULL,
    CONSTRAINT PK_fn_growth_case_item PRIMARY KEY (Id),
    CONSTRAINT UX_fn_growth_case_item_TenantId_ProductCode_CaseId_RewardId UNIQUE (TenantId, ProductCode, CaseId, RewardId)
);
COMMENT ON TABLE fn_growth_case_item IS '归并核查工单的原件清单';
COMMENT ON COLUMN fn_growth_case_item.Id IS '应用生成的逻辑主键';
COMMENT ON COLUMN fn_growth_case_item.TenantId IS '运营租户标识';
COMMENT ON COLUMN fn_growth_case_item.ProductCode IS '可信产品稳定编码';
COMMENT ON COLUMN fn_growth_case_item.CaseId IS '归并核查工单标识';
COMMENT ON COLUMN fn_growth_case_item.RewardId IS '首次激活奖励原件标识';
