-- 周期派发和 Worker 领取沿用任务定义的并发限制，空值由原并行开关决定。
ALTER TABLE fn_jobs_definition ADD COLUMN IF NOT EXISTS MaxConcurrentExecutions integer NULL;
COMMENT ON COLUMN fn_jobs_definition.MaxConcurrentExecutions IS '并发上限，空值沿用并行开关';
