-- 397：Host 套餐写入回执与业务数据原子提交，保留可核对的原始结果。
CREATE TABLE IF NOT EXISTS fn_tenancy_package_receipt (
    Id uuid NOT NULL,
    ActorId uuid NULL,
    RequestId uuid NOT NULL,
    PackageId uuid NOT NULL,
    Code varchar(64) NOT NULL,
    Name varchar(128) NOT NULL,
    Description varchar(512) NULL,
    IsActive smallint NOT NULL,
    Version integer NOT NULL,
    AssignedTenantCount bigint NOT NULL,
    CreatedAtUtc timestamptz(6) NOT NULL,
    CONSTRAINT PK_fn_tenancy_package_receipt PRIMARY KEY (Id),
    UNIQUE (ActorId, RequestId)
);
COMMENT ON TABLE fn_tenancy_package_receipt IS 'Host 租户套餐写入回执';
COMMENT ON COLUMN fn_tenancy_package_receipt.Id IS '回执逻辑主键';
COMMENT ON COLUMN fn_tenancy_package_receipt.ActorId IS '操作用户标识，内部操作留空';
COMMENT ON COLUMN fn_tenancy_package_receipt.RequestId IS '操作人范围内的请求标识';
COMMENT ON COLUMN fn_tenancy_package_receipt.PackageId IS '套餐标识';
COMMENT ON COLUMN fn_tenancy_package_receipt.Code IS '提交时的套餐编码';
COMMENT ON COLUMN fn_tenancy_package_receipt.Name IS '提交时的名称';
COMMENT ON COLUMN fn_tenancy_package_receipt.Description IS '提交时的描述';
COMMENT ON COLUMN fn_tenancy_package_receipt.IsActive IS '提交时的启用状态';
COMMENT ON COLUMN fn_tenancy_package_receipt.Version IS '提交后的套餐版本';
COMMENT ON COLUMN fn_tenancy_package_receipt.AssignedTenantCount IS '提交时已分配租户数';
COMMENT ON COLUMN fn_tenancy_package_receipt.CreatedAtUtc IS '回执创建时间（UTC）';
