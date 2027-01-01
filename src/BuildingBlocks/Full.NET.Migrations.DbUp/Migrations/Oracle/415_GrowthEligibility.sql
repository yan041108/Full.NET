-- 415：每日任务可限定产品地域并共享互斥名额，旧活动保留原独立计奖方式。
CREATE TABLE fn_growth_daily_slot (
    Id RAW(16) NOT NULL,
    TenantId RAW(16) NOT NULL,
    ProductCode VARCHAR2(48 CHAR) NOT NULL,
    UserId RAW(16) NOT NULL,
    ActivityDate NUMBER(10) NOT NULL,
    Kind VARCHAR2(24 CHAR) NOT NULL,
    SourceId RAW(16) NOT NULL,
    RuleVersion NUMBER(10) NOT NULL,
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
ALTER TABLE fn_growth_campaign ADD RegionCode VARCHAR2(16 CHAR) NULL;
COMMENT ON COLUMN fn_growth_campaign.RegionCode IS '活动授权的产品地域编码';
ALTER TABLE fn_growth_campaign ADD StackingMode VARCHAR2(24 CHAR) DEFAULT 'Independent' NOT NULL;
COMMENT ON COLUMN fn_growth_campaign.StackingMode IS '每日任务互斥组规则';
