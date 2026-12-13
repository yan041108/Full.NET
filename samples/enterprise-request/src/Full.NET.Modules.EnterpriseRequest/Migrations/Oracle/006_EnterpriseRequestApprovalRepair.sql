-- 企业申请示例的应用迁移，按编号在框架迁移后执行。
CREATE TABLE IF NOT EXISTS demo_enterprise_request_approval_repair (
    Id RAW(16) NOT NULL,
    TenantId RAW(16) NOT NULL,
    RequestId RAW(16) NOT NULL,
    WorkflowInstanceId RAW(16) NOT NULL,
    RequestVersion NUMBER(19) NOT NULL,
    KindKey VARCHAR2(32 CHAR) NOT NULL,
    WorkflowStatusKey VARCHAR2(32 CHAR) NOT NULL,
    ActorUserId RAW(16) NOT NULL,
    Reason VARCHAR2(500 CHAR) NOT NULL,
    CreatedAtUtc TIMESTAMP(6) NOT NULL,
    CONSTRAINT PK_demo_enterprise_request_approval_repair PRIMARY KEY (Id),
    CONSTRAINT UX_demo_enterprise_request_approval_repair_Request_Version_Kind UNIQUE (TenantId, RequestId, RequestVersion, KindKey)
);
COMMENT ON TABLE demo_enterprise_request_approval_repair IS '企业申请受控审批恢复记录';
COMMENT ON COLUMN demo_enterprise_request_approval_repair.Id IS '逻辑主键及对账逻辑消息标识';
COMMENT ON COLUMN demo_enterprise_request_approval_repair.TenantId IS '可信租户标识';
COMMENT ON COLUMN demo_enterprise_request_approval_repair.RequestId IS '申请标识';
COMMENT ON COLUMN demo_enterprise_request_approval_repair.WorkflowInstanceId IS '已核对原启动回执的流程实例标识';
COMMENT ON COLUMN demo_enterprise_request_approval_repair.RequestVersion IS '恢复前申请版本';
COMMENT ON COLUMN demo_enterprise_request_approval_repair.KindKey IS 'binding补绑定、start_receipt补启动回执或reconcile终态对账';
COMMENT ON COLUMN demo_enterprise_request_approval_repair.WorkflowStatusKey IS '读取时的权威流程状态';
COMMENT ON COLUMN demo_enterprise_request_approval_repair.ActorUserId IS '恢复操作者标识，与原发起人区分';
COMMENT ON COLUMN demo_enterprise_request_approval_repair.Reason IS '操作者提供的恢复原因';
COMMENT ON COLUMN demo_enterprise_request_approval_repair.CreatedAtUtc IS '恢复事务记录时间(UTC)';
