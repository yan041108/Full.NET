-- 企业申请示例的应用迁移，按编号在框架迁移后执行。
CREATE TABLE IF NOT EXISTS demo_enterprise_request_approval_submission (
    Id RAW(16) NOT NULL,
    TenantId RAW(16) NOT NULL,
    RequestId RAW(16) NOT NULL,
    RequestVersion NUMBER(19) NOT NULL,
    WorkflowDefinitionVersionId RAW(16) NOT NULL,
    WorkflowInstanceId RAW(16) NOT NULL,
    SubmittedById RAW(16) NOT NULL,
    OrganizationUnitId RAW(16) NOT NULL,
    BusinessTitle VARCHAR2(200 CHAR) NOT NULL,
    CreatedAtUtc TIMESTAMP(6) NOT NULL,
    StartedAtUtc TIMESTAMP(6) NULL,
    FinalStatus VARCHAR2(32 CHAR) NULL,
    CompletedAtUtc TIMESTAMP(6) NULL,
    LastMessageId RAW(16) NULL,
    CONSTRAINT PK_demo_enterprise_request_approval_submission PRIMARY KEY (Id),
    CONSTRAINT UX_demo_enterprise_request_approval_submission_Tenant_Request UNIQUE (TenantId, RequestId),
    CONSTRAINT UX_demo_enterprise_request_approval_submission_Instance UNIQUE (WorkflowInstanceId)
);
COMMENT ON TABLE demo_enterprise_request_approval_submission IS '企业申请可靠审批提交日志';
COMMENT ON COLUMN demo_enterprise_request_approval_submission.Id IS '逻辑主键';
COMMENT ON COLUMN demo_enterprise_request_approval_submission.TenantId IS '所属租户标识';
COMMENT ON COLUMN demo_enterprise_request_approval_submission.RequestId IS '所属企业申请标识';
COMMENT ON COLUMN demo_enterprise_request_approval_submission.RequestVersion IS '提交时固定的申请版本';
COMMENT ON COLUMN demo_enterprise_request_approval_submission.WorkflowDefinitionVersionId IS '固定流程定义版本，不建立跨模块外键';
COMMENT ON COLUMN demo_enterprise_request_approval_submission.WorkflowInstanceId IS '预分配的流程实例标识，不建立跨模块外键';
COMMENT ON COLUMN demo_enterprise_request_approval_submission.SubmittedById IS '提交人标识';
COMMENT ON COLUMN demo_enterprise_request_approval_submission.OrganizationUnitId IS '提交时固定的机构单元标识';
COMMENT ON COLUMN demo_enterprise_request_approval_submission.BusinessTitle IS '提交时固定的业务标题';
COMMENT ON COLUMN demo_enterprise_request_approval_submission.CreatedAtUtc IS '创建时间(UTC)';
COMMENT ON COLUMN demo_enterprise_request_approval_submission.StartedAtUtc IS '流程启动回执时间(UTC)';
COMMENT ON COLUMN demo_enterprise_request_approval_submission.FinalStatus IS '已封存的审批终态';
COMMENT ON COLUMN demo_enterprise_request_approval_submission.CompletedAtUtc IS '终态回写时间(UTC)';
COMMENT ON COLUMN demo_enterprise_request_approval_submission.LastMessageId IS '终态事件消息标识';
