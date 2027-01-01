-- 职称属于租户内的用户任职记录，历史任职默认未设置。
ALTER TABLE fn_organization_user_position ADD COLUMN IF NOT EXISTS ProfessionalTitle varchar(32) NULL;
COMMENT ON COLUMN fn_organization_user_position.ProfessionalTitle IS '用户在当前租户该岗位的职称，工作流只读取有效主岗位的职称';
