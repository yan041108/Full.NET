-- 420：已打开读物每个订单仅受理一次申诉，由其他人员裁决。
CREATE TABLE IF NOT EXISTS fn_mall_appeal (
    Id uuid NOT NULL,
    TenantId uuid NOT NULL,
    ProductCode varchar(48) NOT NULL,
    OrderId uuid NOT NULL,
    UserId uuid NOT NULL,
    Reason varchar(240) NOT NULL,
    CreatedAtUtc timestamptz(6) NOT NULL,
    ReviewerId uuid NULL,
    Outcome varchar(16) NULL,
    ReviewNote varchar(240) NULL,
    ReviewedAtUtc timestamptz(6) NULL,
    CONSTRAINT PK_fn_mall_appeal PRIMARY KEY (Id),
    CONSTRAINT UX_fn_mall_appeal_TenantId_ProductCode_OrderId UNIQUE (TenantId, ProductCode, OrderId)
);
COMMENT ON TABLE fn_mall_appeal IS '已打开数字读物售后申请与独立裁决';
COMMENT ON COLUMN fn_mall_appeal.Id IS '申诉及批准退分凭证标识';
COMMENT ON COLUMN fn_mall_appeal.TenantId IS '运营租户标识';
COMMENT ON COLUMN fn_mall_appeal.ProductCode IS '可信产品稳定编码';
COMMENT ON COLUMN fn_mall_appeal.OrderId IS '原兑换订单标识';
COMMENT ON COLUMN fn_mall_appeal.UserId IS '申诉人账号';
COMMENT ON COLUMN fn_mall_appeal.Reason IS '本人申诉说明';
COMMENT ON COLUMN fn_mall_appeal.CreatedAtUtc IS '申请时间（UTC）';
COMMENT ON COLUMN fn_mall_appeal.ReviewerId IS '实际裁决人员标识';
COMMENT ON COLUMN fn_mall_appeal.Outcome IS '裁决结论';
COMMENT ON COLUMN fn_mall_appeal.ReviewNote IS '向本人展示的裁决依据';
COMMENT ON COLUMN fn_mall_appeal.ReviewedAtUtc IS '裁决时间（UTC）';
