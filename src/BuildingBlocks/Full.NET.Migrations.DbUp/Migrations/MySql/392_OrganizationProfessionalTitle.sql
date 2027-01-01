-- 职称属于租户内的用户任职记录，历史任职默认未设置。
DROP PROCEDURE IF EXISTS fn_org_user_professional_title;
DELIMITER $$
CREATE PROCEDURE fn_org_user_professional_title()
BEGIN
    IF NOT EXISTS (
        SELECT 1 FROM information_schema.COLUMNS
        WHERE TABLE_SCHEMA = DATABASE() AND TABLE_NAME = 'fn_organization_user_position' AND COLUMN_NAME = 'ProfessionalTitle'
    ) THEN
        ALTER TABLE fn_organization_user_position ADD COLUMN ProfessionalTitle varchar(32) NULL COMMENT '用户在当前租户该岗位的职称，工作流只读取有效主岗位的职称';
    END IF;
END$$
DELIMITER ;
CALL fn_org_user_professional_title();
DROP PROCEDURE IF EXISTS fn_org_user_professional_title;
