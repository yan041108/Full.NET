-- Enable CDC for fn_messaging_outbox_event.
-- Privileged ops script: must NOT be run by DbUp, API, or Worker bootstrap.
-- Stable capture instance: fullnet_fn_messaging_outbox_event

SET NOCOUNT ON;

IF NOT EXISTS (SELECT 1 FROM sys.databases WHERE name = DB_NAME() AND is_cdc_enabled = 1)
BEGIN
    RAISERROR(N'Database-level CDC is not enabled. Enable CDC on the database before running this script.', 16, 1);
    RETURN;
END;

IF OBJECT_ID(N'dbo.fn_messaging_outbox_event', N'U') IS NULL
BEGIN
    RAISERROR(N'Table dbo.fn_messaging_outbox_event does not exist. Apply migration 091 first.', 16, 1);
    RETURN;
END;

-- 同名实例可能指向其他表，重复部署时必须先核对真实来源。
IF EXISTS (SELECT 1 FROM cdc.change_tables WHERE capture_instance = N'fullnet_fn_messaging_outbox_event'
    AND source_object_id <> OBJECT_ID(N'dbo.fn_messaging_outbox_event', N'U'))
    THROW 51001, N'正式捕获实例已绑定其他源表，请核对数据库与捕获实例。', 1;

IF NOT EXISTS
(
    SELECT 1
    FROM cdc.change_tables
    WHERE capture_instance = N'fullnet_fn_messaging_outbox_event'
)
BEGIN
    EXEC sys.sp_cdc_enable_table
        @source_schema = N'dbo',
        @source_name = N'fn_messaging_outbox_event',
        @role_name = NULL,
        @capture_instance = N'fullnet_fn_messaging_outbox_event',
        @supports_net_changes = 0;
END;

SELECT capture.capture_instance, schemas.name AS SourceSchema, tables.name AS SourceTable, capture.start_lsn
FROM cdc.change_tables capture
JOIN sys.tables tables ON tables.object_id = capture.source_object_id
JOIN sys.schemas schemas ON schemas.schema_id = tables.schema_id
WHERE capture.capture_instance = N'fullnet_fn_messaging_outbox_event';
