-- 412：使用原件活动日汇总个人日常任务，切换计划不重置。
IF COL_LENGTH(N'dbo.fn_points_grant_request', N'ActivityDate') IS NULL
    ALTER TABLE dbo.fn_points_grant_request ADD ActivityDate int NULL;
IF NOT EXISTS (SELECT 1 FROM sys.extended_properties WHERE major_id = OBJECT_ID(N'dbo.fn_points_grant_request')
    AND minor_id = COLUMNPROPERTY(OBJECT_ID(N'dbo.fn_points_grant_request'), N'ActivityDate', 'ColumnId') AND name = N'MS_Description')
    EXEC sys.sp_addextendedproperty @name=N'MS_Description', @value=N'日常任务原件的活动日',
        @level0type=N'SCHEMA', @level0name=N'dbo', @level1type=N'TABLE', @level1name=N'fn_points_grant_request',
        @level2type=N'COLUMN', @level2name=N'ActivityDate';
GO
IF NOT EXISTS (SELECT 1 FROM sys.indexes WHERE object_id = OBJECT_ID(N'dbo.fn_points_grant_request') AND name = N'IX_fn_points_grant_request_TenantId_UserId_ActivityDate')
    CREATE INDEX IX_fn_points_grant_request_TenantId_UserId_ActivityDate ON fn_points_grant_request (TenantId, UserId, ActivityDate);
-- 旧原件的说明由服务端固定生成为任务类型、八位活动日和奖励标识，不能按入账时间推算。
UPDATE fn_points_grant_request
SET ActivityDate = CAST(SUBSTRING(Reason, CASE WHEN OperationKind = 'Login' THEN 7 ELSE 10 END, 8) AS int)
WHERE ActivityDate IS NULL AND OperationKind IN ('Login', 'Workflow');
