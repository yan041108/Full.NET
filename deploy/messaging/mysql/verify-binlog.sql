-- 只读部署预检。必须检查全局值，避免当前会话的设置掩盖新连接的默认值。
SHOW GLOBAL VARIABLES
WHERE Variable_name IN ('log_bin', 'binlog_format', 'binlog_row_image', 'server_id',
    'binlog_expire_logs_seconds', 'gtid_mode', 'binlog_order_commits',
    'performance_schema', 'performance_schema_events_transactions_history_long_size');

-- 对齐 Worker 的源端时间观测条件。配置满足仍需核验实际 Connect 位点、事务历史和恢复窗口。
-- server_id 跨实例唯一性、两个 Connector 的客户端 ID 和最大中断预算由部署侧另行核对。
SELECT
    CASE WHEN @@GLOBAL.log_bin = 1 AND @@GLOBAL.binlog_format = 'ROW'
          AND @@GLOBAL.binlog_row_image = 'FULL' AND @@GLOBAL.server_id > 0
        THEN 'configured' ELSE 'blocked' END AS RowCapture,
    CASE WHEN @@GLOBAL.binlog_expire_logs_seconds = 0 THEN 'manual_review'
         WHEN @@GLOBAL.binlog_expire_logs_seconds < 86400 THEN 'below_24h'
         ELSE 'at_least_24h' END AS RetentionPolicy,
    CASE WHEN @@GLOBAL.log_bin = 1 AND @@GLOBAL.gtid_mode = 'ON'
          AND @@GLOBAL.binlog_order_commits = 1
          AND REGEXP_LIKE(@@GLOBAL.gtid_executed, CONCAT('^', @@GLOBAL.server_uuid, ':1(-([2-9]|[1-9][0-9]+))?$'), 'i')
        THEN 'configured' ELSE 'unknown' END AS GtidCheckpoint,
    CASE WHEN @@GLOBAL.performance_schema = 1
          AND @@GLOBAL.performance_schema_events_transactions_history_long_size BETWEEN 1 AND 10000
          AND (SELECT VARIABLE_VALUE + 0 FROM performance_schema.global_status WHERE VARIABLE_NAME = 'Uptime') < 18446743
          AND EXISTS (SELECT 1 FROM performance_schema.setup_consumers
                      WHERE NAME = 'events_transactions_history_long' AND ENABLED = 'YES')
          AND EXISTS (SELECT 1 FROM performance_schema.setup_instruments
                      WHERE NAME = 'transaction' AND ENABLED = 'YES' AND TIMED = 'YES')
        THEN 'configured' ELSE 'unknown' END AS TransactionTiming;
