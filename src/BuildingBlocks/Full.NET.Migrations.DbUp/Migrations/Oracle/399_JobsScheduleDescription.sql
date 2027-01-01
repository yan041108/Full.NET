-- 计划说明只用于后台识别和检索，已有计划保持为空。
ALTER TABLE fn_jobs_schedule ADD Description VARCHAR2(500 CHAR) NULL;
COMMENT ON COLUMN fn_jobs_schedule.Description IS '调度计划说明，最多 500 个字符';
