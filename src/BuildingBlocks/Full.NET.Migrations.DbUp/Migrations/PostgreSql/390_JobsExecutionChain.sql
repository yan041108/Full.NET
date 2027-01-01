-- 手动串行任务链只在执行记录保留快照，不修改既有任务定义与计划。
ALTER TABLE fn_jobs_execution ADD COLUMN IF NOT EXISTS ChainJson varchar(2000) NULL;
COMMENT ON COLUMN fn_jobs_execution.ChainJson IS '单次串行任务链的步骤、执行标识和定义版本快照，独立执行为空';
