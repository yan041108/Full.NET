-- 438：推广预算分次核销回执。
CREATE TABLE IF NOT EXISTS fn_points_referral_installment (
    Id binary(16) NOT NULL COMMENT '原分段核验标识，也是核销去重键',
    TenantId binary(16) NOT NULL COMMENT '所属租户标识',
    ProductCode varchar(48) NOT NULL COMMENT '可信产品编码',
    ProgramId binary(16) NOT NULL COMMENT '原积分计划标识',
    BindingId binary(16) NOT NULL COMMENT '原推广绑定标识',
    InviterTarget int NOT NULL COMMENT '推广人原核验累计候选积分',
    RecipientTarget int NOT NULL COMMENT '新人原核验累计候选积分',
    InviterPaid bigint NOT NULL COMMENT '本次推广人实际补发毛额',
    RecipientPaid bigint NOT NULL COMMENT '本次新人实际补发毛额',
    InviterGrantId binary(16) NULL COMMENT '推广人发放单标识',
    RecipientGrantId binary(16) NULL COMMENT '新人发放单标识',
    VerifiedAtUtc datetime(6) NOT NULL COMMENT '原分段核验时间（UTC）',
    PaidAtUtc datetime(6) NOT NULL COMMENT '本次核销完成时间（UTC）',
    CONSTRAINT PK_fn_points_referral_installment PRIMARY KEY (Id),
    INDEX IX_fn_points_referral_installment_TenantId_ProductCode__c637e8de (TenantId, ProductCode, ProgramId, BindingId)
) COMMENT='推广原预占的分次核销回执' ENGINE=InnoDB DEFAULT CHARSET=utf8mb4;
