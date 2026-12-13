-- 按租户和任务合并阻断原因，孤立文件也必须纳入计数。
WITH task_reasons AS (
    SELECT TenantId, Id AS ResourceId,
        CASE WHEN StatusKey IS NULL OR UTL_RAW.CAST_TO_RAW(StatusKey) NOT IN (
            UTL_RAW.CAST_TO_RAW('succeeded'), UTL_RAW.CAST_TO_RAW('failed'), UTL_RAW.CAST_TO_RAW('canceled')) THEN 1 ELSE 0 END AS HasUnfinishedTask,
        CASE WHEN LeaseId IS NOT NULL OR LeaseExpiresAtUtc IS NOT NULL THEN 1 ELSE 0 END AS HasTaskLease
    FROM fn_reporting_export_task
), resource_reasons AS (
    SELECT TenantId, ResourceId, HasUnfinishedTask, HasTaskLease, 0 AS HasPendingUpload, 0 AS HasUnboundReadyFile
    FROM task_reasons
    WHERE HasUnfinishedTask = 1 OR HasTaskLease = 1
    UNION ALL
    SELECT f.TenantId, f.ResourceId, 0, 0,
        CASE WHEN f.StatusKey = 'pending' THEN 1 ELSE 0 END,
        CASE WHEN f.StatusKey = 'ready' THEN 1 ELSE 0 END
    FROM fn_files_tenant_resource_file f
    WHERE f.OwnerModuleKey = 'reporting' AND (
        f.StatusKey = 'pending' OR (f.StatusKey = 'ready' AND NOT EXISTS (
            SELECT 1 FROM fn_reporting_export_task t
            WHERE t.TenantId = f.TenantId AND t.Id = f.ResourceId AND t.OutputFileId = f.Id
        ))
    )
), blocking_resources AS (
    SELECT TenantId, ResourceId, MAX(HasUnfinishedTask) AS HasUnfinishedTask, MAX(HasTaskLease) AS HasTaskLease,
        MAX(HasPendingUpload) AS HasPendingUpload, MAX(HasUnboundReadyFile) AS HasUnboundReadyFile
    FROM resource_reasons
    GROUP BY TenantId, ResourceId
), primary_state AS (
    SELECT CASE WHEN SYS_CONTEXT('USERENV', 'DATABASE_ROLE') = 'PRIMARY' AND EXISTS (
        SELECT 1 FROM v$pdbs WHERE Con_Id = TO_NUMBER(SYS_CONTEXT('USERENV', 'CON_ID')) AND Open_Mode = 'READ WRITE'
    ) THEN 1 ELSE 0 END AS IsWritable FROM DUAL
)
-- Result projection
SELECT CASE WHEN IsWritable = 1 THEN (SELECT COUNT(*) FROM blocking_resources) ELSE -1 END FROM primary_state;
