-- 累计失败阈值供终态更新原子判断，既有计划默认不限制。
DROP PROCEDURE IF EXISTS fn_jobs_total_failure_limit;
DELIMITER $$
CREATE PROCEDURE fn_jobs_total_failure_limit()
BEGIN
    IF NOT EXISTS (
        SELECT 1 FROM information_schema.COLUMNS
        WHERE TABLE_SCHEMA = DATABASE() AND TABLE_NAME = 'fn_jobs_schedule' AND COLUMN_NAME = 'TotalFailureLimit'
    ) THEN
        ALTER TABLE fn_jobs_schedule ADD COLUMN TotalFailureLimit int NULL COMMENT '累计失败暂停阈值，空值不限制';
    END IF;
END$$
DELIMITER ;
CALL fn_jobs_total_failure_limit();
DROP PROCEDURE IF EXISTS fn_jobs_total_failure_limit;
