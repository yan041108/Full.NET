-- 425：来源引用仅核验摘要，绑定按参与者唯一。确认与归属共用版本边界。
CREATE TABLE fn_growth_referral_source (
    Id RAW(16) NOT NULL,
    TenantId RAW(16) NOT NULL,
    ProductCode VARCHAR2(48 CHAR) NOT NULL,
    LinkId RAW(16) NOT NULL,
    ReferenceHash VARCHAR2(64 CHAR) NOT NULL,
    SequenceKey VARCHAR2(32 CHAR) NOT NULL,
    ReceivedAtUtc TIMESTAMP(6) NOT NULL,
    ExpiresAtUtc TIMESTAMP(6) NOT NULL,
    ReceiverId RAW(16),
    ParticipantId RAW(16),
    ConfirmedAtUtc TIMESTAMP(6),
    CONSTRAINT PK_fn_growth_referral_source PRIMARY KEY (Id),
    CONSTRAINT UX_fn_growth_referral_source_TenantId_ProductCode_ReferenceHash UNIQUE (TenantId, ProductCode, ReferenceHash)
);
CREATE INDEX IX_fn_growth_referral_source_TenantId_ProductCode_Parti_7c31d981 ON fn_growth_referral_source (TenantId, ProductCode, ParticipantId, ReceivedAtUtc);
COMMENT ON TABLE fn_growth_referral_source IS '匿名访问来源凭证与本人确认';
COMMENT ON COLUMN fn_growth_referral_source.Id IS '内部来源标识';
COMMENT ON COLUMN fn_growth_referral_source.TenantId IS '所属租户';
COMMENT ON COLUMN fn_growth_referral_source.ProductCode IS '可信产品编码';
COMMENT ON COLUMN fn_growth_referral_source.LinkId IS '访问时的链接版本标识';
COMMENT ON COLUMN fn_growth_referral_source.ReferenceHash IS '一次性来源引用摘要';
COMMENT ON COLUMN fn_growth_referral_source.SequenceKey IS '相同接收时刻的稳定排序键';
COMMENT ON COLUMN fn_growth_referral_source.ReceivedAtUtc IS '服务端登记时间';
COMMENT ON COLUMN fn_growth_referral_source.ExpiresAtUtc IS '来源凭证失效时间';
COMMENT ON COLUMN fn_growth_referral_source.ReceiverId IS '确认来源的本人账号';
COMMENT ON COLUMN fn_growth_referral_source.ParticipantId IS '已验证受邀参与者';
COMMENT ON COLUMN fn_growth_referral_source.ConfirmedAtUtc IS '本人确认时间';

CREATE TABLE fn_growth_referral (
    Id RAW(16) NOT NULL,
    TenantId RAW(16) NOT NULL,
    ProductCode VARCHAR2(48 CHAR) NOT NULL,
    UserId RAW(16) NOT NULL,
    ParticipantId RAW(16) NOT NULL,
    RegistrationId RAW(16) NOT NULL,
    RegisteredAtUtc TIMESTAMP(6) NOT NULL,
    Version NUMBER(10) NOT NULL,
    SourceId RAW(16),
    LinkId RAW(16),
    InviterId RAW(16),
    InviterParticipantId RAW(16),
    ChannelNo NUMBER(10),
    BoundAtUtc TIMESTAMP(6),
    CONSTRAINT PK_fn_growth_referral PRIMARY KEY (Id),
    CONSTRAINT UX_fn_growth_referral_TenantId_ProductCode_ParticipantId UNIQUE (TenantId, ProductCode, ParticipantId)
);
COMMENT ON TABLE fn_growth_referral IS '参与者唯一的推广归属';
COMMENT ON COLUMN fn_growth_referral.Id IS '归属处理记录标识';
COMMENT ON COLUMN fn_growth_referral.TenantId IS '所属租户';
COMMENT ON COLUMN fn_growth_referral.ProductCode IS '可信产品编码';
COMMENT ON COLUMN fn_growth_referral.UserId IS '首次注册账号';
COMMENT ON COLUMN fn_growth_referral.ParticipantId IS '产品内稳定参与者标识';
COMMENT ON COLUMN fn_growth_referral.RegistrationId IS '独立产品首次注册原件';
COMMENT ON COLUMN fn_growth_referral.RegisteredAtUtc IS '首次注册成功时间的归属快照';
COMMENT ON COLUMN fn_growth_referral.Version IS '确认与绑定共用的串行版本';
COMMENT ON COLUMN fn_growth_referral.SourceId IS '选中的已确认来源';
COMMENT ON COLUMN fn_growth_referral.LinkId IS '绑定时验证的推广链接版本';
COMMENT ON COLUMN fn_growth_referral.InviterId IS '直接推广人账号';
COMMENT ON COLUMN fn_growth_referral.InviterParticipantId IS '直接推广人参与者标识';
COMMENT ON COLUMN fn_growth_referral.ChannelNo IS '原始推广渠道编号';
COMMENT ON COLUMN fn_growth_referral.BoundAtUtc IS '确定归属时间';
