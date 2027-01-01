-- 通过已有管理连接在 CDB$ROOT 执行。输出一个 JSON 对象，仅查询 Oracle 动态性能视图。
WHENEVER OSERROR EXIT FAILURE
WHENEVER SQLERROR EXIT FAILURE
SET ECHO OFF
SET FEEDBACK OFF
SET HEADING OFF
SET PAGESIZE 0
SET VERIFY OFF
SET LINESIZE 32767
SET LONG 32767
SET LONGCHUNKSIZE 32767
SET TRIMOUT ON
SET SQLBLANKLINES ON

SELECT JSON_OBJECT(
    'schemaVersion' VALUE 2,
    'capturedAtUtc' VALUE TO_CHAR(SYS_EXTRACT_UTC(SYSTIMESTAMP), 'YYYY-MM-DD"T"HH24:MI:SS.FF3"Z"'),
    'databaseId' VALUE TO_CHAR(dbid, 'TM9'),
    'databaseUniqueName' VALUE db_unique_name,
    'container' VALUE SYS_CONTEXT('USERENV', 'CON_NAME'),
    'role' VALUE database_role,
    'openMode' VALUE open_mode,
    'protectionMode' VALUE protection_mode,
    'protectionLevel' VALUE protection_level,
    'switchoverStatus' VALUE switchover_status,
    'currentScn' VALUE TO_CHAR(current_scn, 'TM9'),
    'pdbs' VALUE COALESCE((
        SELECT JSON_ARRAYAGG(JSON_OBJECT(
            'name' VALUE name,
            'guid' VALUE LOWER(RAWTOHEX(guid)),
            'openMode' VALUE open_mode,
            'restricted' VALUE restricted
        ) ORDER BY name RETURNING CLOB)
        FROM v$pdbs WHERE con_id > 2
    ), TO_CLOB('[]')) FORMAT JSON,
    'physicalDestinations' VALUE COALESCE((
        SELECT JSON_ARRAYAGG(JSON_OBJECT(
            'databaseUniqueName' VALUE db_unique_name,
            'status' VALUE status,
            'recoveryMode' VALUE recovery_mode,
            'gapStatus' VALUE gap_status,
            'synchronized' VALUE synchronized
        ) ORDER BY dest_id RETURNING CLOB)
        FROM v$archive_dest_status WHERE type = 'PHYSICAL' AND status <> 'INACTIVE'
    ), TO_CLOB('[]')) FORMAT JSON,
    'redoLag' VALUE COALESCE((
        SELECT JSON_ARRAYAGG(JSON_OBJECT(
            'sourceDatabaseUniqueName' VALUE source_db_unique_name,
            'name' VALUE name,
            'value' VALUE value,
            'datumTime' VALUE datum_time,
            'timeComputed' VALUE time_computed
        ) ORDER BY name, source_db_unique_name RETURNING CLOB)
        FROM v$dataguard_stats WHERE name IN ('apply lag', 'transport lag') AND con_id = 0
    ), TO_CLOB('[]')) FORMAT JSON,
    -- 选择最近一次介质恢复的实际应用时间，供同一复制方向的两次采样比较。
    'redoApply' VALUE (
        SELECT JSON_OBJECT(
            'recoveryStartedAt' VALUE TO_CHAR(MAX(r.start_time), 'YYYY-MM-DD"T"HH24:MI:SS'),
            'lastAppliedRedoAt' VALUE TO_CHAR(
                MAX(r.timestamp) KEEP (DENSE_RANK LAST ORDER BY r.start_time),
                'YYYY-MM-DD"T"HH24:MI:SS')
        )
        FROM v$recovery_progress r
        WHERE r.type = 'MEDIA RECOVERY' AND r.item = 'Last Applied Redo'
          AND r.con_id IN (0, 1) AND r.start_time IS NOT NULL
    ) FORMAT JSON
    RETURNING CLOB
)
FROM v$database;

EXIT SUCCESS
