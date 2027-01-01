-- 计划说明只用于后台识别和检索，已有计划保持为空。
DROP PROCEDURE IF EXISTS fn_jobs_schedule_description;
DELIMITER $$
CREATE PROCEDURE fn_jobs_schedule_description()
BEGIN
    IF NOT EXISTS (
        SELECT 1 FROM information_schema.COLUMNS
        WHERE TABLE_SCHEMA = DATABASE() AND TABLE_NAME = 'fn_jobs_schedule' AND COLUMN_NAME = 'Description'
    ) THEN
        ALTER TABLE fn_jobs_schedule ADD COLUMN Description varchar(500) NULL COMMENT '调度计划说明，最多 500 个字符';
    END IF;
END$$
DELIMITER ;
CALL fn_jobs_schedule_description();
DROP PROCEDURE IF EXISTS fn_jobs_schedule_description;
