-- 412：使用原件活动日汇总个人日常任务，切换计划不重置。
DROP PROCEDURE IF EXISTS fn_points_daily_columns;
DELIMITER $$
CREATE PROCEDURE fn_points_daily_columns()
BEGIN
    IF NOT EXISTS (SELECT 1 FROM information_schema.COLUMNS
        WHERE TABLE_SCHEMA = DATABASE() AND TABLE_NAME = 'fn_points_grant_request' AND COLUMN_NAME = 'ActivityDate') THEN
        ALTER TABLE fn_points_grant_request ADD COLUMN ActivityDate int NULL COMMENT '日常任务原件的活动日';
    END IF;
    IF NOT EXISTS (SELECT 1 FROM information_schema.STATISTICS
        WHERE TABLE_SCHEMA = DATABASE() AND TABLE_NAME = 'fn_points_grant_request' AND INDEX_NAME = 'IX_fn_points_grant_request_TenantId_UserId_ActivityDate') THEN
        CREATE INDEX IX_fn_points_grant_request_TenantId_UserId_ActivityDate ON fn_points_grant_request (TenantId, UserId, ActivityDate);
    END IF;
END$$
DELIMITER ;
CALL fn_points_daily_columns();
DROP PROCEDURE IF EXISTS fn_points_daily_columns;
-- 旧原件的说明由服务端固定生成为任务类型、八位活动日和奖励标识，不能按入账时间推算。
UPDATE fn_points_grant_request
SET ActivityDate = CAST(SUBSTR(Reason, CASE WHEN OperationKind = 'Login' THEN 7 ELSE 10 END, 8) AS SIGNED)
WHERE ActivityDate IS NULL AND OperationKind IN ('Login', 'Workflow');
