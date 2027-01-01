-- 436：签名产品推广事实收件、水位和证据。
CREATE TABLE IF NOT EXISTS fn_tenancy_referral_feed (
    Id binary(16) NOT NULL COMMENT '记录标识',
    TenantId binary(16) NOT NULL COMMENT '所属租户标识',
    ProductCode varchar(48) NOT NULL COMMENT '可信产品编码',
    AdmissionVersion int NOT NULL COMMENT '原产品准入版本',
    SequenceNo bigint NOT NULL COMMENT '最后提交的连续批次序号',
    CompleteThroughUtc datetime(6) NOT NULL COMMENT '全部已提交批次覆盖的接收时间（UTC）',
    CONSTRAINT PK_fn_tenancy_referral_feed PRIMARY KEY (Id),
    CONSTRAINT UX_fn_tenancy_referral_feed_TenantId_ProductCode_Admiss_78883b01 UNIQUE (TenantId, ProductCode, AdmissionVersion)
) COMMENT='产品推广事实的连续收件水位' ENGINE=InnoDB DEFAULT CHARSET=utf8mb4;
CREATE TABLE IF NOT EXISTS fn_tenancy_referral_batch (
    Id binary(16) NOT NULL COMMENT '记录标识',
    TenantId binary(16) NOT NULL COMMENT '所属租户标识',
    ProductCode varchar(48) NOT NULL COMMENT '可信产品编码',
    AdmissionVersion int NOT NULL COMMENT '原产品准入版本',
    SequenceNo bigint NOT NULL COMMENT '连续批次序号',
    ProducerKeyId binary(16) NOT NULL COMMENT '经验证的生产者凭据标识',
    PayloadHash varchar(64) NOT NULL COMMENT '规范化事实批次正文摘要',
    ReceivedAtUtc datetime(6) NOT NULL COMMENT '平台提交批次的接收时间（UTC）',
    CONSTRAINT PK_fn_tenancy_referral_batch PRIMARY KEY (Id),
    CONSTRAINT UX_fn_tenancy_referral_batch_TenantId_ProductCode_Admis_9b1b6fc8 UNIQUE (TenantId, ProductCode, AdmissionVersion, SequenceNo)
) COMMENT='签名生产者的推广事实批次收件回执' ENGINE=InnoDB DEFAULT CHARSET=utf8mb4;
CREATE TABLE IF NOT EXISTS fn_tenancy_referral_event (
    Id binary(16) NOT NULL COMMENT '记录标识',
    TenantId binary(16) NOT NULL COMMENT '所属租户标识',
    ProductCode varchar(48) NOT NULL COMMENT '可信产品编码',
    AdmissionVersion int NOT NULL COMMENT '原产品准入版本',
    SourceId binary(16) NOT NULL COMMENT '产品侧不可变事实标识',
    UserId binary(16) NOT NULL COMMENT '原受益账号标识',
    ParticipantId binary(16) NOT NULL COMMENT '该账号在产品中参与者标识',
    Kind varchar(32) NOT NULL COMMENT '里程碑或仅触发复核的风控码',
    OccurredAtUtc datetime(6) NOT NULL COMMENT '产品权威事实发生时间（UTC）',
    ReceivedAtUtc datetime(6) NOT NULL COMMENT '平台可信收件时间（UTC）',
    CONSTRAINT PK_fn_tenancy_referral_event PRIMARY KEY (Id),
    CONSTRAINT UX_fn_tenancy_referral_event_TenantId_ProductCode_SourceId UNIQUE (TenantId, ProductCode, SourceId),
    INDEX IX_fn_tenancy_referral_event_TenantId_ProductCode_Admis_4d08575d (TenantId, ProductCode, AdmissionVersion, UserId, ParticipantId, OccurredAtUtc)
) COMMENT='真实产品的推广里程碑与风控事实' ENGINE=InnoDB DEFAULT CHARSET=utf8mb4;
