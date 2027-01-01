-- 调度策略、尝试明细和重跑回执。既有计划不设置上限。
ALTER TABLE `fn_jobs_schedule` ADD COLUMN IF NOT EXISTS `SchedulePolicyJson` varchar(1000) NULL COMMENT '计划执行策略，空值继承任务定义';
ALTER TABLE `fn_jobs_schedule` ADD COLUMN IF NOT EXISTS `FailureLimit` int NULL COMMENT '连续失败暂停阈值，空值不限制';
ALTER TABLE `fn_jobs_schedule` ADD COLUMN IF NOT EXISTS `FailureStreak` int DEFAULT 0 NOT NULL COMMENT '按整轮终态累计的连续失败次数';
ALTER TABLE `fn_jobs_schedule` ADD COLUMN IF NOT EXISTS `StartupGeneration` int NULL COMMENT '已消费的集群启动代次，空值不参与启动调度';
ALTER TABLE `fn_jobs_execution` ADD COLUMN IF NOT EXISTS `RunOptionsJson` text NULL COMMENT '派发时冻结的首步参数和重试覆盖';
ALTER TABLE `fn_jobs_execution` ADD COLUMN IF NOT EXISTS `AttemptLogJson` text NULL COMMENT '已落账的尝试时间、结果和脱敏错误码';
ALTER TABLE `fn_jobs_execution` ADD COLUMN IF NOT EXISTS `RestartExecutionId` binary(16) NULL COMMENT '从该中止点手动重跑的新执行标识';
