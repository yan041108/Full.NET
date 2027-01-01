-- 414：按不可变活动版本记录奖励来源和额度，非每日任务申请不占用活动预算。
ALTER TABLE fn_points_grant_request ADD CampaignId RAW(16) NULL;
COMMENT ON COLUMN fn_points_grant_request.CampaignId IS '每日任务所属活动版本标识';
ALTER TABLE fn_points_grant_request ADD CampaignLimit NUMBER(19) NULL;
COMMENT ON COLUMN fn_points_grant_request.CampaignLimit IS '受理时的活动积分上限';
CREATE INDEX IX_fn_points_grant_request_TenantId_CampaignId ON fn_points_grant_request (TenantId, CampaignId);
