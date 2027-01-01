-- 425：来源引用仅核验摘要，绑定按参与者唯一。确认与归属共用版本边界。
CREATE TABLE IF NOT EXISTS fn_growth_referral_source (
    Id binary(16) NOT NULL COMMENT '内部来源标识',
    TenantId binary(16) NOT NULL COMMENT '所属租户',
    ProductCode varchar(48) NOT NULL COMMENT '可信产品编码',
    LinkId binary(16) NOT NULL COMMENT '访问时的链接版本标识',
    ReferenceHash varchar(64) NOT NULL COMMENT '一次性来源引用摘要',
    SequenceKey varchar(32) NOT NULL COMMENT '相同接收时刻的稳定排序键',
    ReceivedAtUtc datetime(6) NOT NULL COMMENT '服务端登记时间',
    ExpiresAtUtc datetime(6) NOT NULL COMMENT '来源凭证失效时间',
    ReceiverId binary(16) NULL COMMENT '确认来源的本人账号',
    ParticipantId binary(16) NULL COMMENT '已验证受邀参与者',
    ConfirmedAtUtc datetime(6) NULL COMMENT '本人确认时间',
    CONSTRAINT PK_fn_growth_referral_source PRIMARY KEY (Id),
    CONSTRAINT UX_fn_growth_referral_source_TenantId_ProductCode_ReferenceHash UNIQUE (TenantId, ProductCode, ReferenceHash),
    INDEX IX_fn_growth_referral_source_TenantId_ProductCode_Parti_7c31d981 (TenantId, ProductCode, ParticipantId, ReceivedAtUtc)
) COMMENT='匿名访问来源凭证与本人确认' ENGINE=InnoDB DEFAULT CHARSET=utf8mb4;

CREATE TABLE IF NOT EXISTS fn_growth_referral (
    Id binary(16) NOT NULL COMMENT '归属处理记录标识',
    TenantId binary(16) NOT NULL COMMENT '所属租户',
    ProductCode varchar(48) NOT NULL COMMENT '可信产品编码',
    UserId binary(16) NOT NULL COMMENT '首次注册账号',
    ParticipantId binary(16) NOT NULL COMMENT '产品内稳定参与者标识',
    RegistrationId binary(16) NOT NULL COMMENT '独立产品首次注册原件',
    RegisteredAtUtc datetime(6) NOT NULL COMMENT '首次注册成功时间的归属快照',
    Version int NOT NULL COMMENT '确认与绑定共用的串行版本',
    SourceId binary(16) NULL COMMENT '选中的已确认来源',
    LinkId binary(16) NULL COMMENT '绑定时验证的推广链接版本',
    InviterId binary(16) NULL COMMENT '直接推广人账号',
    InviterParticipantId binary(16) NULL COMMENT '直接推广人参与者标识',
    ChannelNo int NULL COMMENT '原始推广渠道编号',
    BoundAtUtc datetime(6) NULL COMMENT '确定归属时间',
    CONSTRAINT PK_fn_growth_referral PRIMARY KEY (Id),
    CONSTRAINT UX_fn_growth_referral_TenantId_ProductCode_ParticipantId UNIQUE (TenantId, ProductCode, ParticipantId)
) COMMENT='参与者唯一的推广归属' ENGINE=InnoDB DEFAULT CHARSET=utf8mb4;
