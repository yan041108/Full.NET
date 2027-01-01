-- 405：版本内容不可覆盖，发布位置唯一约束阻止并发复核插入交叠区间。
CREATE TABLE fn_growth_campaign (
    Id RAW(16) NOT NULL,
    TenantId RAW(16) NOT NULL,
    ProductCode VARCHAR2(48 CHAR) NOT NULL,
    ProgramId RAW(16) NOT NULL,
    RequestId RAW(16) NOT NULL,
    SlotId RAW(16) NOT NULL,
    VersionNo NUMBER(10) NOT NULL,
    AdmissionVersion NUMBER(10) NOT NULL,
    SourceVersion NUMBER(10) NOT NULL,
    TimeZoneId VARCHAR2(96 CHAR) NOT NULL,
    LoginClient VARCHAR2(64 CHAR) NULL,
    WorkflowVersionId RAW(16) NULL,
    BusinessType VARCHAR2(64 CHAR) NULL,
    StartsAtUtc TIMESTAMP(6) NOT NULL,
    EndsAtUtc TIMESTAMP(6) NOT NULL,
    LoginAmount NUMBER(10) NOT NULL,
    WorkflowAmount NUMBER(10) NOT NULL,
    Status VARCHAR2(24 CHAR) NOT NULL,
    CreatedById RAW(16) NOT NULL,
    CreatedAtUtc TIMESTAMP(6) NOT NULL,
    SampleLogins NUMBER(19) NOT NULL,
    SampleWorkflows NUMBER(19) NOT NULL,
    SimulatedAtUtc TIMESTAMP(6) NULL,
    ReviewedById RAW(16) NULL,
    ReviewedAtUtc TIMESTAMP(6) NULL,
    StoppedById RAW(16) NULL,
    StoppedAtUtc TIMESTAMP(6) NULL,
    ArchivedById RAW(16) NULL,
    ArchivedAtUtc TIMESTAMP(6) NULL,
    CONSTRAINT PK_fn_growth_campaign PRIMARY KEY (Id),
    CONSTRAINT UX_fn_growth_campaign_TenantId_ProductCode_RequestId UNIQUE (TenantId, ProductCode, RequestId),
    CONSTRAINT UX_fn_growth_campaign_TenantId_ProductCode_VersionNo UNIQUE (TenantId, ProductCode, VersionNo),
    CONSTRAINT UX_fn_growth_campaign_TenantId_ProductCode_SlotId UNIQUE (TenantId, ProductCode, SlotId)
);
COMMENT ON TABLE fn_growth_campaign IS '每日任务活动规则与复核记录';
COMMENT ON COLUMN fn_growth_campaign.Id IS '活动版本主键';
COMMENT ON COLUMN fn_growth_campaign.TenantId IS '运营租户标识';
COMMENT ON COLUMN fn_growth_campaign.ProductCode IS '可信产品编码';
COMMENT ON COLUMN fn_growth_campaign.ProgramId IS '积分计划标识';
COMMENT ON COLUMN fn_growth_campaign.RequestId IS '创建请求幂等键';
COMMENT ON COLUMN fn_growth_campaign.SlotId IS '发布前为自身标识发布后为前一已发布版本或租户标识';
COMMENT ON COLUMN fn_growth_campaign.VersionNo IS '产品范围内递增的活动版本';
COMMENT ON COLUMN fn_growth_campaign.AdmissionVersion IS '受理时准入版本';
COMMENT ON COLUMN fn_growth_campaign.SourceVersion IS '部署来源版本';
COMMENT ON COLUMN fn_growth_campaign.TimeZoneId IS '固定活动时区';
COMMENT ON COLUMN fn_growth_campaign.LoginClient IS '允许的交互登录客户端';
COMMENT ON COLUMN fn_growth_campaign.WorkflowVersionId IS '已授权工作流定义版本';
COMMENT ON COLUMN fn_growth_campaign.BusinessType IS '已授权业务类型';
COMMENT ON COLUMN fn_growth_campaign.StartsAtUtc IS '计划生效时刻（UTC）';
COMMENT ON COLUMN fn_growth_campaign.EndsAtUtc IS '计划结束时刻（UTC）';
COMMENT ON COLUMN fn_growth_campaign.LoginAmount IS '每日登录奖励积分';
COMMENT ON COLUMN fn_growth_campaign.WorkflowAmount IS '每日工作流奖励积分';
COMMENT ON COLUMN fn_growth_campaign.Status IS '规则生命周期状态';
COMMENT ON COLUMN fn_growth_campaign.CreatedById IS '草稿发起人';
COMMENT ON COLUMN fn_growth_campaign.CreatedAtUtc IS '草稿创建时刻（UTC）';
COMMENT ON COLUMN fn_growth_campaign.SampleLogins IS '试算样本的登录次数';
COMMENT ON COLUMN fn_growth_campaign.SampleWorkflows IS '试算样本的工作流次数';
COMMENT ON COLUMN fn_growth_campaign.SimulatedAtUtc IS '作者试算时刻（UTC）';
COMMENT ON COLUMN fn_growth_campaign.ReviewedById IS '独立复核人';
COMMENT ON COLUMN fn_growth_campaign.ReviewedAtUtc IS '复核时刻（UTC）';
COMMENT ON COLUMN fn_growth_campaign.StoppedById IS '暂停操作人';
COMMENT ON COLUMN fn_growth_campaign.StoppedAtUtc IS '停止接收新事实时刻（UTC）';
COMMENT ON COLUMN fn_growth_campaign.ArchivedById IS '归档操作人';
COMMENT ON COLUMN fn_growth_campaign.ArchivedAtUtc IS '归档时刻（UTC）';
