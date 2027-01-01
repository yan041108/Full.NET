-- 408：每个计划一行，由增长模块首次写入或清算时按需建立。
CREATE TABLE IF NOT EXISTS fn_growth_gate (
    Id binary(16) NOT NULL COMMENT '积分计划标识，也是清算边界主键',
    TenantId binary(16) NOT NULL COMMENT '计划所属租户标识',
    ProductCode varchar(48) NOT NULL COMMENT '受信产品编码',
    ClosedVersion int NOT NULL COMMENT '已停止新增原件的最高计划版本',
    CONSTRAINT PK_fn_growth_gate PRIMARY KEY (Id)
) COMMENT='增长原件写入与积分计划清算的版本边界' ENGINE=InnoDB DEFAULT CHARSET=utf8mb4;
