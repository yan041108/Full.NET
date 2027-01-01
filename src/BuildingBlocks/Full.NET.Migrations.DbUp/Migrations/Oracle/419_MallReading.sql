-- 419：同一订单只能首次打开或撤销一次。
CREATE TABLE fn_mall_reading (
    Id RAW(16) NOT NULL,
    TenantId RAW(16) NOT NULL,
    ProductCode VARCHAR2(48 CHAR) NOT NULL,
    OrderId RAW(16) NOT NULL,
    UserId RAW(16) NOT NULL,
    Decision VARCHAR2(24 CHAR) NOT NULL,
    CreatedAtUtc TIMESTAMP(6) NOT NULL,
    CONSTRAINT PK_fn_mall_reading PRIMARY KEY (Id),
    CONSTRAINT UX_fn_mall_reading_TenantId_ProductCode_OrderId UNIQUE (TenantId, ProductCode, OrderId)
);
COMMENT ON TABLE fn_mall_reading IS '数字读物使用与未读撤销凭证';
COMMENT ON COLUMN fn_mall_reading.Id IS '应用生成的逻辑主键';
COMMENT ON COLUMN fn_mall_reading.TenantId IS '运营租户标识';
COMMENT ON COLUMN fn_mall_reading.ProductCode IS '可信产品稳定编码';
COMMENT ON COLUMN fn_mall_reading.OrderId IS '原兑换订单标识';
COMMENT ON COLUMN fn_mall_reading.UserId IS '兑换人账号';
COMMENT ON COLUMN fn_mall_reading.Decision IS '首次打开或未读撤销的互斥结论';
COMMENT ON COLUMN fn_mall_reading.CreatedAtUtc IS '阅读或撤销时间（UTC）';
