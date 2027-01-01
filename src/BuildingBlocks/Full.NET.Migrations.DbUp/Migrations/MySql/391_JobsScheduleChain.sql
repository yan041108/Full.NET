-- 定时串行任务链仅保存任务顺序，不改动既有计划。
DROP PROCEDURE IF EXISTS fn_jobs_schedule_chain;
DELIMITER $$
CREATE PROCEDURE fn_jobs_schedule_chain()
BEGIN
    IF NOT EXISTS (
        SELECT 1 FROM information_schema.COLUMNS
        WHERE TABLE_SCHEMA = DATABASE() AND TABLE_NAME = 'fn_jobs_schedule' AND COLUMN_NAME = 'SuccessorIdsJson'
    ) THEN
        ALTER TABLE fn_jobs_schedule ADD COLUMN SuccessorIdsJson varchar(2000) NULL COMMENT '定时串行任务链的后继定义标识数组，按执行顺序保存，独立计划为空';
    END IF;
END$$
DELIMITER ;
CALL fn_jobs_schedule_chain();
DROP PROCEDURE IF EXISTS fn_jobs_schedule_chain;
