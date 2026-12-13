-- 游标和排序使用原生 UUID 顺序，输出时间保留到微秒。
WITH requested AS (
    SELECT HEXTORAW(REPLACE('{{TENANT_ID}}', '-', '')) AS TenantId, HEXTORAW(REPLACE('{{TASK_ID}}', '-', '')) AS TaskId,
        HEXTORAW(REPLACE('{{AFTER_FILE_ID}}', '-', '')) AS AfterFileId FROM DUAL
), primary_state AS (
    SELECT CASE WHEN SYS_CONTEXT('USERENV', 'DATABASE_ROLE') = 'PRIMARY' AND EXISTS (
        SELECT 1 FROM v$pdbs WHERE Con_Id = TO_NUMBER(SYS_CONTEXT('USERENV', 'CON_ID')) AND Open_Mode = 'READ WRITE'
    ) THEN 1 ELSE 0 END AS IsWritable FROM DUAL
)
SELECT CASE WHEN p.IsWritable = 0 THEN '-1'
    ELSE REGEXP_REPLACE(LOWER(RAWTOHEX(f.Id)), '^(.{8})(.{4})(.{4})(.{4})(.{12})$', '\1-\2-\3-\4-\5') || CHR(9) || f.StatusKey || CHR(9) || TO_CHAR(f.SizeBytes) || CHR(9) || f.ContentHash || CHR(9)
        || TO_CHAR(f.CreatedAtUtc, 'YYYY-MM-DD"T"HH24:MI:SS.FF6"Z"') || CHR(9)
        || CASE WHEN t.OutputFileId = f.Id THEN '1' ELSE '0' END END
FROM primary_state p CROSS JOIN requested r
LEFT JOIN fn_files_tenant_resource_file f
    ON p.IsWritable = 1 AND f.TenantId = r.TenantId AND f.ResourceId = r.TaskId
    AND f.OwnerModuleKey = 'reporting' AND f.StatusKey IN ('pending', 'ready')
    AND (r.AfterFileId IS NULL OR f.Id > r.AfterFileId)
LEFT JOIN fn_reporting_export_task t ON t.TenantId = f.TenantId AND t.Id = f.ResourceId
WHERE p.IsWritable = 0 OR f.Id IS NOT NULL
ORDER BY f.Id FETCH FIRST {{TAKE}} ROWS ONLY;
