-- 企业申请示例的应用迁移，按编号在框架迁移后执行。
CREATE TABLE IF NOT EXISTS demo_enterprise_request_enterprise_request (
    Id uuid NOT NULL,
    TenantId uuid NOT NULL,
    OrganizationUnitId uuid NOT NULL,
    RequestNumber varchar(64) NOT NULL,
    Title varchar(200) NOT NULL,
    Status varchar(32) NOT NULL,
    TotalAmount decimal(18, 2) NOT NULL,
    ApplicantUserId uuid NOT NULL,
    Version bigint NOT NULL,
    CreatedAtUtc timestamptz NOT NULL,
    CreatedById uuid NOT NULL,
    UpdatedAtUtc timestamptz NULL,
    UpdatedById uuid NULL,
    IsDeleted smallint NOT NULL,
    DeletedAtUtc timestamptz NULL,
    DeletedById uuid NULL,
    CONSTRAINT PK_demo_enterprise_request_enterprise_request PRIMARY KEY (Id)
);
CREATE INDEX IF NOT EXISTS IX_demo_enterprise_request_enterprise_request_TenantId_Id ON demo_enterprise_request_enterprise_request (TenantId, Id);
COMMENT ON TABLE demo_enterprise_request_enterprise_request IS '企业申请示例主表';
COMMENT ON COLUMN demo_enterprise_request_enterprise_request.Id IS '逻辑主键';
COMMENT ON COLUMN demo_enterprise_request_enterprise_request.TenantId IS '所属租户标识';
COMMENT ON COLUMN demo_enterprise_request_enterprise_request.OrganizationUnitId IS '机构单元标识';
COMMENT ON COLUMN demo_enterprise_request_enterprise_request.RequestNumber IS '申请单号';
COMMENT ON COLUMN demo_enterprise_request_enterprise_request.Title IS '标题';
COMMENT ON COLUMN demo_enterprise_request_enterprise_request.Status IS '状态';
COMMENT ON COLUMN demo_enterprise_request_enterprise_request.TotalAmount IS '申请总金额';
COMMENT ON COLUMN demo_enterprise_request_enterprise_request.ApplicantUserId IS '申请人用户标识';
COMMENT ON COLUMN demo_enterprise_request_enterprise_request.Version IS '乐观并发版本号';
COMMENT ON COLUMN demo_enterprise_request_enterprise_request.CreatedAtUtc IS '创建时间(UTC)';
COMMENT ON COLUMN demo_enterprise_request_enterprise_request.CreatedById IS '创建人标识';
COMMENT ON COLUMN demo_enterprise_request_enterprise_request.UpdatedAtUtc IS '更新时间(UTC)';
COMMENT ON COLUMN demo_enterprise_request_enterprise_request.UpdatedById IS '更新人标识';
COMMENT ON COLUMN demo_enterprise_request_enterprise_request.IsDeleted IS '是否已软删除';
COMMENT ON COLUMN demo_enterprise_request_enterprise_request.DeletedAtUtc IS '删除时间(UTC)';
COMMENT ON COLUMN demo_enterprise_request_enterprise_request.DeletedById IS '删除人标识';
CREATE TABLE IF NOT EXISTS demo_enterprise_request_enterprise_request_line (
    Id uuid NOT NULL,
    TenantId uuid NOT NULL,
    OrganizationUnitId uuid NOT NULL,
    RequestId uuid NOT NULL,
    LineNumber int NOT NULL,
    ItemDescription varchar(200) NOT NULL,
    Quantity decimal(18, 4) NOT NULL,
    UnitPrice decimal(18, 2) NOT NULL,
    LineAmount decimal(18, 2) NOT NULL,
    Version bigint NOT NULL,
    CreatedAtUtc timestamptz NOT NULL,
    CreatedById uuid NOT NULL,
    UpdatedAtUtc timestamptz NULL,
    UpdatedById uuid NULL,
    IsDeleted smallint NOT NULL,
    DeletedAtUtc timestamptz NULL,
    DeletedById uuid NULL,
    CONSTRAINT PK_demo_enterprise_request_enterprise_request_line PRIMARY KEY (Id)
);
CREATE INDEX IF NOT EXISTS IX_demo_enterprise_request_enterprise_request_line_Tena_d82d2acc ON demo_enterprise_request_enterprise_request_line (TenantId, RequestId);
COMMENT ON TABLE demo_enterprise_request_enterprise_request_line IS '企业申请示例明细表';
COMMENT ON COLUMN demo_enterprise_request_enterprise_request_line.Id IS '逻辑主键';
COMMENT ON COLUMN demo_enterprise_request_enterprise_request_line.TenantId IS '所属租户标识';
COMMENT ON COLUMN demo_enterprise_request_enterprise_request_line.OrganizationUnitId IS '归属组织单元标识';
COMMENT ON COLUMN demo_enterprise_request_enterprise_request_line.RequestId IS '所属申请标识';
COMMENT ON COLUMN demo_enterprise_request_enterprise_request_line.LineNumber IS '明细行号';
COMMENT ON COLUMN demo_enterprise_request_enterprise_request_line.ItemDescription IS '申请项目说明';
COMMENT ON COLUMN demo_enterprise_request_enterprise_request_line.Quantity IS '数量';
COMMENT ON COLUMN demo_enterprise_request_enterprise_request_line.UnitPrice IS '单价';
COMMENT ON COLUMN demo_enterprise_request_enterprise_request_line.LineAmount IS '明细金额';
COMMENT ON COLUMN demo_enterprise_request_enterprise_request_line.Version IS '乐观并发版本号';
COMMENT ON COLUMN demo_enterprise_request_enterprise_request_line.CreatedAtUtc IS '创建时间(UTC)';
COMMENT ON COLUMN demo_enterprise_request_enterprise_request_line.CreatedById IS '创建人标识';
COMMENT ON COLUMN demo_enterprise_request_enterprise_request_line.UpdatedAtUtc IS '更新时间(UTC)';
COMMENT ON COLUMN demo_enterprise_request_enterprise_request_line.UpdatedById IS '更新人标识';
COMMENT ON COLUMN demo_enterprise_request_enterprise_request_line.IsDeleted IS '是否已软删除';
COMMENT ON COLUMN demo_enterprise_request_enterprise_request_line.DeletedAtUtc IS '删除时间(UTC)';
COMMENT ON COLUMN demo_enterprise_request_enterprise_request_line.DeletedById IS '删除人标识';
