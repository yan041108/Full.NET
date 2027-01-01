-- 396：Host 全局派发开关与手动执行防重回执。
CREATE TABLE fn_jobs_control (
    Id RAW(16) NOT NULL,
    ControlKey NUMBER(10) NOT NULL,
    DispatchMode VARCHAR2(12) NOT NULL,
    Version NUMBER(10) NOT NULL,
    UpdatedByUserId RAW(16) NULL,
    UpdatedAtUtc TIMESTAMP(6) NULL,
    CONSTRAINT PK_fn_jobs_control PRIMARY KEY (Id),
    UNIQUE (ControlKey)
);
COMMENT ON TABLE fn_jobs_control IS 'Host 调度控制';
COMMENT ON COLUMN fn_jobs_control.Id IS '逻辑主键';
COMMENT ON COLUMN fn_jobs_control.ControlKey IS '单例控制键';
COMMENT ON COLUMN fn_jobs_control.DispatchMode IS '运行、暂停派发或紧急停调';
COMMENT ON COLUMN fn_jobs_control.Version IS '并发版本';
COMMENT ON COLUMN fn_jobs_control.UpdatedByUserId IS '最近操作人';
COMMENT ON COLUMN fn_jobs_control.UpdatedAtUtc IS '最近变更时间（UTC）';
INSERT INTO fn_jobs_control (Id, ControlKey, DispatchMode, Version)
SELECT HEXTORAW('019bc2b12a407cc38992a80de51bf3e9'), 1, 'running', 1 FROM DUAL WHERE NOT EXISTS (SELECT 1 FROM fn_jobs_control WHERE ControlKey = 1);
CREATE TABLE fn_jobs_trigger_receipt (
    Id RAW(16) NOT NULL,
    ActorId RAW(16) NOT NULL,
    RequestId RAW(16) NOT NULL,
    JobSequence VARCHAR2(380) NOT NULL,
    CreatedAtUtc TIMESTAMP(6) NOT NULL,
    CONSTRAINT PK_fn_jobs_trigger_receipt PRIMARY KEY (Id),
    UNIQUE (ActorId, RequestId)
);
COMMENT ON TABLE fn_jobs_trigger_receipt IS 'Host 手动派发请求回执';
COMMENT ON COLUMN fn_jobs_trigger_receipt.Id IS '首步执行标识';
COMMENT ON COLUMN fn_jobs_trigger_receipt.ActorId IS '发起用户';
COMMENT ON COLUMN fn_jobs_trigger_receipt.RequestId IS '客户端请求标识';
COMMENT ON COLUMN fn_jobs_trigger_receipt.JobSequence IS '按顺序存放的定义标识';
COMMENT ON COLUMN fn_jobs_trigger_receipt.CreatedAtUtc IS '创建时间（UTC）';
CREATE INDEX IX_jobs_receipt_created ON fn_jobs_trigger_receipt (CreatedAtUtc, Id);
