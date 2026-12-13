-- 企业申请示例的应用迁移，按编号在框架迁移后执行。
CREATE TABLE IF NOT EXISTS demo_enterprise_request_import_row (
    Id RAW(16) NOT NULL,
    TenantId RAW(16) NOT NULL,
    TaskId RAW(16) NOT NULL,
    LineNumber NUMBER(10) NOT NULL,
    Digest char(64) NOT NULL,
    RequestId RAW(16) NOT NULL,
    CreatedAtUtc TIMESTAMP(6) NOT NULL,
    CONSTRAINT PK_demo_enterprise_request_import_row PRIMARY KEY (Id),
    CONSTRAINT UX_demo_enterprise_request_import_row_TenantId_TaskId_LineNumber UNIQUE (TenantId,TaskId,LineNumber)
);
COMMENT ON TABLE demo_enterprise_request_import_row IS '企业申请导入行幂等回执';
COMMENT ON COLUMN demo_enterprise_request_import_row.Id IS '应用生成的 UUID v7 回执标识';
COMMENT ON COLUMN demo_enterprise_request_import_row.TenantId IS '可信租户标识';
COMMENT ON COLUMN demo_enterprise_request_import_row.TaskId IS '调度方持久化导入任务标识';
COMMENT ON COLUMN demo_enterprise_request_import_row.LineNumber IS '源工作簿原始行号';
COMMENT ON COLUMN demo_enterprise_request_import_row.Digest IS '绑定源文件、主体和行内容的 SHA256 摘要';
COMMENT ON COLUMN demo_enterprise_request_import_row.RequestId IS '同事务创建的业务申请标识';
COMMENT ON COLUMN demo_enterprise_request_import_row.CreatedAtUtc IS '回执提交时间';
