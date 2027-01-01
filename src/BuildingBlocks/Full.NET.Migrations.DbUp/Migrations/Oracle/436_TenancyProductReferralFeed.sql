-- 436：签名产品推广事实收件、水位和证据。
CREATE TABLE fn_tenancy_referral_feed (
    Id RAW(16) NOT NULL,
    TenantId RAW(16) NOT NULL,
    ProductCode VARCHAR2(48 CHAR) NOT NULL,
    AdmissionVersion NUMBER(10) NOT NULL,
    SequenceNo NUMBER(19) NOT NULL,
    CompleteThroughUtc TIMESTAMP(6) NOT NULL,
    CONSTRAINT PK_fn_tenancy_referral_feed PRIMARY KEY (Id),
    CONSTRAINT UX_fn_tenancy_referral_feed_TenantId_ProductCode_Admiss_78883b01 UNIQUE (TenantId, ProductCode, AdmissionVersion)
);
COMMENT ON TABLE fn_tenancy_referral_feed IS '产品推广事实的连续收件水位';
COMMENT ON COLUMN fn_tenancy_referral_feed.Id IS '记录标识';
COMMENT ON COLUMN fn_tenancy_referral_feed.TenantId IS '所属租户标识';
COMMENT ON COLUMN fn_tenancy_referral_feed.ProductCode IS '可信产品编码';
COMMENT ON COLUMN fn_tenancy_referral_feed.AdmissionVersion IS '原产品准入版本';
COMMENT ON COLUMN fn_tenancy_referral_feed.SequenceNo IS '最后提交的连续批次序号';
COMMENT ON COLUMN fn_tenancy_referral_feed.CompleteThroughUtc IS '全部已提交批次覆盖的接收时间（UTC）';
CREATE TABLE fn_tenancy_referral_batch (
    Id RAW(16) NOT NULL,
    TenantId RAW(16) NOT NULL,
    ProductCode VARCHAR2(48 CHAR) NOT NULL,
    AdmissionVersion NUMBER(10) NOT NULL,
    SequenceNo NUMBER(19) NOT NULL,
    ProducerKeyId RAW(16) NOT NULL,
    PayloadHash VARCHAR2(64 CHAR) NOT NULL,
    ReceivedAtUtc TIMESTAMP(6) NOT NULL,
    CONSTRAINT PK_fn_tenancy_referral_batch PRIMARY KEY (Id),
    CONSTRAINT UX_fn_tenancy_referral_batch_TenantId_ProductCode_Admis_9b1b6fc8 UNIQUE (TenantId, ProductCode, AdmissionVersion, SequenceNo)
);
COMMENT ON TABLE fn_tenancy_referral_batch IS '签名生产者的推广事实批次收件回执';
COMMENT ON COLUMN fn_tenancy_referral_batch.Id IS '记录标识';
COMMENT ON COLUMN fn_tenancy_referral_batch.TenantId IS '所属租户标识';
COMMENT ON COLUMN fn_tenancy_referral_batch.ProductCode IS '可信产品编码';
COMMENT ON COLUMN fn_tenancy_referral_batch.AdmissionVersion IS '原产品准入版本';
COMMENT ON COLUMN fn_tenancy_referral_batch.SequenceNo IS '连续批次序号';
COMMENT ON COLUMN fn_tenancy_referral_batch.ProducerKeyId IS '经验证的生产者凭据标识';
COMMENT ON COLUMN fn_tenancy_referral_batch.PayloadHash IS '规范化事实批次正文摘要';
COMMENT ON COLUMN fn_tenancy_referral_batch.ReceivedAtUtc IS '平台提交批次的接收时间（UTC）';
CREATE TABLE fn_tenancy_referral_event (
    Id RAW(16) NOT NULL,
    TenantId RAW(16) NOT NULL,
    ProductCode VARCHAR2(48 CHAR) NOT NULL,
    AdmissionVersion NUMBER(10) NOT NULL,
    SourceId RAW(16) NOT NULL,
    UserId RAW(16) NOT NULL,
    ParticipantId RAW(16) NOT NULL,
    Kind VARCHAR2(32 CHAR) NOT NULL,
    OccurredAtUtc TIMESTAMP(6) NOT NULL,
    ReceivedAtUtc TIMESTAMP(6) NOT NULL,
    CONSTRAINT PK_fn_tenancy_referral_event PRIMARY KEY (Id),
    CONSTRAINT UX_fn_tenancy_referral_event_TenantId_ProductCode_SourceId UNIQUE (TenantId, ProductCode, SourceId)
);
COMMENT ON TABLE fn_tenancy_referral_event IS '真实产品的推广里程碑与风控事实';
COMMENT ON COLUMN fn_tenancy_referral_event.Id IS '记录标识';
COMMENT ON COLUMN fn_tenancy_referral_event.TenantId IS '所属租户标识';
COMMENT ON COLUMN fn_tenancy_referral_event.ProductCode IS '可信产品编码';
COMMENT ON COLUMN fn_tenancy_referral_event.AdmissionVersion IS '原产品准入版本';
COMMENT ON COLUMN fn_tenancy_referral_event.SourceId IS '产品侧不可变事实标识';
COMMENT ON COLUMN fn_tenancy_referral_event.UserId IS '原受益账号标识';
COMMENT ON COLUMN fn_tenancy_referral_event.ParticipantId IS '该账号在产品中参与者标识';
COMMENT ON COLUMN fn_tenancy_referral_event.Kind IS '里程碑或仅触发复核的风控码';
COMMENT ON COLUMN fn_tenancy_referral_event.OccurredAtUtc IS '产品权威事实发生时间（UTC）';
COMMENT ON COLUMN fn_tenancy_referral_event.ReceivedAtUtc IS '平台可信收件时间（UTC）';
CREATE INDEX IX_fn_tenancy_referral_event_TenantId_ProductCode_Admis_4d08575d ON fn_tenancy_referral_event (TenantId, ProductCode, AdmissionVersion, UserId, ParticipantId, OccurredAtUtc);
