-- 任务定义的可选执行策略。保留既有任务的 Worker 默认行为，所有列均可为空。
ALTER TABLE fn_jobs_definition ADD COLUMN IF NOT EXISTS RetryCount integer NULL;
COMMENT ON COLUMN fn_jobs_definition.RetryCount IS '失败后最多重试次数（0–9），空值沿用 Worker 策略';
ALTER TABLE fn_jobs_definition ADD COLUMN IF NOT EXISTS RetryDelaySeconds integer NULL;
COMMENT ON COLUMN fn_jobs_definition.RetryDelaySeconds IS '首次重试基础间隔秒数（1–86400），空值沿用 Worker 策略';
ALTER TABLE fn_jobs_definition ADD COLUMN IF NOT EXISTS ExecutionTimeoutSeconds integer NULL;
COMMENT ON COLUMN fn_jobs_definition.ExecutionTimeoutSeconds IS '每次执行超时秒数（1–86400），空值不加任务级时限';
