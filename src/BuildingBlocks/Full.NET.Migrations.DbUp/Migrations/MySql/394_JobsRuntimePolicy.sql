-- 调度策略、尝试明细和重跑回执。既有计划不设置上限。
DROP PROCEDURE IF EXISTS fn_jobs_runtime_policy;
DELIMITER $$
CREATE PROCEDURE fn_jobs_runtime_policy()
BEGIN
    IF NOT EXISTS (SELECT 1 FROM information_schema.COLUMNS
        WHERE TABLE_SCHEMA = DATABASE() AND TABLE_NAME = 'fn_jobs_schedule' AND COLUMN_NAME = 'SchedulePolicyJson') THEN
        ALTER TABLE `fn_jobs_schedule` ADD COLUMN `SchedulePolicyJson` varchar(1000) NULL COMMENT '计划执行策略，空值继承任务定义';
    END IF;
    IF NOT EXISTS (SELECT 1 FROM information_schema.COLUMNS
        WHERE TABLE_SCHEMA = DATABASE() AND TABLE_NAME = 'fn_jobs_schedule' AND COLUMN_NAME = 'FailureLimit') THEN
        ALTER TABLE `fn_jobs_schedule` ADD COLUMN `FailureLimit` int NULL COMMENT '连续失败暂停阈值，空值不限制';
    END IF;
    IF NOT EXISTS (SELECT 1 FROM information_schema.COLUMNS
        WHERE TABLE_SCHEMA = DATABASE() AND TABLE_NAME = 'fn_jobs_schedule' AND COLUMN_NAME = 'FailureStreak') THEN
        ALTER TABLE `fn_jobs_schedule` ADD COLUMN `FailureStreak` int DEFAULT 0 NOT NULL COMMENT '按整轮终态累计的连续失败次数';
    END IF;
    IF NOT EXISTS (SELECT 1 FROM information_schema.COLUMNS
        WHERE TABLE_SCHEMA = DATABASE() AND TABLE_NAME = 'fn_jobs_schedule' AND COLUMN_NAME = 'StartupGeneration') THEN
        ALTER TABLE `fn_jobs_schedule` ADD COLUMN `StartupGeneration` int NULL COMMENT '已消费的集群启动代次，空值不参与启动调度';
    END IF;
    IF NOT EXISTS (SELECT 1 FROM information_schema.COLUMNS
        WHERE TABLE_SCHEMA = DATABASE() AND TABLE_NAME = 'fn_jobs_execution' AND COLUMN_NAME = 'RunOptionsJson') THEN
        ALTER TABLE `fn_jobs_execution` ADD COLUMN `RunOptionsJson` text NULL COMMENT '派发时冻结的首步参数和重试覆盖';
    END IF;
    IF NOT EXISTS (SELECT 1 FROM information_schema.COLUMNS
        WHERE TABLE_SCHEMA = DATABASE() AND TABLE_NAME = 'fn_jobs_execution' AND COLUMN_NAME = 'AttemptLogJson') THEN
        ALTER TABLE `fn_jobs_execution` ADD COLUMN `AttemptLogJson` text NULL COMMENT '已落账的尝试时间、结果和脱敏错误码';
    END IF;
    IF NOT EXISTS (SELECT 1 FROM information_schema.COLUMNS
        WHERE TABLE_SCHEMA = DATABASE() AND TABLE_NAME = 'fn_jobs_execution' AND COLUMN_NAME = 'RestartExecutionId') THEN
        ALTER TABLE `fn_jobs_execution` ADD COLUMN `RestartExecutionId` binary(16) NULL COMMENT '从该中止点手动重跑的新执行标识';
    END IF;
END$$
DELIMITER ;
CALL fn_jobs_runtime_policy();
DROP PROCEDURE IF EXISTS fn_jobs_runtime_policy;
