SELECT CASE WHEN p.IsWritable = 0 THEN '-1'
    ELSE CAST(b.TenantId AS text) || CHR(9)
        || CAST(b.ResourceId AS text) || CHR(9)
        || b.HasUnfinishedTask || b.HasTaskLease || b.HasPendingUpload || b.HasUnboundReadyFile END
FROM primary_state p
LEFT JOIN blocking_resources b ON p.IsWritable = 1
WHERE p.IsWritable = 0 OR (b.ResourceId IS NOT NULL{{FILTER}})
ORDER BY b.TenantId, b.ResourceId LIMIT {{TAKE}};
