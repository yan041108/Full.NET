-- 仅交互登录时创建，刷新、切租户和存量会话均不得补发凭证。
DROP PROCEDURE IF EXISTS fn_identity_login_evidence;
DELIMITER $$
CREATE PROCEDURE fn_identity_login_evidence()
BEGIN
    IF NOT EXISTS (
        SELECT 1 FROM information_schema.COLUMNS
        WHERE TABLE_SCHEMA = DATABASE() AND TABLE_NAME = 'fn_identity_refresh_session' AND COLUMN_NAME = 'InteractiveLoginId'
    ) THEN
        ALTER TABLE fn_identity_refresh_session ADD COLUMN InteractiveLoginId binary(16) NULL COMMENT '原始交互登录凭证标识';
    END IF;
END$$
DELIMITER ;
CALL fn_identity_login_evidence();
DROP PROCEDURE IF EXISTS fn_identity_login_evidence;
