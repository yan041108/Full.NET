-- 424：每个渠道内只有最新版本可预览。轮换保留历史，暂停或恢复不会复活旧码。
IF OBJECT_ID(N'dbo.fn_growth_referral_link', N'U') IS NULL
BEGIN
CREATE TABLE fn_growth_referral_link (
    Id uniqueidentifier NOT NULL,
    TenantId uniqueidentifier NOT NULL,
    ProductCode nvarchar(48) NOT NULL,
    ApplicationId uniqueidentifier NOT NULL,
    UserId uniqueidentifier NOT NULL,
    ChannelNo int NOT NULL,
    Version int NOT NULL,
    ApprovalVersion int NOT NULL,
    RequestId uniqueidentifier NOT NULL,
    CodeHash nvarchar(64) NOT NULL,
    ProtectedCode nvarchar(512) NOT NULL,
    CreatedAtUtc datetimeoffset(6) NOT NULL,
    ExpiresAtUtc datetimeoffset(6) NOT NULL,
    RevokedAtUtc datetimeoffset(6) NULL,
    CONSTRAINT PK_fn_growth_referral_link PRIMARY KEY CLUSTERED (Id),
    CONSTRAINT UX_fn_growth_referral_link_TenantId_ProductCode_RequestId UNIQUE (TenantId, ProductCode, RequestId),
    CONSTRAINT UX_fn_growth_referral_link_TenantId_ProductCode_CodeHash UNIQUE (TenantId, ProductCode, CodeHash),
    CONSTRAINT UX_fn_growth_referral_link_TenantId_ProductCode_Applica_7e2df878 UNIQUE (TenantId, ProductCode, ApplicationId, ChannelNo, Version)
);
END;
IF NOT EXISTS (SELECT 1 FROM sys.extended_properties WHERE major_id = OBJECT_ID(N'dbo.fn_growth_referral_link') AND minor_id = 0 AND name = N'MS_Description')
    EXEC sys.sp_addextendedproperty @name=N'MS_Description', @value=N'推广链接及渠道版本', @level0type=N'SCHEMA', @level0name=N'dbo', @level1type=N'TABLE', @level1name=N'fn_growth_referral_link';
IF NOT EXISTS (SELECT 1 FROM sys.extended_properties WHERE major_id = OBJECT_ID(N'dbo.fn_growth_referral_link') AND minor_id = COLUMNPROPERTY(OBJECT_ID(N'dbo.fn_growth_referral_link'), N'Id', 'ColumnId') AND name = N'MS_Description')
    EXEC sys.sp_addextendedproperty @name=N'MS_Description', @value=N'链接版本标识', @level0type=N'SCHEMA', @level0name=N'dbo', @level1type=N'TABLE', @level1name=N'fn_growth_referral_link', @level2type=N'COLUMN', @level2name=N'Id';
IF NOT EXISTS (SELECT 1 FROM sys.extended_properties WHERE major_id = OBJECT_ID(N'dbo.fn_growth_referral_link') AND minor_id = COLUMNPROPERTY(OBJECT_ID(N'dbo.fn_growth_referral_link'), N'TenantId', 'ColumnId') AND name = N'MS_Description')
    EXEC sys.sp_addextendedproperty @name=N'MS_Description', @value=N'所属租户', @level0type=N'SCHEMA', @level0name=N'dbo', @level1type=N'TABLE', @level1name=N'fn_growth_referral_link', @level2type=N'COLUMN', @level2name=N'TenantId';
IF NOT EXISTS (SELECT 1 FROM sys.extended_properties WHERE major_id = OBJECT_ID(N'dbo.fn_growth_referral_link') AND minor_id = COLUMNPROPERTY(OBJECT_ID(N'dbo.fn_growth_referral_link'), N'ProductCode', 'ColumnId') AND name = N'MS_Description')
    EXEC sys.sp_addextendedproperty @name=N'MS_Description', @value=N'可信产品编码', @level0type=N'SCHEMA', @level0name=N'dbo', @level1type=N'TABLE', @level1name=N'fn_growth_referral_link', @level2type=N'COLUMN', @level2name=N'ProductCode';
IF NOT EXISTS (SELECT 1 FROM sys.extended_properties WHERE major_id = OBJECT_ID(N'dbo.fn_growth_referral_link') AND minor_id = COLUMNPROPERTY(OBJECT_ID(N'dbo.fn_growth_referral_link'), N'ApplicationId', 'ColumnId') AND name = N'MS_Description')
    EXEC sys.sp_addextendedproperty @name=N'MS_Description', @value=N'已审核的推广资格申请', @level0type=N'SCHEMA', @level0name=N'dbo', @level1type=N'TABLE', @level1name=N'fn_growth_referral_link', @level2type=N'COLUMN', @level2name=N'ApplicationId';
IF NOT EXISTS (SELECT 1 FROM sys.extended_properties WHERE major_id = OBJECT_ID(N'dbo.fn_growth_referral_link') AND minor_id = COLUMNPROPERTY(OBJECT_ID(N'dbo.fn_growth_referral_link'), N'UserId', 'ColumnId') AND name = N'MS_Description')
    EXEC sys.sp_addextendedproperty @name=N'MS_Description', @value=N'原推广人账号', @level0type=N'SCHEMA', @level0name=N'dbo', @level1type=N'TABLE', @level1name=N'fn_growth_referral_link', @level2type=N'COLUMN', @level2name=N'UserId';
IF NOT EXISTS (SELECT 1 FROM sys.extended_properties WHERE major_id = OBJECT_ID(N'dbo.fn_growth_referral_link') AND minor_id = COLUMNPROPERTY(OBJECT_ID(N'dbo.fn_growth_referral_link'), N'ChannelNo', 'ColumnId') AND name = N'MS_Description')
    EXEC sys.sp_addextendedproperty @name=N'MS_Description', @value=N'产品内的展示渠道槽位', @level0type=N'SCHEMA', @level0name=N'dbo', @level1type=N'TABLE', @level1name=N'fn_growth_referral_link', @level2type=N'COLUMN', @level2name=N'ChannelNo';
IF NOT EXISTS (SELECT 1 FROM sys.extended_properties WHERE major_id = OBJECT_ID(N'dbo.fn_growth_referral_link') AND minor_id = COLUMNPROPERTY(OBJECT_ID(N'dbo.fn_growth_referral_link'), N'Version', 'ColumnId') AND name = N'MS_Description')
    EXEC sys.sp_addextendedproperty @name=N'MS_Description', @value=N'渠道内的链接版本号', @level0type=N'SCHEMA', @level0name=N'dbo', @level1type=N'TABLE', @level1name=N'fn_growth_referral_link', @level2type=N'COLUMN', @level2name=N'Version';
IF NOT EXISTS (SELECT 1 FROM sys.extended_properties WHERE major_id = OBJECT_ID(N'dbo.fn_growth_referral_link') AND minor_id = COLUMNPROPERTY(OBJECT_ID(N'dbo.fn_growth_referral_link'), N'ApprovalVersion', 'ColumnId') AND name = N'MS_Description')
    EXEC sys.sp_addextendedproperty @name=N'MS_Description', @value=N'生成时的资格状态版本', @level0type=N'SCHEMA', @level0name=N'dbo', @level1type=N'TABLE', @level1name=N'fn_growth_referral_link', @level2type=N'COLUMN', @level2name=N'ApprovalVersion';
IF NOT EXISTS (SELECT 1 FROM sys.extended_properties WHERE major_id = OBJECT_ID(N'dbo.fn_growth_referral_link') AND minor_id = COLUMNPROPERTY(OBJECT_ID(N'dbo.fn_growth_referral_link'), N'RequestId', 'ColumnId') AND name = N'MS_Description')
    EXEC sys.sp_addextendedproperty @name=N'MS_Description', @value=N'创建或轮换命令键', @level0type=N'SCHEMA', @level0name=N'dbo', @level1type=N'TABLE', @level1name=N'fn_growth_referral_link', @level2type=N'COLUMN', @level2name=N'RequestId';
IF NOT EXISTS (SELECT 1 FROM sys.extended_properties WHERE major_id = OBJECT_ID(N'dbo.fn_growth_referral_link') AND minor_id = COLUMNPROPERTY(OBJECT_ID(N'dbo.fn_growth_referral_link'), N'CodeHash', 'ColumnId') AND name = N'MS_Description')
    EXEC sys.sp_addextendedproperty @name=N'MS_Description', @value=N'推广码校验摘要', @level0type=N'SCHEMA', @level0name=N'dbo', @level1type=N'TABLE', @level1name=N'fn_growth_referral_link', @level2type=N'COLUMN', @level2name=N'CodeHash';
IF NOT EXISTS (SELECT 1 FROM sys.extended_properties WHERE major_id = OBJECT_ID(N'dbo.fn_growth_referral_link') AND minor_id = COLUMNPROPERTY(OBJECT_ID(N'dbo.fn_growth_referral_link'), N'ProtectedCode', 'ColumnId') AND name = N'MS_Description')
    EXEC sys.sp_addextendedproperty @name=N'MS_Description', @value=N'仅本人授权显示的受保护推广码', @level0type=N'SCHEMA', @level0name=N'dbo', @level1type=N'TABLE', @level1name=N'fn_growth_referral_link', @level2type=N'COLUMN', @level2name=N'ProtectedCode';
IF NOT EXISTS (SELECT 1 FROM sys.extended_properties WHERE major_id = OBJECT_ID(N'dbo.fn_growth_referral_link') AND minor_id = COLUMNPROPERTY(OBJECT_ID(N'dbo.fn_growth_referral_link'), N'CreatedAtUtc', 'ColumnId') AND name = N'MS_Description')
    EXEC sys.sp_addextendedproperty @name=N'MS_Description', @value=N'生成时间（UTC）', @level0type=N'SCHEMA', @level0name=N'dbo', @level1type=N'TABLE', @level1name=N'fn_growth_referral_link', @level2type=N'COLUMN', @level2name=N'CreatedAtUtc';
IF NOT EXISTS (SELECT 1 FROM sys.extended_properties WHERE major_id = OBJECT_ID(N'dbo.fn_growth_referral_link') AND minor_id = COLUMNPROPERTY(OBJECT_ID(N'dbo.fn_growth_referral_link'), N'ExpiresAtUtc', 'ColumnId') AND name = N'MS_Description')
    EXEC sys.sp_addextendedproperty @name=N'MS_Description', @value=N'到期时间（UTC）', @level0type=N'SCHEMA', @level0name=N'dbo', @level1type=N'TABLE', @level1name=N'fn_growth_referral_link', @level2type=N'COLUMN', @level2name=N'ExpiresAtUtc';
IF NOT EXISTS (SELECT 1 FROM sys.extended_properties WHERE major_id = OBJECT_ID(N'dbo.fn_growth_referral_link') AND minor_id = COLUMNPROPERTY(OBJECT_ID(N'dbo.fn_growth_referral_link'), N'RevokedAtUtc', 'ColumnId') AND name = N'MS_Description')
    EXEC sys.sp_addextendedproperty @name=N'MS_Description', @value=N'撤销时间（UTC）', @level0type=N'SCHEMA', @level0name=N'dbo', @level1type=N'TABLE', @level1name=N'fn_growth_referral_link', @level2type=N'COLUMN', @level2name=N'RevokedAtUtc';
