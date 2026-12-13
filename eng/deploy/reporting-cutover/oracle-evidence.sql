-- 文件范围按租户、报表模块及任务限定，最新就绪文件排序与应用一致。
WITH requested AS (
    SELECT HEXTORAW(REPLACE('{{TENANT_ID}}', '-', '')) AS TenantId, HEXTORAW(REPLACE('{{TASK_ID}}', '-', '')) AS TaskId FROM DUAL
), primary_state AS (
    SELECT CASE WHEN SYS_CONTEXT('USERENV', 'DATABASE_ROLE') = 'PRIMARY' AND EXISTS (
        SELECT 1 FROM v$pdbs WHERE Con_Id = TO_NUMBER(SYS_CONTEXT('USERENV', 'CON_ID')) AND Open_Mode = 'READ WRITE'
    ) THEN 1 ELSE 0 END AS IsWritable FROM DUAL
), matching_files AS (
    SELECT f.Id, f.StatusKey, f.CreatedAtUtc, f.SizeBytes, f.ContentHash, f.OriginalFileName
    FROM fn_files_tenant_resource_file f CROSS JOIN requested r
    WHERE f.TenantId = r.TenantId AND f.OwnerModuleKey = 'reporting' AND f.ResourceId = r.TaskId
), file_counts AS (
    SELECT COUNT(*) AS Total, COUNT(CASE WHEN StatusKey = 'ready' THEN 1 END) AS Ready,
        COUNT(CASE WHEN StatusKey = 'pending' THEN 1 END) AS Pending
    FROM matching_files
), latest AS (
    SELECT Id, SizeBytes, ContentHash, OriginalFileName FROM matching_files
    WHERE StatusKey = 'ready' ORDER BY CreatedAtUtc DESC, Id DESC FETCH FIRST 1 ROW ONLY
)
SELECT CASE WHEN p.IsWritable = 0 THEN '-1'
    WHEN t.Id IS NULL AND counts.Total = 0 THEN 'null'
    ELSE JSON_OBJECT(
            'tenantId' VALUE REGEXP_REPLACE(LOWER(RAWTOHEX(r.TenantId)), '^(.{8})(.{4})(.{4})(.{4})(.{12})$', '\1-\2-\3-\4-\5'),
            'taskId' VALUE REGEXP_REPLACE(LOWER(RAWTOHEX(r.TaskId)), '^(.{8})(.{4})(.{4})(.{4})(.{12})$', '\1-\2-\3-\4-\5'),
            'taskExists' VALUE CASE WHEN t.Id IS NULL THEN 0 ELSE 1 END,
            'statusKey' VALUE t.StatusKey,
            'outputFileId' VALUE REGEXP_REPLACE(LOWER(RAWTOHEX(t.OutputFileId)), '^(.{8})(.{4})(.{4})(.{4})(.{12})$', '\1-\2-\3-\4-\5'),
            'recordedRowCount' VALUE t.RowCount,
            'hasLease' VALUE CASE WHEN t.LeaseId IS NOT NULL OR t.LeaseExpiresAtUtc IS NOT NULL THEN 1 ELSE 0 END,
            'fileCount' VALUE counts.Total,
            'readyFileCount' VALUE counts.Ready,
            'pendingFileCount' VALUE counts.Pending,
            'unresolvedFileCount' VALUE counts.Pending + counts.Ready - CASE WHEN EXISTS (
                SELECT 1 FROM fn_files_tenant_resource_file f
                WHERE f.Id = t.OutputFileId AND f.TenantId = r.TenantId AND f.OwnerModuleKey = 'reporting'
                    AND f.ResourceId = r.TaskId AND f.StatusKey = 'ready'
            ) THEN 1 ELSE 0 END,
            'latestReadyFileId' VALUE REGEXP_REPLACE(LOWER(RAWTOHEX(latest.Id)), '^(.{8})(.{4})(.{4})(.{4})(.{12})$', '\1-\2-\3-\4-\5'),
            'latestReadyBytes' VALUE latest.SizeBytes,
            'latestReadySha256' VALUE latest.ContentHash,
            'hasRowIdentityPrefix' VALUE CASE WHEN latest.Id IS NULL THEN NULL
                WHEN UTL_RAW.CAST_TO_RAW(SUBSTR(latest.OriginalFileName, 1, 15)) = UTL_RAW.CAST_TO_RAW('reporting-rows-')
                THEN 1 ELSE 0 END
            NULL ON NULL RETURNING VARCHAR2(4000)) END
FROM primary_state p CROSS JOIN requested r CROSS JOIN file_counts counts
LEFT JOIN fn_reporting_export_task t ON t.TenantId = r.TenantId AND t.Id = r.TaskId
LEFT JOIN latest ON 1 = 1;
