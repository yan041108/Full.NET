-- 周期派发和 Worker 领取沿用任务定义的并发限制，空值由原并行开关决定。
DROP PROCEDURE IF EXISTS fn_jobs_definition_concurrency_limit;
DELIMITER $$
CREATE PROCEDURE fn_jobs_definition_concurrency_limit()
BEGIN
    IF NOT EXISTS (
        SELECT 1 FROM information_schema.COLUMNS
        WHERE TABLE_SCHEMA = DATABASE() AND TABLE_NAME = 'fn_jobs_definition' AND COLUMN_NAME = 'MaxConcurrentExecutions'
    ) THEN
        ALTER TABLE fn_jobs_definition ADD COLUMN MaxConcurrentExecutions int NULL COMMENT '并发上限，空值沿用并行开关';
    END IF;
END$$
DELIMITER ;
CALL fn_jobs_definition_concurrency_limit();
DROP PROCEDURE IF EXISTS fn_jobs_definition_concurrency_limit;
