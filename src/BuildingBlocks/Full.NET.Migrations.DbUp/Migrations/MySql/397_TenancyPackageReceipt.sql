-- 397：Host 套餐写入回执与业务数据原子提交，保留可核对的原始结果。
CREATE TABLE IF NOT EXISTS fn_tenancy_package_receipt (
    Id binary(16) NOT NULL COMMENT '回执逻辑主键',
    ActorId binary(16) NULL COMMENT '操作用户标识，内部操作留空',
    RequestId binary(16) NOT NULL COMMENT '操作人范围内的请求标识',
    PackageId binary(16) NOT NULL COMMENT '套餐标识',
    Code varchar(64) NOT NULL COMMENT '提交时的套餐编码',
    Name varchar(128) NOT NULL COMMENT '提交时的名称',
    Description varchar(512) NULL COMMENT '提交时的描述',
    IsActive boolean NOT NULL COMMENT '提交时的启用状态',
    Version int NOT NULL COMMENT '提交后的套餐版本',
    AssignedTenantCount bigint NOT NULL COMMENT '提交时已分配租户数',
    CreatedAtUtc datetime(6) NOT NULL COMMENT '回执创建时间（UTC）',
    CONSTRAINT PK_fn_tenancy_package_receipt PRIMARY KEY (Id),
    UNIQUE (ActorId, RequestId)
) ENGINE=InnoDB DEFAULT CHARSET=utf8mb4 COMMENT='Host 租户套餐写入回执';
