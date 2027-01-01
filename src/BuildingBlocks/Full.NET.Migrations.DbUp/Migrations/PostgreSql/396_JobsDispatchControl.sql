-- 396：Host 全局派发开关与手动执行防重回执。
CREATE TABLE IF NOT EXISTS fn_jobs_control (
    Id uuid NOT NULL,
    ControlKey int NOT NULL,
    DispatchMode varchar(12) NOT NULL,
    Version int NOT NULL,
    UpdatedByUserId uuid NULL,
    UpdatedAtUtc timestamptz(6) NULL,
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
SELECT '019bc2b1-2a40-7cc3-8992-a80de51bf3e9', 1, 'running', 1 WHERE NOT EXISTS (SELECT 1 FROM fn_jobs_control WHERE ControlKey = 1);
CREATE TABLE IF NOT EXISTS fn_jobs_trigger_receipt (
    Id uuid NOT NULL,
    ActorId uuid NOT NULL,
    RequestId uuid NOT NULL,
    JobSequence varchar(380) NOT NULL,
    CreatedAtUtc timestamptz(6) NOT NULL,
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
