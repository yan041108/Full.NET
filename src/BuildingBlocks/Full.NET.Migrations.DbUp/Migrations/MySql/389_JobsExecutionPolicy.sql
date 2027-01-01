-- 任务定义的可选执行策略。保留既有任务的 Worker 默认行为，所有列均可为空。
DROP PROCEDURE IF EXISTS fn_jobs_execution_policy;
DELIMITER $$
CREATE PROCEDURE fn_jobs_execution_policy()
BEGIN
    IF NOT EXISTS (
        SELECT 1 FROM information_schema.COLUMNS
        WHERE TABLE_SCHEMA = DATABASE() AND TABLE_NAME = 'fn_jobs_definition' AND COLUMN_NAME = 'RetryCount'
    ) THEN
        ALTER TABLE fn_jobs_definition ADD COLUMN RetryCount int NULL COMMENT '失败后最多重试次数（0–9），空值沿用 Worker 策略';
    END IF;
    IF NOT EXISTS (
        SELECT 1 FROM information_schema.COLUMNS
        WHERE TABLE_SCHEMA = DATABASE() AND TABLE_NAME = 'fn_jobs_definition' AND COLUMN_NAME = 'RetryDelaySeconds'
    ) THEN
        ALTER TABLE fn_jobs_definition ADD COLUMN RetryDelaySeconds int NULL COMMENT '首次重试基础间隔秒数（1–86400），空值沿用 Worker 策略';
    END IF;
    IF NOT EXISTS (
        SELECT 1 FROM information_schema.COLUMNS
        WHERE TABLE_SCHEMA = DATABASE() AND TABLE_NAME = 'fn_jobs_definition' AND COLUMN_NAME = 'ExecutionTimeoutSeconds'
    ) THEN
        ALTER TABLE fn_jobs_definition ADD COLUMN ExecutionTimeoutSeconds int NULL COMMENT '每次执行超时秒数（1–86400），空值不加任务级时限';
    END IF;
END$$
DELIMITER ;
CALL fn_jobs_execution_policy();
DROP PROCEDURE IF EXISTS fn_jobs_execution_policy;
