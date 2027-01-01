-- 419：同一订单只能首次打开或撤销一次。
CREATE TABLE IF NOT EXISTS fn_mall_reading (
    Id binary(16) NOT NULL COMMENT '应用生成的逻辑主键',
    TenantId binary(16) NOT NULL COMMENT '运营租户标识',
    ProductCode varchar(48) NOT NULL COMMENT '可信产品稳定编码',
    OrderId binary(16) NOT NULL COMMENT '原兑换订单标识',
    UserId binary(16) NOT NULL COMMENT '兑换人账号',
    Decision varchar(24) NOT NULL COMMENT '首次打开或未读撤销的互斥结论',
    CreatedAtUtc datetime(6) NOT NULL COMMENT '阅读或撤销时间（UTC）',
    CONSTRAINT PK_fn_mall_reading PRIMARY KEY (Id),
    CONSTRAINT UX_fn_mall_reading_TenantId_ProductCode_OrderId UNIQUE (TenantId, ProductCode, OrderId)
) COMMENT='数字读物使用与未读撤销凭证' ENGINE=InnoDB DEFAULT CHARSET=utf8mb4;
