-- 仅交互登录时创建，刷新、切租户和存量会话均不得补发凭证。
ALTER TABLE fn_identity_refresh_session ADD COLUMN IF NOT EXISTS InteractiveLoginId uuid NULL;
COMMENT ON COLUMN fn_identity_refresh_session.InteractiveLoginId IS '原始交互登录凭证标识';
