-- 414：按不可变活动版本记录奖励来源和额度，非每日任务申请不占用活动预算。
IF COL_LENGTH(N'dbo.fn_points_grant_request', N'CampaignId') IS NULL
    ALTER TABLE dbo.fn_points_grant_request ADD CampaignId uniqueidentifier NULL;
IF NOT EXISTS (SELECT 1 FROM sys.extended_properties WHERE major_id = OBJECT_ID(N'dbo.fn_points_grant_request')
    AND minor_id = COLUMNPROPERTY(OBJECT_ID(N'dbo.fn_points_grant_request'), N'CampaignId', 'ColumnId') AND name = N'MS_Description')
    EXEC sys.sp_addextendedproperty @name=N'MS_Description', @value=N'每日任务所属活动版本标识',
        @level0type=N'SCHEMA', @level0name=N'dbo', @level1type=N'TABLE', @level1name=N'fn_points_grant_request',
        @level2type=N'COLUMN', @level2name=N'CampaignId';
IF COL_LENGTH(N'dbo.fn_points_grant_request', N'CampaignLimit') IS NULL
    ALTER TABLE dbo.fn_points_grant_request ADD CampaignLimit bigint NULL;
IF NOT EXISTS (SELECT 1 FROM sys.extended_properties WHERE major_id = OBJECT_ID(N'dbo.fn_points_grant_request')
    AND minor_id = COLUMNPROPERTY(OBJECT_ID(N'dbo.fn_points_grant_request'), N'CampaignLimit', 'ColumnId') AND name = N'MS_Description')
    EXEC sys.sp_addextendedproperty @name=N'MS_Description', @value=N'受理时的活动积分上限',
        @level0type=N'SCHEMA', @level0name=N'dbo', @level1type=N'TABLE', @level1name=N'fn_points_grant_request',
        @level2type=N'COLUMN', @level2name=N'CampaignLimit';
GO
IF NOT EXISTS (SELECT 1 FROM sys.indexes WHERE object_id = OBJECT_ID(N'dbo.fn_points_grant_request') AND name = N'IX_fn_points_grant_request_TenantId_CampaignId')
    CREATE INDEX IX_fn_points_grant_request_TenantId_CampaignId ON fn_points_grant_request (TenantId, CampaignId);
