-- 411：课程须显式选择，旧活动保持关闭。
DROP PROCEDURE IF EXISTS fn_growth_learning_columns;
DELIMITER $$
CREATE PROCEDURE fn_growth_learning_columns()
BEGIN
    IF NOT EXISTS (SELECT 1 FROM information_schema.COLUMNS
        WHERE TABLE_SCHEMA = DATABASE() AND TABLE_NAME = 'fn_growth_campaign' AND COLUMN_NAME = 'LearningCourseId') THEN
        ALTER TABLE fn_growth_campaign ADD COLUMN LearningCourseId binary(16) NULL COMMENT '活动授权的学习课程标识';
    END IF;
    IF NOT EXISTS (SELECT 1 FROM information_schema.COLUMNS
        WHERE TABLE_SCHEMA = DATABASE() AND TABLE_NAME = 'fn_growth_campaign' AND COLUMN_NAME = 'SampleLearning') THEN
        ALTER TABLE fn_growth_campaign ADD COLUMN SampleLearning bigint DEFAULT 0 NOT NULL COMMENT '试算样本的学习次数';
    END IF;
END$$
DELIMITER ;
CALL fn_growth_learning_columns();
DROP PROCEDURE IF EXISTS fn_growth_learning_columns;
