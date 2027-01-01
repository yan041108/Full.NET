-- 职称属于租户内的用户任职记录，历史任职默认未设置。
IF COL_LENGTH(N'dbo.fn_organization_user_position', N'ProfessionalTitle') IS NULL
BEGIN
    ALTER TABLE dbo.fn_organization_user_position ADD ProfessionalTitle nvarchar(32) NULL;
END;
IF NOT EXISTS (
    SELECT 1 FROM sys.extended_properties
    WHERE major_id = OBJECT_ID(N'dbo.fn_organization_user_position')
      AND minor_id = COLUMNPROPERTY(OBJECT_ID(N'dbo.fn_organization_user_position'), N'ProfessionalTitle', 'ColumnId')
      AND name = N'MS_Description'
)
    EXEC sys.sp_addextendedproperty @name=N'MS_Description', @value=N'用户在当前租户该岗位的职称，工作流只读取有效主岗位的职称',
        @level0type=N'SCHEMA', @level0name=N'dbo', @level1type=N'TABLE', @level1name=N'fn_organization_user_position',
        @level2type=N'COLUMN', @level2name=N'ProfessionalTitle';
