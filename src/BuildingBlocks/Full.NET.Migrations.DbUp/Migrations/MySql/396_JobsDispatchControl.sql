-- 396：Host 全局派发开关与手动执行防重回执。
CREATE TABLE IF NOT EXISTS fn_jobs_control (
    Id binary(16) NOT NULL COMMENT '逻辑主键',
    ControlKey int NOT NULL COMMENT '单例控制键',
    DispatchMode varchar(12) NOT NULL COMMENT '运行、暂停派发或紧急停调',
    Version int NOT NULL COMMENT '并发版本',
    UpdatedByUserId binary(16) NULL COMMENT '最近操作人',
    UpdatedAtUtc datetime(6) NULL COMMENT '最近变更时间（UTC）',
    CONSTRAINT PK_fn_jobs_control PRIMARY KEY (Id),
    UNIQUE (ControlKey)
) ENGINE=InnoDB COMMENT='Host 调度控制';
INSERT INTO fn_jobs_control (Id, ControlKey, DispatchMode, Version)
SELECT UNHEX('019bc2b12a407cc38992a80de51bf3e9'), 1, 'running', 1 FROM DUAL WHERE NOT EXISTS (SELECT 1 FROM fn_jobs_control WHERE ControlKey = 1);
CREATE TABLE IF NOT EXISTS fn_jobs_trigger_receipt (
    Id binary(16) NOT NULL COMMENT '首步执行标识',
    ActorId binary(16) NOT NULL COMMENT '发起用户',
    RequestId binary(16) NOT NULL COMMENT '客户端请求标识',
    JobSequence varchar(380) NOT NULL COMMENT '按顺序存放的定义标识',
    CreatedAtUtc datetime(6) NOT NULL COMMENT '创建时间（UTC）',
    CONSTRAINT PK_fn_jobs_trigger_receipt PRIMARY KEY (Id),
    UNIQUE (ActorId, RequestId),
    INDEX IX_jobs_receipt_created (CreatedAtUtc, Id)
) ENGINE=InnoDB COMMENT='Host 手动派发请求回执';
