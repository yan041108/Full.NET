-- 定时串行任务链仅保存任务顺序，不改动既有计划。
ALTER TABLE fn_jobs_schedule ADD COLUMN IF NOT EXISTS SuccessorIdsJson varchar(2000) NULL;
COMMENT ON COLUMN fn_jobs_schedule.SuccessorIdsJson IS '定时串行任务链的后继定义标识数组，按执行顺序保存，独立计划为空';
