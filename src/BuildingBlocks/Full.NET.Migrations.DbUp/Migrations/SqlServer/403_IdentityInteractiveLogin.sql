-- 仅交互登录时创建，刷新、切租户和存量会话均不得补发凭证。
IF COL_LENGTH(N'dbo.fn_identity_refresh_session', N'InteractiveLoginId') IS NULL
BEGIN
    ALTER TABLE dbo.fn_identity_refresh_session ADD InteractiveLoginId uniqueidentifier NULL;
END;
IF NOT EXISTS (SELECT 1 FROM sys.extended_properties WHERE major_id = OBJECT_ID(N'dbo.fn_identity_refresh_session')
    AND minor_id = COLUMNPROPERTY(OBJECT_ID(N'dbo.fn_identity_refresh_session'), N'InteractiveLoginId', 'ColumnId') AND name = N'MS_Description')
    EXEC sys.sp_addextendedproperty @name=N'MS_Description', @value=N'原始交互登录凭证标识',
        @level0type=N'SCHEMA', @level0name=N'dbo', @level1type=N'TABLE', @level1name=N'fn_identity_refresh_session',
        @level2type=N'COLUMN', @level2name=N'InteractiveLoginId';
