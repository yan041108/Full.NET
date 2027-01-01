-- 415：每日任务可限定产品地域并共享互斥名额，旧活动保留原独立计奖方式。
CREATE TABLE IF NOT EXISTS fn_growth_daily_slot (
    Id uuid NOT NULL,
    TenantId uuid NOT NULL,
    ProductCode varchar(48) NOT NULL,
    UserId uuid NOT NULL,
    ActivityDate int NOT NULL,
    Kind varchar(24) NOT NULL,
    SourceId uuid NOT NULL,
    RuleVersion int NOT NULL,
    CONSTRAINT PK_fn_growth_daily_slot PRIMARY KEY (Id),
    CONSTRAINT UX_fn_growth_daily_slot_TenantId_ProductCode_UserId_ActivityDate UNIQUE (TenantId, ProductCode, UserId, ActivityDate)
);
COMMENT ON TABLE fn_growth_daily_slot IS '每日任务互斥组名额与原始凭证';
COMMENT ON COLUMN fn_growth_daily_slot.Id IS '互斥名额标识';
COMMENT ON COLUMN fn_growth_daily_slot.TenantId IS '活动所属租户标识';
COMMENT ON COLUMN fn_growth_daily_slot.ProductCode IS '受信产品编码';
COMMENT ON COLUMN fn_growth_daily_slot.UserId IS '参与账号标识';
COMMENT ON COLUMN fn_growth_daily_slot.ActivityDate IS '固定时区的活动日';
COMMENT ON COLUMN fn_growth_daily_slot.Kind IS '取得名额的任务类型';
COMMENT ON COLUMN fn_growth_daily_slot.SourceId IS '取得名额的业务凭证';
COMMENT ON COLUMN fn_growth_daily_slot.RuleVersion IS '取得名额的活动版本';
ALTER TABLE fn_growth_campaign ADD COLUMN IF NOT EXISTS RegionCode varchar(16) NULL;
COMMENT ON COLUMN fn_growth_campaign.RegionCode IS '活动授权的产品地域编码';
ALTER TABLE fn_growth_campaign ADD COLUMN IF NOT EXISTS StackingMode varchar(24) DEFAULT 'Independent' NOT NULL;
COMMENT ON COLUMN fn_growth_campaign.StackingMode IS '每日任务互斥组规则';
