-- 由数据库管理员在 CDC 源库执行。业务账号仅调用返回秒数的函数。
BEGIN;
SET LOCAL search_path = pg_catalog;
CREATE SCHEMA IF NOT EXISTS fullnet_cdc_monitor;
REVOKE ALL ON SCHEMA fullnet_cdc_monitor FROM PUBLIC;

DO $check$
BEGIN
    IF NOT EXISTS (
        SELECT 1 FROM pg_namespace
        WHERE nspname = 'fullnet_cdc_monitor' AND nspowner = current_user::regrole
    ) OR EXISTS (
        SELECT 1 FROM pg_namespace n
        CROSS JOIN LATERAL aclexplode(COALESCE(n.nspacl, acldefault('n', n.nspowner))) a
        WHERE n.nspname = 'fullnet_cdc_monitor' AND a.privilege_type = 'CREATE'
          AND a.grantee <> n.nspowner
    ) THEN
        RAISE EXCEPTION 'fullnet_cdc_monitor must only be writable by the deployment owner';
    END IF;
END
$check$;

CREATE EXTENSION IF NOT EXISTS pg_walinspect WITH SCHEMA fullnet_cdc_monitor;
DO $check$
BEGIN
    IF NOT EXISTS (
        SELECT 1 FROM pg_extension
        WHERE extname = 'pg_walinspect'
          AND extnamespace = 'fullnet_cdc_monitor'::regnamespace
          AND extowner = current_user::regrole
    ) THEN
        RAISE EXCEPTION 'pg_walinspect must be installed in fullnet_cdc_monitor';
    END IF;
END
$check$;

CREATE OR REPLACE FUNCTION fullnet_cdc_monitor.source_lag_seconds(p_position bigint)
RETURNS double precision
LANGUAGE plpgsql
SECURITY DEFINER
SET search_path = pg_catalog
AS $lag$
DECLARE
    captured pg_lsn;
    flushed pg_lsn;
    captured_time timestamptz;
    latest_time timestamptz;
BEGIN
    IF p_position IS NULL OR p_position <= 8192 OR pg_is_in_recovery()
        OR current_setting('track_commit_timestamp') <> 'on' THEN
        RETURN NULL;
    END IF;
    captured := '0/0'::pg_lsn + p_position::numeric;
    flushed := pg_current_wal_flush_lsn();
    -- 只读取有界范围。落后过大、跨越日志回收或无法精确定位提交时返回未知。
    IF captured > flushed OR flushed - captured > 1040384 THEN
        RETURN NULL;
    END IF;

    WITH commits AS MATERIALIZED (
        SELECT end_lsn, xid
        FROM fullnet_cdc_monitor.pg_get_wal_records_info(captured - 8192::numeric, flushed)
        WHERE resource_manager = 'Transaction'
            AND record_type = 'COMMIT'
            AND end_lsn >= captured
    )
    SELECT pg_xact_commit_timestamp((SELECT xid FROM commits WHERE end_lsn = captured)),
           pg_xact_commit_timestamp((SELECT xid FROM commits ORDER BY end_lsn DESC LIMIT 1))
    INTO captured_time, latest_time;

    IF latest_time >= captured_time THEN
        RETURN EXTRACT(EPOCH FROM latest_time - captured_time)::double precision;
    END IF;
    RETURN NULL;
EXCEPTION
    WHEN invalid_parameter_value OR undefined_file THEN
        -- WAL 回收可能发生在探测和读取之间。
        RETURN NULL;
END
$lag$;

REVOKE ALL ON FUNCTION fullnet_cdc_monitor.source_lag_seconds(bigint) FROM PUBLIC;
COMMIT;
