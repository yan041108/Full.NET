-- 企业申请示例的应用迁移，按编号在框架迁移后执行。
CREATE TABLE IF NOT EXISTS demo_enterprise_request_delivery (
    Id RAW(16) NOT NULL,
    TenantId RAW(16) NOT NULL,
    RequestId RAW(16) NOT NULL,
    RequestKey RAW(16) NOT NULL,
    Kind VARCHAR2(16 CHAR) NOT NULL,
    RequestedVersion NUMBER(19) NOT NULL,
    ActorUserId RAW(16) NOT NULL,
    SessionId RAW(16) NOT NULL,
    SecurityStamp VARCHAR2(128 CHAR) NOT NULL,
    ActorScope VARCHAR2(64 CHAR) NOT NULL,
    EffectiveScope VARCHAR2(64 CHAR) NOT NULL,
    SessionKind VARCHAR2(32 CHAR) NOT NULL,
    SourceDigest VARCHAR2(64 CHAR) NOT NULL,
    IncludesAmounts NUMBER(3) NOT NULL,
    LocaleCode VARCHAR2(16 CHAR) NOT NULL,
    FileId RAW(16) NULL,
    FileName VARCHAR2(255 CHAR) NOT NULL,
    ContentType VARCHAR2(128 CHAR) NOT NULL,
    SizeBytes NUMBER(19) NULL,
    ContentHash VARCHAR2(64 CHAR) NULL,
    Phase VARCHAR2(32 CHAR) NOT NULL,
    ErrorCode VARCHAR2(128 CHAR) NULL,
    LeaseId RAW(16) NULL,
    LeaseUntilUtc TIMESTAMP(6) NULL,
    Attempt NUMBER(10) NOT NULL,
    DueAtUtc TIMESTAMP(6) NOT NULL,
    ExpiresAtUtc TIMESTAMP(6) NOT NULL,
    CreatedAtUtc TIMESTAMP(6) NOT NULL,
    UpdatedAtUtc TIMESTAMP(6) NOT NULL,
    Version NUMBER(19) NOT NULL,
    CONSTRAINT PK_demo_enterprise_request_delivery PRIMARY KEY (Id)
);
CREATE UNIQUE INDEX IF NOT EXISTS UX_demo_enterprise_request_delivery_TenantId_RequestId__15a99a28 ON demo_enterprise_request_delivery (TenantId, RequestId, RequestKey, Kind, ActorUserId);
CREATE INDEX IF NOT EXISTS IX_demo_enterprise_request_delivery_Phase_DueAtUtc_TenantId ON demo_enterprise_request_delivery (Phase, DueAtUtc, TenantId);
CREATE INDEX IF NOT EXISTS IX_demo_enterprise_request_delivery_TenantId_RequestId__ee9606bc ON demo_enterprise_request_delivery (TenantId, RequestId, Kind, CreatedAtUtc);
COMMENT ON TABLE demo_enterprise_request_delivery IS '企业申请附件和报表交付恢复日记';
COMMENT ON COLUMN demo_enterprise_request_delivery.Id IS '应用生成的交付身份 UUID v7';
COMMENT ON COLUMN demo_enterprise_request_delivery.TenantId IS '可信租户';
COMMENT ON COLUMN demo_enterprise_request_delivery.RequestId IS '所属申请单';
COMMENT ON COLUMN demo_enterprise_request_delivery.RequestKey IS '调用方幂等请求标识';
COMMENT ON COLUMN demo_enterprise_request_delivery.Kind IS 'Attachment 或 Report';
COMMENT ON COLUMN demo_enterprise_request_delivery.RequestedVersion IS '冻结主单版本';
COMMENT ON COLUMN demo_enterprise_request_delivery.ActorUserId IS '原始申请主体';
COMMENT ON COLUMN demo_enterprise_request_delivery.SessionId IS '原始会话';
COMMENT ON COLUMN demo_enterprise_request_delivery.SecurityStamp IS '冻结安全戳';
COMMENT ON COLUMN demo_enterprise_request_delivery.ActorScope IS '原始主体作用域';
COMMENT ON COLUMN demo_enterprise_request_delivery.EffectiveScope IS '冻结有效租户作用域';
COMMENT ON COLUMN demo_enterprise_request_delivery.SessionKind IS '刷新或 OIDC 应用会话';
COMMENT ON COLUMN demo_enterprise_request_delivery.SourceDigest IS '内容或已授权单据快照摘要';
COMMENT ON COLUMN demo_enterprise_request_delivery.IncludesAmounts IS '是否包含获授权金额';
COMMENT ON COLUMN demo_enterprise_request_delivery.LocaleCode IS '生成文案的规范语言标签';
COMMENT ON COLUMN demo_enterprise_request_delivery.FileId IS '绑定的 Files 文件';
COMMENT ON COLUMN demo_enterprise_request_delivery.FileName IS '安全下载文件名';
COMMENT ON COLUMN demo_enterprise_request_delivery.ContentType IS '固定或经验证的媒体类型';
COMMENT ON COLUMN demo_enterprise_request_delivery.SizeBytes IS '实际文件字节数';
COMMENT ON COLUMN demo_enterprise_request_delivery.ContentHash IS '待绑定产物内容摘要';
COMMENT ON COLUMN demo_enterprise_request_delivery.Phase IS '持久化交付及清理状态';
COMMENT ON COLUMN demo_enterprise_request_delivery.ErrorCode IS '稳定失败码';
COMMENT ON COLUMN demo_enterprise_request_delivery.LeaseId IS '本轮恢复租约';
COMMENT ON COLUMN demo_enterprise_request_delivery.LeaseUntilUtc IS '租约截止时间';
COMMENT ON COLUMN demo_enterprise_request_delivery.Attempt IS '实际领取次数';
COMMENT ON COLUMN demo_enterprise_request_delivery.DueAtUtc IS '下一轮可执行时间';
COMMENT ON COLUMN demo_enterprise_request_delivery.ExpiresAtUtc IS '上传意图或报表结果截止时间';
COMMENT ON COLUMN demo_enterprise_request_delivery.CreatedAtUtc IS '创建时间';
COMMENT ON COLUMN demo_enterprise_request_delivery.UpdatedAtUtc IS '最后状态更新时间';
COMMENT ON COLUMN demo_enterprise_request_delivery.Version IS '单调并发版本';
