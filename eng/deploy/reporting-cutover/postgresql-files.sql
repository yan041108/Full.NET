-- 游标和排序使用原生 UUID 顺序，输出时间保留到微秒。
WITH requested AS (
    SELECT CAST(NULLIF('{{TENANT_ID}}', '') AS uuid) AS TenantId, CAST(NULLIF('{{TASK_ID}}', '') AS uuid) AS TaskId,
        CAST(NULLIF('{{AFTER_FILE_ID}}', '') AS uuid) AS AfterFileId
), primary_state AS (
    SELECT CASE WHEN NOT pg_is_in_recovery() AND current_setting('transaction_read_only') = 'off'
        THEN 1 ELSE 0 END AS IsWritable
)
SELECT CASE WHEN p.IsWritable = 0 THEN '-1'
    ELSE CAST(f.Id AS text) || CHR(9) || f.StatusKey || CHR(9) || CAST(f.SizeBytes AS text) || CHR(9) || f.ContentHash || CHR(9)
        || TO_CHAR(f.CreatedAtUtc, 'YYYY-MM-DD"T"HH24:MI:SS.US"Z"') || CHR(9)
        || CASE WHEN t.OutputFileId = f.Id THEN '1' ELSE '0' END END
FROM primary_state p CROSS JOIN requested r
LEFT JOIN fn_files_tenant_resource_file f
    ON p.IsWritable = 1 AND f.TenantId = r.TenantId AND f.ResourceId = r.TaskId
    AND f.OwnerModuleKey = 'reporting' AND f.StatusKey IN ('pending', 'ready')
    AND (r.AfterFileId IS NULL OR f.Id > r.AfterFileId)
LEFT JOIN fn_reporting_export_task t ON t.TenantId = f.TenantId AND t.Id = f.ResourceId
WHERE p.IsWritable = 0 OR f.Id IS NOT NULL
ORDER BY f.Id LIMIT {{TAKE}};
