-- 395：只允许通知 Worker 锁定投递对应的绑定，无需授予绑定表更新权限。
CREATE PROCEDURE fn_notifications_lock_wechat_binding(IN p_Scope VARCHAR(64), IN p_UserId BINARY(16), IN p_AppId VARCHAR(32))
SQL SECURITY DEFINER
SELECT Id FROM fn_notifications_wechat_miniprogram_binding
WHERE TenantScopeKey = p_Scope COLLATE utf8mb4_bin AND UserId = p_UserId AND AppId = p_AppId COLLATE utf8mb4_bin
FOR UPDATE;
