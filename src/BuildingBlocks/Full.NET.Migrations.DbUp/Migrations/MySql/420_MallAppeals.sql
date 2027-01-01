-- 420：已打开读物每个订单仅受理一次申诉，由其他人员裁决。
CREATE TABLE IF NOT EXISTS fn_mall_appeal (
    Id binary(16) NOT NULL COMMENT '申诉及批准退分凭证标识',
    TenantId binary(16) NOT NULL COMMENT '运营租户标识',
    ProductCode varchar(48) NOT NULL COMMENT '可信产品稳定编码',
    OrderId binary(16) NOT NULL COMMENT '原兑换订单标识',
    UserId binary(16) NOT NULL COMMENT '申诉人账号',
    Reason varchar(240) NOT NULL COMMENT '本人申诉说明',
    CreatedAtUtc datetime(6) NOT NULL COMMENT '申请时间（UTC）',
    ReviewerId binary(16) NULL COMMENT '实际裁决人员标识',
    Outcome varchar(16) NULL COMMENT '裁决结论',
    ReviewNote varchar(240) NULL COMMENT '向本人展示的裁决依据',
    ReviewedAtUtc datetime(6) NULL COMMENT '裁决时间（UTC）',
    CONSTRAINT PK_fn_mall_appeal PRIMARY KEY (Id),
    CONSTRAINT UX_fn_mall_appeal_TenantId_ProductCode_OrderId UNIQUE (TenantId, ProductCode, OrderId)
) COMMENT='已打开数字读物售后申请与独立裁决' ENGINE=InnoDB DEFAULT CHARSET=utf8mb4;
