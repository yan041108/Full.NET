-- 438：推广预算分次核销回执。
CREATE TABLE IF NOT EXISTS fn_points_referral_installment (
    Id uuid NOT NULL,
    TenantId uuid NOT NULL,
    ProductCode varchar(48) NOT NULL,
    ProgramId uuid NOT NULL,
    BindingId uuid NOT NULL,
    InviterTarget int NOT NULL,
    RecipientTarget int NOT NULL,
    InviterPaid bigint NOT NULL,
    RecipientPaid bigint NOT NULL,
    InviterGrantId uuid NULL,
    RecipientGrantId uuid NULL,
    VerifiedAtUtc timestamptz(6) NOT NULL,
    PaidAtUtc timestamptz(6) NOT NULL,
    CONSTRAINT PK_fn_points_referral_installment PRIMARY KEY (Id)
);
COMMENT ON TABLE fn_points_referral_installment IS '推广原预占的分次核销回执';
COMMENT ON COLUMN fn_points_referral_installment.Id IS '原分段核验标识，也是核销去重键';
COMMENT ON COLUMN fn_points_referral_installment.TenantId IS '所属租户标识';
COMMENT ON COLUMN fn_points_referral_installment.ProductCode IS '可信产品编码';
COMMENT ON COLUMN fn_points_referral_installment.ProgramId IS '原积分计划标识';
COMMENT ON COLUMN fn_points_referral_installment.BindingId IS '原推广绑定标识';
COMMENT ON COLUMN fn_points_referral_installment.InviterTarget IS '推广人原核验累计候选积分';
COMMENT ON COLUMN fn_points_referral_installment.RecipientTarget IS '新人原核验累计候选积分';
COMMENT ON COLUMN fn_points_referral_installment.InviterPaid IS '本次推广人实际补发毛额';
COMMENT ON COLUMN fn_points_referral_installment.RecipientPaid IS '本次新人实际补发毛额';
COMMENT ON COLUMN fn_points_referral_installment.InviterGrantId IS '推广人发放单标识';
COMMENT ON COLUMN fn_points_referral_installment.RecipientGrantId IS '新人发放单标识';
COMMENT ON COLUMN fn_points_referral_installment.VerifiedAtUtc IS '原分段核验时间（UTC）';
COMMENT ON COLUMN fn_points_referral_installment.PaidAtUtc IS '本次核销完成时间（UTC）';
CREATE INDEX IF NOT EXISTS IX_fn_points_referral_installment_TenantId_ProductCode__c637e8de ON fn_points_referral_installment (TenantId, ProductCode, ProgramId, BindingId);
