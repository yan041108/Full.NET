-- 436：签名产品推广事实收件、水位和证据。
IF OBJECT_ID(N'dbo.fn_tenancy_referral_feed', N'U') IS NULL
BEGIN
CREATE TABLE fn_tenancy_referral_feed (
    Id uniqueidentifier NOT NULL,
    TenantId uniqueidentifier NOT NULL,
    ProductCode nvarchar(48) NOT NULL,
    AdmissionVersion int NOT NULL,
    SequenceNo bigint NOT NULL,
    CompleteThroughUtc datetimeoffset(6) NOT NULL,
    CONSTRAINT PK_fn_tenancy_referral_feed PRIMARY KEY CLUSTERED (Id),
    CONSTRAINT UX_fn_tenancy_referral_feed_TenantId_ProductCode_Admiss_78883b01 UNIQUE (TenantId, ProductCode, AdmissionVersion)
);
END;
IF NOT EXISTS (SELECT 1 FROM sys.extended_properties WHERE major_id = OBJECT_ID(N'dbo.fn_tenancy_referral_feed') AND minor_id = 0 AND name = N'MS_Description')
    EXEC sys.sp_addextendedproperty @name=N'MS_Description', @value=N'产品推广事实的连续收件水位', @level0type=N'SCHEMA', @level0name=N'dbo', @level1type=N'TABLE', @level1name=N'fn_tenancy_referral_feed';
IF NOT EXISTS (SELECT 1 FROM sys.extended_properties WHERE major_id = OBJECT_ID(N'dbo.fn_tenancy_referral_feed') AND minor_id = COLUMNPROPERTY(OBJECT_ID(N'dbo.fn_tenancy_referral_feed'), N'Id', 'ColumnId') AND name = N'MS_Description')
    EXEC sys.sp_addextendedproperty @name=N'MS_Description', @value=N'记录标识', @level0type=N'SCHEMA', @level0name=N'dbo', @level1type=N'TABLE', @level1name=N'fn_tenancy_referral_feed', @level2type=N'COLUMN', @level2name=N'Id';
IF NOT EXISTS (SELECT 1 FROM sys.extended_properties WHERE major_id = OBJECT_ID(N'dbo.fn_tenancy_referral_feed') AND minor_id = COLUMNPROPERTY(OBJECT_ID(N'dbo.fn_tenancy_referral_feed'), N'TenantId', 'ColumnId') AND name = N'MS_Description')
    EXEC sys.sp_addextendedproperty @name=N'MS_Description', @value=N'所属租户标识', @level0type=N'SCHEMA', @level0name=N'dbo', @level1type=N'TABLE', @level1name=N'fn_tenancy_referral_feed', @level2type=N'COLUMN', @level2name=N'TenantId';
IF NOT EXISTS (SELECT 1 FROM sys.extended_properties WHERE major_id = OBJECT_ID(N'dbo.fn_tenancy_referral_feed') AND minor_id = COLUMNPROPERTY(OBJECT_ID(N'dbo.fn_tenancy_referral_feed'), N'ProductCode', 'ColumnId') AND name = N'MS_Description')
    EXEC sys.sp_addextendedproperty @name=N'MS_Description', @value=N'可信产品编码', @level0type=N'SCHEMA', @level0name=N'dbo', @level1type=N'TABLE', @level1name=N'fn_tenancy_referral_feed', @level2type=N'COLUMN', @level2name=N'ProductCode';
IF NOT EXISTS (SELECT 1 FROM sys.extended_properties WHERE major_id = OBJECT_ID(N'dbo.fn_tenancy_referral_feed') AND minor_id = COLUMNPROPERTY(OBJECT_ID(N'dbo.fn_tenancy_referral_feed'), N'AdmissionVersion', 'ColumnId') AND name = N'MS_Description')
    EXEC sys.sp_addextendedproperty @name=N'MS_Description', @value=N'原产品准入版本', @level0type=N'SCHEMA', @level0name=N'dbo', @level1type=N'TABLE', @level1name=N'fn_tenancy_referral_feed', @level2type=N'COLUMN', @level2name=N'AdmissionVersion';
IF NOT EXISTS (SELECT 1 FROM sys.extended_properties WHERE major_id = OBJECT_ID(N'dbo.fn_tenancy_referral_feed') AND minor_id = COLUMNPROPERTY(OBJECT_ID(N'dbo.fn_tenancy_referral_feed'), N'SequenceNo', 'ColumnId') AND name = N'MS_Description')
    EXEC sys.sp_addextendedproperty @name=N'MS_Description', @value=N'最后提交的连续批次序号', @level0type=N'SCHEMA', @level0name=N'dbo', @level1type=N'TABLE', @level1name=N'fn_tenancy_referral_feed', @level2type=N'COLUMN', @level2name=N'SequenceNo';
IF NOT EXISTS (SELECT 1 FROM sys.extended_properties WHERE major_id = OBJECT_ID(N'dbo.fn_tenancy_referral_feed') AND minor_id = COLUMNPROPERTY(OBJECT_ID(N'dbo.fn_tenancy_referral_feed'), N'CompleteThroughUtc', 'ColumnId') AND name = N'MS_Description')
    EXEC sys.sp_addextendedproperty @name=N'MS_Description', @value=N'全部已提交批次覆盖的接收时间（UTC）', @level0type=N'SCHEMA', @level0name=N'dbo', @level1type=N'TABLE', @level1name=N'fn_tenancy_referral_feed', @level2type=N'COLUMN', @level2name=N'CompleteThroughUtc';
IF OBJECT_ID(N'dbo.fn_tenancy_referral_batch', N'U') IS NULL
BEGIN
CREATE TABLE fn_tenancy_referral_batch (
    Id uniqueidentifier NOT NULL,
    TenantId uniqueidentifier NOT NULL,
    ProductCode nvarchar(48) NOT NULL,
    AdmissionVersion int NOT NULL,
    SequenceNo bigint NOT NULL,
    ProducerKeyId uniqueidentifier NOT NULL,
    PayloadHash varchar(64) NOT NULL,
    ReceivedAtUtc datetimeoffset(6) NOT NULL,
    CONSTRAINT PK_fn_tenancy_referral_batch PRIMARY KEY CLUSTERED (Id),
    CONSTRAINT UX_fn_tenancy_referral_batch_TenantId_ProductCode_Admis_9b1b6fc8 UNIQUE (TenantId, ProductCode, AdmissionVersion, SequenceNo)
);
END;
IF NOT EXISTS (SELECT 1 FROM sys.extended_properties WHERE major_id = OBJECT_ID(N'dbo.fn_tenancy_referral_batch') AND minor_id = 0 AND name = N'MS_Description')
    EXEC sys.sp_addextendedproperty @name=N'MS_Description', @value=N'签名生产者的推广事实批次收件回执', @level0type=N'SCHEMA', @level0name=N'dbo', @level1type=N'TABLE', @level1name=N'fn_tenancy_referral_batch';
IF NOT EXISTS (SELECT 1 FROM sys.extended_properties WHERE major_id = OBJECT_ID(N'dbo.fn_tenancy_referral_batch') AND minor_id = COLUMNPROPERTY(OBJECT_ID(N'dbo.fn_tenancy_referral_batch'), N'Id', 'ColumnId') AND name = N'MS_Description')
    EXEC sys.sp_addextendedproperty @name=N'MS_Description', @value=N'记录标识', @level0type=N'SCHEMA', @level0name=N'dbo', @level1type=N'TABLE', @level1name=N'fn_tenancy_referral_batch', @level2type=N'COLUMN', @level2name=N'Id';
IF NOT EXISTS (SELECT 1 FROM sys.extended_properties WHERE major_id = OBJECT_ID(N'dbo.fn_tenancy_referral_batch') AND minor_id = COLUMNPROPERTY(OBJECT_ID(N'dbo.fn_tenancy_referral_batch'), N'TenantId', 'ColumnId') AND name = N'MS_Description')
    EXEC sys.sp_addextendedproperty @name=N'MS_Description', @value=N'所属租户标识', @level0type=N'SCHEMA', @level0name=N'dbo', @level1type=N'TABLE', @level1name=N'fn_tenancy_referral_batch', @level2type=N'COLUMN', @level2name=N'TenantId';
IF NOT EXISTS (SELECT 1 FROM sys.extended_properties WHERE major_id = OBJECT_ID(N'dbo.fn_tenancy_referral_batch') AND minor_id = COLUMNPROPERTY(OBJECT_ID(N'dbo.fn_tenancy_referral_batch'), N'ProductCode', 'ColumnId') AND name = N'MS_Description')
    EXEC sys.sp_addextendedproperty @name=N'MS_Description', @value=N'可信产品编码', @level0type=N'SCHEMA', @level0name=N'dbo', @level1type=N'TABLE', @level1name=N'fn_tenancy_referral_batch', @level2type=N'COLUMN', @level2name=N'ProductCode';
IF NOT EXISTS (SELECT 1 FROM sys.extended_properties WHERE major_id = OBJECT_ID(N'dbo.fn_tenancy_referral_batch') AND minor_id = COLUMNPROPERTY(OBJECT_ID(N'dbo.fn_tenancy_referral_batch'), N'AdmissionVersion', 'ColumnId') AND name = N'MS_Description')
    EXEC sys.sp_addextendedproperty @name=N'MS_Description', @value=N'原产品准入版本', @level0type=N'SCHEMA', @level0name=N'dbo', @level1type=N'TABLE', @level1name=N'fn_tenancy_referral_batch', @level2type=N'COLUMN', @level2name=N'AdmissionVersion';
IF NOT EXISTS (SELECT 1 FROM sys.extended_properties WHERE major_id = OBJECT_ID(N'dbo.fn_tenancy_referral_batch') AND minor_id = COLUMNPROPERTY(OBJECT_ID(N'dbo.fn_tenancy_referral_batch'), N'SequenceNo', 'ColumnId') AND name = N'MS_Description')
    EXEC sys.sp_addextendedproperty @name=N'MS_Description', @value=N'连续批次序号', @level0type=N'SCHEMA', @level0name=N'dbo', @level1type=N'TABLE', @level1name=N'fn_tenancy_referral_batch', @level2type=N'COLUMN', @level2name=N'SequenceNo';
IF NOT EXISTS (SELECT 1 FROM sys.extended_properties WHERE major_id = OBJECT_ID(N'dbo.fn_tenancy_referral_batch') AND minor_id = COLUMNPROPERTY(OBJECT_ID(N'dbo.fn_tenancy_referral_batch'), N'ProducerKeyId', 'ColumnId') AND name = N'MS_Description')
    EXEC sys.sp_addextendedproperty @name=N'MS_Description', @value=N'经验证的生产者凭据标识', @level0type=N'SCHEMA', @level0name=N'dbo', @level1type=N'TABLE', @level1name=N'fn_tenancy_referral_batch', @level2type=N'COLUMN', @level2name=N'ProducerKeyId';
IF NOT EXISTS (SELECT 1 FROM sys.extended_properties WHERE major_id = OBJECT_ID(N'dbo.fn_tenancy_referral_batch') AND minor_id = COLUMNPROPERTY(OBJECT_ID(N'dbo.fn_tenancy_referral_batch'), N'PayloadHash', 'ColumnId') AND name = N'MS_Description')
    EXEC sys.sp_addextendedproperty @name=N'MS_Description', @value=N'规范化事实批次正文摘要', @level0type=N'SCHEMA', @level0name=N'dbo', @level1type=N'TABLE', @level1name=N'fn_tenancy_referral_batch', @level2type=N'COLUMN', @level2name=N'PayloadHash';
IF NOT EXISTS (SELECT 1 FROM sys.extended_properties WHERE major_id = OBJECT_ID(N'dbo.fn_tenancy_referral_batch') AND minor_id = COLUMNPROPERTY(OBJECT_ID(N'dbo.fn_tenancy_referral_batch'), N'ReceivedAtUtc', 'ColumnId') AND name = N'MS_Description')
    EXEC sys.sp_addextendedproperty @name=N'MS_Description', @value=N'平台提交批次的接收时间（UTC）', @level0type=N'SCHEMA', @level0name=N'dbo', @level1type=N'TABLE', @level1name=N'fn_tenancy_referral_batch', @level2type=N'COLUMN', @level2name=N'ReceivedAtUtc';
IF OBJECT_ID(N'dbo.fn_tenancy_referral_event', N'U') IS NULL
BEGIN
CREATE TABLE fn_tenancy_referral_event (
    Id uniqueidentifier NOT NULL,
    TenantId uniqueidentifier NOT NULL,
    ProductCode nvarchar(48) NOT NULL,
    AdmissionVersion int NOT NULL,
    SourceId uniqueidentifier NOT NULL,
    UserId uniqueidentifier NOT NULL,
    ParticipantId uniqueidentifier NOT NULL,
    Kind nvarchar(32) NOT NULL,
    OccurredAtUtc datetimeoffset(6) NOT NULL,
    ReceivedAtUtc datetimeoffset(6) NOT NULL,
    CONSTRAINT PK_fn_tenancy_referral_event PRIMARY KEY CLUSTERED (Id),
    CONSTRAINT UX_fn_tenancy_referral_event_TenantId_ProductCode_SourceId UNIQUE (TenantId, ProductCode, SourceId)
);
END;
IF NOT EXISTS (SELECT 1 FROM sys.extended_properties WHERE major_id = OBJECT_ID(N'dbo.fn_tenancy_referral_event') AND minor_id = 0 AND name = N'MS_Description')
    EXEC sys.sp_addextendedproperty @name=N'MS_Description', @value=N'真实产品的推广里程碑与风控事实', @level0type=N'SCHEMA', @level0name=N'dbo', @level1type=N'TABLE', @level1name=N'fn_tenancy_referral_event';
IF NOT EXISTS (SELECT 1 FROM sys.extended_properties WHERE major_id = OBJECT_ID(N'dbo.fn_tenancy_referral_event') AND minor_id = COLUMNPROPERTY(OBJECT_ID(N'dbo.fn_tenancy_referral_event'), N'Id', 'ColumnId') AND name = N'MS_Description')
    EXEC sys.sp_addextendedproperty @name=N'MS_Description', @value=N'记录标识', @level0type=N'SCHEMA', @level0name=N'dbo', @level1type=N'TABLE', @level1name=N'fn_tenancy_referral_event', @level2type=N'COLUMN', @level2name=N'Id';
IF NOT EXISTS (SELECT 1 FROM sys.extended_properties WHERE major_id = OBJECT_ID(N'dbo.fn_tenancy_referral_event') AND minor_id = COLUMNPROPERTY(OBJECT_ID(N'dbo.fn_tenancy_referral_event'), N'TenantId', 'ColumnId') AND name = N'MS_Description')
    EXEC sys.sp_addextendedproperty @name=N'MS_Description', @value=N'所属租户标识', @level0type=N'SCHEMA', @level0name=N'dbo', @level1type=N'TABLE', @level1name=N'fn_tenancy_referral_event', @level2type=N'COLUMN', @level2name=N'TenantId';
IF NOT EXISTS (SELECT 1 FROM sys.extended_properties WHERE major_id = OBJECT_ID(N'dbo.fn_tenancy_referral_event') AND minor_id = COLUMNPROPERTY(OBJECT_ID(N'dbo.fn_tenancy_referral_event'), N'ProductCode', 'ColumnId') AND name = N'MS_Description')
    EXEC sys.sp_addextendedproperty @name=N'MS_Description', @value=N'可信产品编码', @level0type=N'SCHEMA', @level0name=N'dbo', @level1type=N'TABLE', @level1name=N'fn_tenancy_referral_event', @level2type=N'COLUMN', @level2name=N'ProductCode';
IF NOT EXISTS (SELECT 1 FROM sys.extended_properties WHERE major_id = OBJECT_ID(N'dbo.fn_tenancy_referral_event') AND minor_id = COLUMNPROPERTY(OBJECT_ID(N'dbo.fn_tenancy_referral_event'), N'AdmissionVersion', 'ColumnId') AND name = N'MS_Description')
    EXEC sys.sp_addextendedproperty @name=N'MS_Description', @value=N'原产品准入版本', @level0type=N'SCHEMA', @level0name=N'dbo', @level1type=N'TABLE', @level1name=N'fn_tenancy_referral_event', @level2type=N'COLUMN', @level2name=N'AdmissionVersion';
IF NOT EXISTS (SELECT 1 FROM sys.extended_properties WHERE major_id = OBJECT_ID(N'dbo.fn_tenancy_referral_event') AND minor_id = COLUMNPROPERTY(OBJECT_ID(N'dbo.fn_tenancy_referral_event'), N'SourceId', 'ColumnId') AND name = N'MS_Description')
    EXEC sys.sp_addextendedproperty @name=N'MS_Description', @value=N'产品侧不可变事实标识', @level0type=N'SCHEMA', @level0name=N'dbo', @level1type=N'TABLE', @level1name=N'fn_tenancy_referral_event', @level2type=N'COLUMN', @level2name=N'SourceId';
IF NOT EXISTS (SELECT 1 FROM sys.extended_properties WHERE major_id = OBJECT_ID(N'dbo.fn_tenancy_referral_event') AND minor_id = COLUMNPROPERTY(OBJECT_ID(N'dbo.fn_tenancy_referral_event'), N'UserId', 'ColumnId') AND name = N'MS_Description')
    EXEC sys.sp_addextendedproperty @name=N'MS_Description', @value=N'原受益账号标识', @level0type=N'SCHEMA', @level0name=N'dbo', @level1type=N'TABLE', @level1name=N'fn_tenancy_referral_event', @level2type=N'COLUMN', @level2name=N'UserId';
IF NOT EXISTS (SELECT 1 FROM sys.extended_properties WHERE major_id = OBJECT_ID(N'dbo.fn_tenancy_referral_event') AND minor_id = COLUMNPROPERTY(OBJECT_ID(N'dbo.fn_tenancy_referral_event'), N'ParticipantId', 'ColumnId') AND name = N'MS_Description')
    EXEC sys.sp_addextendedproperty @name=N'MS_Description', @value=N'该账号在产品中参与者标识', @level0type=N'SCHEMA', @level0name=N'dbo', @level1type=N'TABLE', @level1name=N'fn_tenancy_referral_event', @level2type=N'COLUMN', @level2name=N'ParticipantId';
IF NOT EXISTS (SELECT 1 FROM sys.extended_properties WHERE major_id = OBJECT_ID(N'dbo.fn_tenancy_referral_event') AND minor_id = COLUMNPROPERTY(OBJECT_ID(N'dbo.fn_tenancy_referral_event'), N'Kind', 'ColumnId') AND name = N'MS_Description')
    EXEC sys.sp_addextendedproperty @name=N'MS_Description', @value=N'里程碑或仅触发复核的风控码', @level0type=N'SCHEMA', @level0name=N'dbo', @level1type=N'TABLE', @level1name=N'fn_tenancy_referral_event', @level2type=N'COLUMN', @level2name=N'Kind';
IF NOT EXISTS (SELECT 1 FROM sys.extended_properties WHERE major_id = OBJECT_ID(N'dbo.fn_tenancy_referral_event') AND minor_id = COLUMNPROPERTY(OBJECT_ID(N'dbo.fn_tenancy_referral_event'), N'OccurredAtUtc', 'ColumnId') AND name = N'MS_Description')
    EXEC sys.sp_addextendedproperty @name=N'MS_Description', @value=N'产品权威事实发生时间（UTC）', @level0type=N'SCHEMA', @level0name=N'dbo', @level1type=N'TABLE', @level1name=N'fn_tenancy_referral_event', @level2type=N'COLUMN', @level2name=N'OccurredAtUtc';
IF NOT EXISTS (SELECT 1 FROM sys.extended_properties WHERE major_id = OBJECT_ID(N'dbo.fn_tenancy_referral_event') AND minor_id = COLUMNPROPERTY(OBJECT_ID(N'dbo.fn_tenancy_referral_event'), N'ReceivedAtUtc', 'ColumnId') AND name = N'MS_Description')
    EXEC sys.sp_addextendedproperty @name=N'MS_Description', @value=N'平台可信收件时间（UTC）', @level0type=N'SCHEMA', @level0name=N'dbo', @level1type=N'TABLE', @level1name=N'fn_tenancy_referral_event', @level2type=N'COLUMN', @level2name=N'ReceivedAtUtc';
IF NOT EXISTS (SELECT 1 FROM sys.indexes WHERE object_id = OBJECT_ID(N'dbo.fn_tenancy_referral_event') AND name = N'IX_fn_tenancy_referral_event_TenantId_ProductCode_Admis_4d08575d')
    CREATE INDEX IX_fn_tenancy_referral_event_TenantId_ProductCode_Admis_4d08575d ON fn_tenancy_referral_event (TenantId, ProductCode, AdmissionVersion, UserId, ParticipantId, OccurredAtUtc);
