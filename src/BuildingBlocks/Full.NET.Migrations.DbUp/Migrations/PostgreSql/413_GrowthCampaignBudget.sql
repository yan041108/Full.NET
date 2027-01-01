-- 413：未审批过独立额度的旧活动按零额度处理，已有预占仍可复核。
ALTER TABLE fn_growth_campaign ADD COLUMN IF NOT EXISTS BudgetLimit bigint DEFAULT 0 NOT NULL;
COMMENT ON COLUMN fn_growth_campaign.BudgetLimit IS '独立复核的活动积分上限';
