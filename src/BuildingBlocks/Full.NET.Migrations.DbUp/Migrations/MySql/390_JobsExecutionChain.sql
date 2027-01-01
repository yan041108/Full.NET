-- 手动串行任务链只在执行记录保留快照，不修改既有任务定义与计划。
DROP PROCEDURE IF EXISTS fn_jobs_execution_chain;
DELIMITER $$
CREATE PROCEDURE fn_jobs_execution_chain()
BEGIN
    IF NOT EXISTS (
        SELECT 1 FROM information_schema.COLUMNS
        WHERE TABLE_SCHEMA = DATABASE() AND TABLE_NAME = 'fn_jobs_execution' AND COLUMN_NAME = 'ChainJson'
    ) THEN
        ALTER TABLE fn_jobs_execution ADD COLUMN ChainJson varchar(2000) NULL COMMENT '单次串行任务链的步骤、执行标识和定义版本快照，独立执行为空';
    END IF;
END$$
DELIMITER ;
CALL fn_jobs_execution_chain();
DROP PROCEDURE IF EXISTS fn_jobs_execution_chain;
