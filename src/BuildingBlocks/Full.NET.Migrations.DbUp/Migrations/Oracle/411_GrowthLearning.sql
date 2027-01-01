-- 411：课程须显式选择，旧活动保持关闭。
ALTER TABLE fn_growth_campaign ADD LearningCourseId RAW(16) NULL;
COMMENT ON COLUMN fn_growth_campaign.LearningCourseId IS '活动授权的学习课程标识';
ALTER TABLE fn_growth_campaign ADD SampleLearning NUMBER(19) DEFAULT 0 NOT NULL;
COMMENT ON COLUMN fn_growth_campaign.SampleLearning IS '试算样本的学习次数';
