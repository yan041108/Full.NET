-- 388：通知 Worker 通过固定过程取得行锁，避免获得政策表和意图表的修改权限。
CREATE PROCEDURE fn_notifications_lock_quota_policy(IN p_Id BINARY(16), IN p_TenantScopeKey VARCHAR(64))
SQL SECURITY DEFINER
SELECT Id FROM fn_notifications_quota_policy
WHERE Id = p_Id AND IsEnabled = 1 AND TenantScopeKey IN (p_TenantScopeKey COLLATE utf8mb4_bin, 'host')
FOR UPDATE;
CREATE PROCEDURE fn_notifications_lock_send_intent(IN p_Id BINARY(16), IN p_TenantScopeKey VARCHAR(64))
SQL SECURITY DEFINER
SELECT Id FROM fn_notifications_intent
WHERE Id = p_Id AND TenantScopeKey = p_TenantScopeKey COLLATE utf8mb4_bin AND StatusKey <> 'revoked'
FOR UPDATE;
