-- 412：使用原件活动日汇总个人日常任务，切换计划不重置。
ALTER TABLE fn_points_grant_request ADD COLUMN IF NOT EXISTS ActivityDate int NULL;
COMMENT ON COLUMN fn_points_grant_request.ActivityDate IS '日常任务原件的活动日';
CREATE INDEX IF NOT EXISTS IX_fn_points_grant_request_TenantId_UserId_ActivityDate ON fn_points_grant_request (TenantId, UserId, ActivityDate);
-- 旧原件的说明由服务端固定生成为任务类型、八位活动日和奖励标识，不能按入账时间推算。
UPDATE fn_points_grant_request
SET ActivityDate = CAST(SUBSTR(Reason, CASE WHEN OperationKind = 'Login' THEN 7 ELSE 10 END, 8) AS int)
WHERE ActivityDate IS NULL AND OperationKind IN ('Login', 'Workflow');
