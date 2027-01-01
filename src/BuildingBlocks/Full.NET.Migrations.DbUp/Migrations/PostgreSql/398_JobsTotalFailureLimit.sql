-- 累计失败阈值供终态更新原子判断，既有计划默认不限制。
ALTER TABLE fn_jobs_schedule ADD COLUMN IF NOT EXISTS TotalFailureLimit integer NULL;
COMMENT ON COLUMN fn_jobs_schedule.TotalFailureLimit IS '累计失败暂停阈值，空值不限制';
