-- 396：Host 全局派发开关与手动执行防重回执。
IF OBJECT_ID(N'dbo.fn_jobs_control', N'U') IS NULL
BEGIN
CREATE TABLE fn_jobs_control (
    Id uniqueidentifier NOT NULL,
    ControlKey int NOT NULL,
    DispatchMode varchar(12) NOT NULL,
    Version int NOT NULL,
    UpdatedByUserId uniqueidentifier NULL,
    UpdatedAtUtc datetimeoffset(6) NULL,
    CONSTRAINT PK_fn_jobs_control PRIMARY KEY CLUSTERED (Id),
    UNIQUE (ControlKey)
);
END;
IF NOT EXISTS (SELECT 1 FROM sys.extended_properties WHERE major_id = OBJECT_ID(N'dbo.fn_jobs_control') AND minor_id = 0 AND name = N'MS_Description')
    EXEC sys.sp_addextendedproperty @name=N'MS_Description', @value=N'Host 调度控制', @level0type=N'SCHEMA', @level0name=N'dbo', @level1type=N'TABLE', @level1name=N'fn_jobs_control';
IF NOT EXISTS (SELECT 1 FROM sys.extended_properties WHERE major_id = OBJECT_ID(N'dbo.fn_jobs_control') AND minor_id = COLUMNPROPERTY(OBJECT_ID(N'dbo.fn_jobs_control'), N'Id', 'ColumnId') AND name = N'MS_Description')
    EXEC sys.sp_addextendedproperty @name=N'MS_Description', @value=N'逻辑主键', @level0type=N'SCHEMA', @level0name=N'dbo', @level1type=N'TABLE', @level1name=N'fn_jobs_control', @level2type=N'COLUMN', @level2name=N'Id';
IF NOT EXISTS (SELECT 1 FROM sys.extended_properties WHERE major_id = OBJECT_ID(N'dbo.fn_jobs_control') AND minor_id = COLUMNPROPERTY(OBJECT_ID(N'dbo.fn_jobs_control'), N'ControlKey', 'ColumnId') AND name = N'MS_Description')
    EXEC sys.sp_addextendedproperty @name=N'MS_Description', @value=N'单例控制键', @level0type=N'SCHEMA', @level0name=N'dbo', @level1type=N'TABLE', @level1name=N'fn_jobs_control', @level2type=N'COLUMN', @level2name=N'ControlKey';
IF NOT EXISTS (SELECT 1 FROM sys.extended_properties WHERE major_id = OBJECT_ID(N'dbo.fn_jobs_control') AND minor_id = COLUMNPROPERTY(OBJECT_ID(N'dbo.fn_jobs_control'), N'DispatchMode', 'ColumnId') AND name = N'MS_Description')
    EXEC sys.sp_addextendedproperty @name=N'MS_Description', @value=N'运行、暂停派发或紧急停调', @level0type=N'SCHEMA', @level0name=N'dbo', @level1type=N'TABLE', @level1name=N'fn_jobs_control', @level2type=N'COLUMN', @level2name=N'DispatchMode';
IF NOT EXISTS (SELECT 1 FROM sys.extended_properties WHERE major_id = OBJECT_ID(N'dbo.fn_jobs_control') AND minor_id = COLUMNPROPERTY(OBJECT_ID(N'dbo.fn_jobs_control'), N'Version', 'ColumnId') AND name = N'MS_Description')
    EXEC sys.sp_addextendedproperty @name=N'MS_Description', @value=N'并发版本', @level0type=N'SCHEMA', @level0name=N'dbo', @level1type=N'TABLE', @level1name=N'fn_jobs_control', @level2type=N'COLUMN', @level2name=N'Version';
IF NOT EXISTS (SELECT 1 FROM sys.extended_properties WHERE major_id = OBJECT_ID(N'dbo.fn_jobs_control') AND minor_id = COLUMNPROPERTY(OBJECT_ID(N'dbo.fn_jobs_control'), N'UpdatedByUserId', 'ColumnId') AND name = N'MS_Description')
    EXEC sys.sp_addextendedproperty @name=N'MS_Description', @value=N'最近操作人', @level0type=N'SCHEMA', @level0name=N'dbo', @level1type=N'TABLE', @level1name=N'fn_jobs_control', @level2type=N'COLUMN', @level2name=N'UpdatedByUserId';
IF NOT EXISTS (SELECT 1 FROM sys.extended_properties WHERE major_id = OBJECT_ID(N'dbo.fn_jobs_control') AND minor_id = COLUMNPROPERTY(OBJECT_ID(N'dbo.fn_jobs_control'), N'UpdatedAtUtc', 'ColumnId') AND name = N'MS_Description')
    EXEC sys.sp_addextendedproperty @name=N'MS_Description', @value=N'最近变更时间（UTC）', @level0type=N'SCHEMA', @level0name=N'dbo', @level1type=N'TABLE', @level1name=N'fn_jobs_control', @level2type=N'COLUMN', @level2name=N'UpdatedAtUtc';
INSERT INTO fn_jobs_control (Id, ControlKey, DispatchMode, Version)
SELECT '019bc2b1-2a40-7cc3-8992-a80de51bf3e9', 1, 'running', 1 WHERE NOT EXISTS (SELECT 1 FROM fn_jobs_control WHERE ControlKey = 1);
IF OBJECT_ID(N'dbo.fn_jobs_trigger_receipt', N'U') IS NULL
BEGIN
CREATE TABLE fn_jobs_trigger_receipt (
    Id uniqueidentifier NOT NULL,
    ActorId uniqueidentifier NOT NULL,
    RequestId uniqueidentifier NOT NULL,
    JobSequence varchar(380) NOT NULL,
    CreatedAtUtc datetimeoffset(6) NOT NULL,
    CONSTRAINT PK_fn_jobs_trigger_receipt PRIMARY KEY CLUSTERED (Id),
    UNIQUE (ActorId, RequestId)
);
END;
IF NOT EXISTS (SELECT 1 FROM sys.extended_properties WHERE major_id = OBJECT_ID(N'dbo.fn_jobs_trigger_receipt') AND minor_id = 0 AND name = N'MS_Description')
    EXEC sys.sp_addextendedproperty @name=N'MS_Description', @value=N'Host 手动派发请求回执', @level0type=N'SCHEMA', @level0name=N'dbo', @level1type=N'TABLE', @level1name=N'fn_jobs_trigger_receipt';
IF NOT EXISTS (SELECT 1 FROM sys.extended_properties WHERE major_id = OBJECT_ID(N'dbo.fn_jobs_trigger_receipt') AND minor_id = COLUMNPROPERTY(OBJECT_ID(N'dbo.fn_jobs_trigger_receipt'), N'Id', 'ColumnId') AND name = N'MS_Description')
    EXEC sys.sp_addextendedproperty @name=N'MS_Description', @value=N'首步执行标识', @level0type=N'SCHEMA', @level0name=N'dbo', @level1type=N'TABLE', @level1name=N'fn_jobs_trigger_receipt', @level2type=N'COLUMN', @level2name=N'Id';
IF NOT EXISTS (SELECT 1 FROM sys.extended_properties WHERE major_id = OBJECT_ID(N'dbo.fn_jobs_trigger_receipt') AND minor_id = COLUMNPROPERTY(OBJECT_ID(N'dbo.fn_jobs_trigger_receipt'), N'ActorId', 'ColumnId') AND name = N'MS_Description')
    EXEC sys.sp_addextendedproperty @name=N'MS_Description', @value=N'发起用户', @level0type=N'SCHEMA', @level0name=N'dbo', @level1type=N'TABLE', @level1name=N'fn_jobs_trigger_receipt', @level2type=N'COLUMN', @level2name=N'ActorId';
IF NOT EXISTS (SELECT 1 FROM sys.extended_properties WHERE major_id = OBJECT_ID(N'dbo.fn_jobs_trigger_receipt') AND minor_id = COLUMNPROPERTY(OBJECT_ID(N'dbo.fn_jobs_trigger_receipt'), N'RequestId', 'ColumnId') AND name = N'MS_Description')
    EXEC sys.sp_addextendedproperty @name=N'MS_Description', @value=N'客户端请求标识', @level0type=N'SCHEMA', @level0name=N'dbo', @level1type=N'TABLE', @level1name=N'fn_jobs_trigger_receipt', @level2type=N'COLUMN', @level2name=N'RequestId';
IF NOT EXISTS (SELECT 1 FROM sys.extended_properties WHERE major_id = OBJECT_ID(N'dbo.fn_jobs_trigger_receipt') AND minor_id = COLUMNPROPERTY(OBJECT_ID(N'dbo.fn_jobs_trigger_receipt'), N'JobSequence', 'ColumnId') AND name = N'MS_Description')
    EXEC sys.sp_addextendedproperty @name=N'MS_Description', @value=N'按顺序存放的定义标识', @level0type=N'SCHEMA', @level0name=N'dbo', @level1type=N'TABLE', @level1name=N'fn_jobs_trigger_receipt', @level2type=N'COLUMN', @level2name=N'JobSequence';
IF NOT EXISTS (SELECT 1 FROM sys.extended_properties WHERE major_id = OBJECT_ID(N'dbo.fn_jobs_trigger_receipt') AND minor_id = COLUMNPROPERTY(OBJECT_ID(N'dbo.fn_jobs_trigger_receipt'), N'CreatedAtUtc', 'ColumnId') AND name = N'MS_Description')
    EXEC sys.sp_addextendedproperty @name=N'MS_Description', @value=N'创建时间（UTC）', @level0type=N'SCHEMA', @level0name=N'dbo', @level1type=N'TABLE', @level1name=N'fn_jobs_trigger_receipt', @level2type=N'COLUMN', @level2name=N'CreatedAtUtc';
IF NOT EXISTS (SELECT 1 FROM sys.indexes WHERE object_id = OBJECT_ID(N'dbo.fn_jobs_trigger_receipt') AND name = N'IX_jobs_receipt_created')
CREATE INDEX IX_jobs_receipt_created ON fn_jobs_trigger_receipt (CreatedAtUtc, Id);
