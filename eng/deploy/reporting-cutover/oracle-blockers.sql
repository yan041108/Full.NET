SELECT CASE WHEN p.IsWritable = 0 THEN '-1'
    ELSE REGEXP_REPLACE(LOWER(RAWTOHEX(b.TenantId)), '^(.{8})(.{4})(.{4})(.{4})(.{12})$', '\1-\2-\3-\4-\5') || CHR(9)
        || REGEXP_REPLACE(LOWER(RAWTOHEX(b.ResourceId)), '^(.{8})(.{4})(.{4})(.{4})(.{12})$', '\1-\2-\3-\4-\5') || CHR(9)
        || b.HasUnfinishedTask || b.HasTaskLease || b.HasPendingUpload || b.HasUnboundReadyFile END
FROM primary_state p
LEFT JOIN blocking_resources b ON p.IsWritable = 1
WHERE p.IsWritable = 0 OR (b.ResourceId IS NOT NULL{{FILTER}})
ORDER BY b.TenantId, b.ResourceId FETCH FIRST {{TAKE}} ROWS ONLY;
