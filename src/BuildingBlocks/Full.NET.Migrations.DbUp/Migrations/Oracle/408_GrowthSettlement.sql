-- 408：每个计划一行，由增长模块首次写入或清算时按需建立。
CREATE TABLE fn_growth_gate (
    Id RAW(16) NOT NULL,
    TenantId RAW(16) NOT NULL,
    ProductCode VARCHAR2(48 CHAR) NOT NULL,
    ClosedVersion NUMBER(10) NOT NULL,
    CONSTRAINT PK_fn_growth_gate PRIMARY KEY (Id)
);
COMMENT ON TABLE fn_growth_gate IS '增长原件写入与积分计划清算的版本边界';
COMMENT ON COLUMN fn_growth_gate.Id IS '积分计划标识，也是清算边界主键';
COMMENT ON COLUMN fn_growth_gate.TenantId IS '计划所属租户标识';
COMMENT ON COLUMN fn_growth_gate.ProductCode IS '受信产品编码';
COMMENT ON COLUMN fn_growth_gate.ClosedVersion IS '已停止新增原件的最高计划版本';
