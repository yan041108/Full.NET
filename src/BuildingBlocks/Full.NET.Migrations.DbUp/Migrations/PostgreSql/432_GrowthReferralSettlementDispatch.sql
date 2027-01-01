-- 432：推广观察期结算投递记录。
CREATE TABLE IF NOT EXISTS fn_growth_referral_dispatch (
    Id uuid NOT NULL,
    TenantId uuid NOT NULL,
    ProductCode varchar(48) NOT NULL,
    RequestedAtUtc timestamptz(6) NOT NULL,
    CONSTRAINT PK_fn_growth_referral_dispatch PRIMARY KEY (Id)
);
CREATE INDEX IF NOT EXISTS IX_fn_growth_referral_observation_TenantId_ProductCode__08960085 ON fn_growth_referral_observation (TenantId, ProductCode, VerifiedAtUtc, Id);
COMMENT ON TABLE fn_growth_referral_dispatch IS '推广观察期结算投递记录';
COMMENT ON COLUMN fn_growth_referral_dispatch.Id IS '原推广绑定标识，也是投递去重键';
COMMENT ON COLUMN fn_growth_referral_dispatch.TenantId IS '所属租户标识';
COMMENT ON COLUMN fn_growth_referral_dispatch.ProductCode IS '可信产品编码';
COMMENT ON COLUMN fn_growth_referral_dispatch.RequestedAtUtc IS '结算事件进入 Outbox 的时间（UTC）';
