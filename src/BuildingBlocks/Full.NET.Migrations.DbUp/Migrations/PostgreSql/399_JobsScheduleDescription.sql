-- 计划说明只用于后台识别和检索，已有计划保持为空。
ALTER TABLE fn_jobs_schedule ADD COLUMN IF NOT EXISTS Description varchar(500) NULL;
COMMENT ON COLUMN fn_jobs_schedule.Description IS '调度计划说明，最多 500 个字符';
