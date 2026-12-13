-- 文件范围按租户、报表模块及任务限定，最新就绪文件排序与应用一致。
WITH requested AS (
    SELECT CAST(NULLIF('{{TENANT_ID}}', '') AS uuid) AS TenantId, CAST(NULLIF('{{TASK_ID}}', '') AS uuid) AS TaskId
), primary_state AS (
    SELECT CASE WHEN NOT pg_is_in_recovery() AND current_setting('transaction_read_only') = 'off'
        THEN 1 ELSE 0 END AS IsWritable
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
    WHERE StatusKey = 'ready' ORDER BY CreatedAtUtc DESC, Id DESC LIMIT 1
)
SELECT CASE WHEN p.IsWritable = 0 THEN '-1'
    WHEN t.Id IS NULL AND counts.Total = 0 THEN 'null'
    ELSE CAST(JSON_BUILD_OBJECT(
            'tenantId', CAST(r.TenantId AS text),
            'taskId', CAST(r.TaskId AS text),
            'taskExists', CASE WHEN t.Id IS NULL THEN 0 ELSE 1 END,
            'statusKey', t.StatusKey,
            'outputFileId', CAST(t.OutputFileId AS text),
            'recordedRowCount', t.RowCount,
            'hasLease', CASE WHEN t.LeaseId IS NOT NULL OR t.LeaseExpiresAtUtc IS NOT NULL THEN 1 ELSE 0 END,
            'fileCount', counts.Total,
            'readyFileCount', counts.Ready,
            'pendingFileCount', counts.Pending,
            'unresolvedFileCount', counts.Pending + counts.Ready - CASE WHEN EXISTS (
                SELECT 1 FROM fn_files_tenant_resource_file f
                WHERE f.Id = t.OutputFileId AND f.TenantId = r.TenantId AND f.OwnerModuleKey = 'reporting'
                    AND f.ResourceId = r.TaskId AND f.StatusKey = 'ready'
            ) THEN 1 ELSE 0 END,
            'latestReadyFileId', CAST(latest.Id AS text),
            'latestReadyBytes', latest.SizeBytes,
            'latestReadySha256', latest.ContentHash,
            'hasRowIdentityPrefix', CASE WHEN latest.Id IS NULL THEN NULL
                WHEN SUBSTR(latest.OriginalFileName, 1, 15) COLLATE "C" = 'reporting-rows-' THEN 1 ELSE 0 END) AS text) END
FROM primary_state p CROSS JOIN requested r CROSS JOIN file_counts counts
LEFT JOIN fn_reporting_export_task t ON t.TenantId = r.TenantId AND t.Id = r.TaskId
LEFT JOIN latest ON 1 = 1;
