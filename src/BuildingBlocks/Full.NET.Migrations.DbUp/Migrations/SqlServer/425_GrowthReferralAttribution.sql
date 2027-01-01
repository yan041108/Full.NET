-- 425：来源引用仅核验摘要，绑定按参与者唯一。确认与归属共用版本边界。
IF OBJECT_ID(N'dbo.fn_growth_referral_source', N'U') IS NULL
BEGIN
CREATE TABLE fn_growth_referral_source (
    Id uniqueidentifier NOT NULL,
    TenantId uniqueidentifier NOT NULL,
    ProductCode nvarchar(48) NOT NULL,
    LinkId uniqueidentifier NOT NULL,
    ReferenceHash nvarchar(64) NOT NULL,
    SequenceKey nvarchar(32) NOT NULL,
    ReceivedAtUtc datetimeoffset(6) NOT NULL,
    ExpiresAtUtc datetimeoffset(6) NOT NULL,
    ReceiverId uniqueidentifier NULL,
    ParticipantId uniqueidentifier NULL,
    ConfirmedAtUtc datetimeoffset(6) NULL,
    CONSTRAINT PK_fn_growth_referral_source PRIMARY KEY CLUSTERED (Id),
    CONSTRAINT UX_fn_growth_referral_source_TenantId_ProductCode_ReferenceHash UNIQUE (TenantId, ProductCode, ReferenceHash)
);
END;
IF NOT EXISTS (SELECT 1 FROM sys.indexes WHERE object_id = OBJECT_ID(N'dbo.fn_growth_referral_source') AND name = N'IX_fn_growth_referral_source_TenantId_ProductCode_Parti_7c31d981')
    CREATE INDEX IX_fn_growth_referral_source_TenantId_ProductCode_Parti_7c31d981 ON fn_growth_referral_source (TenantId, ProductCode, ParticipantId, ReceivedAtUtc);
IF NOT EXISTS (SELECT 1 FROM sys.extended_properties WHERE major_id = OBJECT_ID(N'dbo.fn_growth_referral_source') AND minor_id = 0 AND name = N'MS_Description')
    EXEC sys.sp_addextendedproperty @name=N'MS_Description', @value=N'匿名访问来源凭证与本人确认', @level0type=N'SCHEMA', @level0name=N'dbo', @level1type=N'TABLE', @level1name=N'fn_growth_referral_source';
IF NOT EXISTS (SELECT 1 FROM sys.extended_properties WHERE major_id = OBJECT_ID(N'dbo.fn_growth_referral_source') AND minor_id = COLUMNPROPERTY(OBJECT_ID(N'dbo.fn_growth_referral_source'), N'Id', 'ColumnId') AND name = N'MS_Description')
    EXEC sys.sp_addextendedproperty @name=N'MS_Description', @value=N'内部来源标识', @level0type=N'SCHEMA', @level0name=N'dbo', @level1type=N'TABLE', @level1name=N'fn_growth_referral_source', @level2type=N'COLUMN', @level2name=N'Id';
IF NOT EXISTS (SELECT 1 FROM sys.extended_properties WHERE major_id = OBJECT_ID(N'dbo.fn_growth_referral_source') AND minor_id = COLUMNPROPERTY(OBJECT_ID(N'dbo.fn_growth_referral_source'), N'TenantId', 'ColumnId') AND name = N'MS_Description')
    EXEC sys.sp_addextendedproperty @name=N'MS_Description', @value=N'所属租户', @level0type=N'SCHEMA', @level0name=N'dbo', @level1type=N'TABLE', @level1name=N'fn_growth_referral_source', @level2type=N'COLUMN', @level2name=N'TenantId';
IF NOT EXISTS (SELECT 1 FROM sys.extended_properties WHERE major_id = OBJECT_ID(N'dbo.fn_growth_referral_source') AND minor_id = COLUMNPROPERTY(OBJECT_ID(N'dbo.fn_growth_referral_source'), N'ProductCode', 'ColumnId') AND name = N'MS_Description')
    EXEC sys.sp_addextendedproperty @name=N'MS_Description', @value=N'可信产品编码', @level0type=N'SCHEMA', @level0name=N'dbo', @level1type=N'TABLE', @level1name=N'fn_growth_referral_source', @level2type=N'COLUMN', @level2name=N'ProductCode';
IF NOT EXISTS (SELECT 1 FROM sys.extended_properties WHERE major_id = OBJECT_ID(N'dbo.fn_growth_referral_source') AND minor_id = COLUMNPROPERTY(OBJECT_ID(N'dbo.fn_growth_referral_source'), N'LinkId', 'ColumnId') AND name = N'MS_Description')
    EXEC sys.sp_addextendedproperty @name=N'MS_Description', @value=N'访问时的链接版本标识', @level0type=N'SCHEMA', @level0name=N'dbo', @level1type=N'TABLE', @level1name=N'fn_growth_referral_source', @level2type=N'COLUMN', @level2name=N'LinkId';
IF NOT EXISTS (SELECT 1 FROM sys.extended_properties WHERE major_id = OBJECT_ID(N'dbo.fn_growth_referral_source') AND minor_id = COLUMNPROPERTY(OBJECT_ID(N'dbo.fn_growth_referral_source'), N'ReferenceHash', 'ColumnId') AND name = N'MS_Description')
    EXEC sys.sp_addextendedproperty @name=N'MS_Description', @value=N'一次性来源引用摘要', @level0type=N'SCHEMA', @level0name=N'dbo', @level1type=N'TABLE', @level1name=N'fn_growth_referral_source', @level2type=N'COLUMN', @level2name=N'ReferenceHash';
IF NOT EXISTS (SELECT 1 FROM sys.extended_properties WHERE major_id = OBJECT_ID(N'dbo.fn_growth_referral_source') AND minor_id = COLUMNPROPERTY(OBJECT_ID(N'dbo.fn_growth_referral_source'), N'SequenceKey', 'ColumnId') AND name = N'MS_Description')
    EXEC sys.sp_addextendedproperty @name=N'MS_Description', @value=N'相同接收时刻的稳定排序键', @level0type=N'SCHEMA', @level0name=N'dbo', @level1type=N'TABLE', @level1name=N'fn_growth_referral_source', @level2type=N'COLUMN', @level2name=N'SequenceKey';
IF NOT EXISTS (SELECT 1 FROM sys.extended_properties WHERE major_id = OBJECT_ID(N'dbo.fn_growth_referral_source') AND minor_id = COLUMNPROPERTY(OBJECT_ID(N'dbo.fn_growth_referral_source'), N'ReceivedAtUtc', 'ColumnId') AND name = N'MS_Description')
    EXEC sys.sp_addextendedproperty @name=N'MS_Description', @value=N'服务端登记时间', @level0type=N'SCHEMA', @level0name=N'dbo', @level1type=N'TABLE', @level1name=N'fn_growth_referral_source', @level2type=N'COLUMN', @level2name=N'ReceivedAtUtc';
IF NOT EXISTS (SELECT 1 FROM sys.extended_properties WHERE major_id = OBJECT_ID(N'dbo.fn_growth_referral_source') AND minor_id = COLUMNPROPERTY(OBJECT_ID(N'dbo.fn_growth_referral_source'), N'ExpiresAtUtc', 'ColumnId') AND name = N'MS_Description')
    EXEC sys.sp_addextendedproperty @name=N'MS_Description', @value=N'来源凭证失效时间', @level0type=N'SCHEMA', @level0name=N'dbo', @level1type=N'TABLE', @level1name=N'fn_growth_referral_source', @level2type=N'COLUMN', @level2name=N'ExpiresAtUtc';
IF NOT EXISTS (SELECT 1 FROM sys.extended_properties WHERE major_id = OBJECT_ID(N'dbo.fn_growth_referral_source') AND minor_id = COLUMNPROPERTY(OBJECT_ID(N'dbo.fn_growth_referral_source'), N'ReceiverId', 'ColumnId') AND name = N'MS_Description')
    EXEC sys.sp_addextendedproperty @name=N'MS_Description', @value=N'确认来源的本人账号', @level0type=N'SCHEMA', @level0name=N'dbo', @level1type=N'TABLE', @level1name=N'fn_growth_referral_source', @level2type=N'COLUMN', @level2name=N'ReceiverId';
IF NOT EXISTS (SELECT 1 FROM sys.extended_properties WHERE major_id = OBJECT_ID(N'dbo.fn_growth_referral_source') AND minor_id = COLUMNPROPERTY(OBJECT_ID(N'dbo.fn_growth_referral_source'), N'ParticipantId', 'ColumnId') AND name = N'MS_Description')
    EXEC sys.sp_addextendedproperty @name=N'MS_Description', @value=N'已验证受邀参与者', @level0type=N'SCHEMA', @level0name=N'dbo', @level1type=N'TABLE', @level1name=N'fn_growth_referral_source', @level2type=N'COLUMN', @level2name=N'ParticipantId';
IF NOT EXISTS (SELECT 1 FROM sys.extended_properties WHERE major_id = OBJECT_ID(N'dbo.fn_growth_referral_source') AND minor_id = COLUMNPROPERTY(OBJECT_ID(N'dbo.fn_growth_referral_source'), N'ConfirmedAtUtc', 'ColumnId') AND name = N'MS_Description')
    EXEC sys.sp_addextendedproperty @name=N'MS_Description', @value=N'本人确认时间', @level0type=N'SCHEMA', @level0name=N'dbo', @level1type=N'TABLE', @level1name=N'fn_growth_referral_source', @level2type=N'COLUMN', @level2name=N'ConfirmedAtUtc';

IF OBJECT_ID(N'dbo.fn_growth_referral', N'U') IS NULL
BEGIN
CREATE TABLE fn_growth_referral (
    Id uniqueidentifier NOT NULL,
    TenantId uniqueidentifier NOT NULL,
    ProductCode nvarchar(48) NOT NULL,
    UserId uniqueidentifier NOT NULL,
    ParticipantId uniqueidentifier NOT NULL,
    RegistrationId uniqueidentifier NOT NULL,
    RegisteredAtUtc datetimeoffset(6) NOT NULL,

    Version int NOT NULL,
    SourceId uniqueidentifier NULL,
    LinkId uniqueidentifier NULL,
    InviterId uniqueidentifier NULL,
    InviterParticipantId uniqueidentifier NULL,
    ChannelNo int NULL,
    BoundAtUtc datetimeoffset(6) NULL,
    CONSTRAINT PK_fn_growth_referral PRIMARY KEY CLUSTERED (Id),
    CONSTRAINT UX_fn_growth_referral_TenantId_ProductCode_ParticipantId UNIQUE (TenantId, ProductCode, ParticipantId)
);
END;
IF NOT EXISTS (SELECT 1 FROM sys.extended_properties WHERE major_id = OBJECT_ID(N'dbo.fn_growth_referral') AND minor_id = 0 AND name = N'MS_Description')
    EXEC sys.sp_addextendedproperty @name=N'MS_Description', @value=N'参与者唯一的推广归属', @level0type=N'SCHEMA', @level0name=N'dbo', @level1type=N'TABLE', @level1name=N'fn_growth_referral';
IF NOT EXISTS (SELECT 1 FROM sys.extended_properties WHERE major_id = OBJECT_ID(N'dbo.fn_growth_referral') AND minor_id = COLUMNPROPERTY(OBJECT_ID(N'dbo.fn_growth_referral'), N'Id', 'ColumnId') AND name = N'MS_Description')
    EXEC sys.sp_addextendedproperty @name=N'MS_Description', @value=N'归属处理记录标识', @level0type=N'SCHEMA', @level0name=N'dbo', @level1type=N'TABLE', @level1name=N'fn_growth_referral', @level2type=N'COLUMN', @level2name=N'Id';
IF NOT EXISTS (SELECT 1 FROM sys.extended_properties WHERE major_id = OBJECT_ID(N'dbo.fn_growth_referral') AND minor_id = COLUMNPROPERTY(OBJECT_ID(N'dbo.fn_growth_referral'), N'TenantId', 'ColumnId') AND name = N'MS_Description')
    EXEC sys.sp_addextendedproperty @name=N'MS_Description', @value=N'所属租户', @level0type=N'SCHEMA', @level0name=N'dbo', @level1type=N'TABLE', @level1name=N'fn_growth_referral', @level2type=N'COLUMN', @level2name=N'TenantId';
IF NOT EXISTS (SELECT 1 FROM sys.extended_properties WHERE major_id = OBJECT_ID(N'dbo.fn_growth_referral') AND minor_id = COLUMNPROPERTY(OBJECT_ID(N'dbo.fn_growth_referral'), N'ProductCode', 'ColumnId') AND name = N'MS_Description')
    EXEC sys.sp_addextendedproperty @name=N'MS_Description', @value=N'可信产品编码', @level0type=N'SCHEMA', @level0name=N'dbo', @level1type=N'TABLE', @level1name=N'fn_growth_referral', @level2type=N'COLUMN', @level2name=N'ProductCode';
IF NOT EXISTS (SELECT 1 FROM sys.extended_properties WHERE major_id = OBJECT_ID(N'dbo.fn_growth_referral') AND minor_id = COLUMNPROPERTY(OBJECT_ID(N'dbo.fn_growth_referral'), N'UserId', 'ColumnId') AND name = N'MS_Description')
    EXEC sys.sp_addextendedproperty @name=N'MS_Description', @value=N'首次注册账号', @level0type=N'SCHEMA', @level0name=N'dbo', @level1type=N'TABLE', @level1name=N'fn_growth_referral', @level2type=N'COLUMN', @level2name=N'UserId';
IF NOT EXISTS (SELECT 1 FROM sys.extended_properties WHERE major_id = OBJECT_ID(N'dbo.fn_growth_referral') AND minor_id = COLUMNPROPERTY(OBJECT_ID(N'dbo.fn_growth_referral'), N'ParticipantId', 'ColumnId') AND name = N'MS_Description')
    EXEC sys.sp_addextendedproperty @name=N'MS_Description', @value=N'产品内稳定参与者标识', @level0type=N'SCHEMA', @level0name=N'dbo', @level1type=N'TABLE', @level1name=N'fn_growth_referral', @level2type=N'COLUMN', @level2name=N'ParticipantId';
IF NOT EXISTS (SELECT 1 FROM sys.extended_properties WHERE major_id = OBJECT_ID(N'dbo.fn_growth_referral') AND minor_id = COLUMNPROPERTY(OBJECT_ID(N'dbo.fn_growth_referral'), N'RegistrationId', 'ColumnId') AND name = N'MS_Description')
    EXEC sys.sp_addextendedproperty @name=N'MS_Description', @value=N'独立产品首次注册原件', @level0type=N'SCHEMA', @level0name=N'dbo', @level1type=N'TABLE', @level1name=N'fn_growth_referral', @level2type=N'COLUMN', @level2name=N'RegistrationId';
IF NOT EXISTS (SELECT 1 FROM sys.extended_properties WHERE major_id = OBJECT_ID(N'dbo.fn_growth_referral') AND minor_id = COLUMNPROPERTY(OBJECT_ID(N'dbo.fn_growth_referral'), N'RegisteredAtUtc', 'ColumnId') AND name = N'MS_Description')
    EXEC sys.sp_addextendedproperty @name=N'MS_Description', @value=N'首次注册成功时间的归属快照', @level0type=N'SCHEMA', @level0name=N'dbo', @level1type=N'TABLE', @level1name=N'fn_growth_referral', @level2type=N'COLUMN', @level2name=N'RegisteredAtUtc';
IF NOT EXISTS (SELECT 1 FROM sys.extended_properties WHERE major_id = OBJECT_ID(N'dbo.fn_growth_referral') AND minor_id = COLUMNPROPERTY(OBJECT_ID(N'dbo.fn_growth_referral'), N'Version', 'ColumnId') AND name = N'MS_Description')
    EXEC sys.sp_addextendedproperty @name=N'MS_Description', @value=N'确认与绑定共用的串行版本', @level0type=N'SCHEMA', @level0name=N'dbo', @level1type=N'TABLE', @level1name=N'fn_growth_referral', @level2type=N'COLUMN', @level2name=N'Version';
IF NOT EXISTS (SELECT 1 FROM sys.extended_properties WHERE major_id = OBJECT_ID(N'dbo.fn_growth_referral') AND minor_id = COLUMNPROPERTY(OBJECT_ID(N'dbo.fn_growth_referral'), N'SourceId', 'ColumnId') AND name = N'MS_Description')
    EXEC sys.sp_addextendedproperty @name=N'MS_Description', @value=N'选中的已确认来源', @level0type=N'SCHEMA', @level0name=N'dbo', @level1type=N'TABLE', @level1name=N'fn_growth_referral', @level2type=N'COLUMN', @level2name=N'SourceId';
IF NOT EXISTS (SELECT 1 FROM sys.extended_properties WHERE major_id = OBJECT_ID(N'dbo.fn_growth_referral') AND minor_id = COLUMNPROPERTY(OBJECT_ID(N'dbo.fn_growth_referral'), N'LinkId', 'ColumnId') AND name = N'MS_Description')
    EXEC sys.sp_addextendedproperty @name=N'MS_Description', @value=N'绑定时验证的推广链接版本', @level0type=N'SCHEMA', @level0name=N'dbo', @level1type=N'TABLE', @level1name=N'fn_growth_referral', @level2type=N'COLUMN', @level2name=N'LinkId';
IF NOT EXISTS (SELECT 1 FROM sys.extended_properties WHERE major_id = OBJECT_ID(N'dbo.fn_growth_referral') AND minor_id = COLUMNPROPERTY(OBJECT_ID(N'dbo.fn_growth_referral'), N'InviterId', 'ColumnId') AND name = N'MS_Description')
    EXEC sys.sp_addextendedproperty @name=N'MS_Description', @value=N'直接推广人账号', @level0type=N'SCHEMA', @level0name=N'dbo', @level1type=N'TABLE', @level1name=N'fn_growth_referral', @level2type=N'COLUMN', @level2name=N'InviterId';
IF NOT EXISTS (SELECT 1 FROM sys.extended_properties WHERE major_id = OBJECT_ID(N'dbo.fn_growth_referral') AND minor_id = COLUMNPROPERTY(OBJECT_ID(N'dbo.fn_growth_referral'), N'InviterParticipantId', 'ColumnId') AND name = N'MS_Description')
    EXEC sys.sp_addextendedproperty @name=N'MS_Description', @value=N'直接推广人参与者标识', @level0type=N'SCHEMA', @level0name=N'dbo', @level1type=N'TABLE', @level1name=N'fn_growth_referral', @level2type=N'COLUMN', @level2name=N'InviterParticipantId';
IF NOT EXISTS (SELECT 1 FROM sys.extended_properties WHERE major_id = OBJECT_ID(N'dbo.fn_growth_referral') AND minor_id = COLUMNPROPERTY(OBJECT_ID(N'dbo.fn_growth_referral'), N'ChannelNo', 'ColumnId') AND name = N'MS_Description')
    EXEC sys.sp_addextendedproperty @name=N'MS_Description', @value=N'原始推广渠道编号', @level0type=N'SCHEMA', @level0name=N'dbo', @level1type=N'TABLE', @level1name=N'fn_growth_referral', @level2type=N'COLUMN', @level2name=N'ChannelNo';
IF NOT EXISTS (SELECT 1 FROM sys.extended_properties WHERE major_id = OBJECT_ID(N'dbo.fn_growth_referral') AND minor_id = COLUMNPROPERTY(OBJECT_ID(N'dbo.fn_growth_referral'), N'BoundAtUtc', 'ColumnId') AND name = N'MS_Description')
    EXEC sys.sp_addextendedproperty @name=N'MS_Description', @value=N'确定归属时间', @level0type=N'SCHEMA', @level0name=N'dbo', @level1type=N'TABLE', @level1name=N'fn_growth_referral', @level2type=N'COLUMN', @level2name=N'BoundAtUtc';
