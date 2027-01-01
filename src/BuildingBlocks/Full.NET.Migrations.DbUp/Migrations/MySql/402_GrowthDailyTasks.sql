-- 402：同一来源只受理一次，同一产品的当日同类任务只奖励一次。
CREATE TABLE IF NOT EXISTS fn_growth_task (
    Id binary(16) NOT NULL COMMENT '应用生成的任务主键',
    TenantId binary(16) NOT NULL COMMENT '运营租户标识',
    ProductCode varchar(48) NOT NULL COMMENT '可信产品稳定编码',
    ProgramId binary(16) NOT NULL COMMENT '受理时积分计划标识',
    UserId binary(16) NOT NULL COMMENT '任务受益人标识',
    Kind varchar(24) NOT NULL COMMENT '每日任务类型',
    SourceId binary(16) NOT NULL COMMENT '交互登录或工作流实例标识',
    AdmissionVersion int NOT NULL COMMENT '受理时产品授权版本',
    RuleVersion int NOT NULL COMMENT '发生时的任务规则版本',
    TimeZoneId varchar(96) NOT NULL COMMENT '固定活动时区',
    ActivityDate int NOT NULL COMMENT '活动日年月日八位整数',
    Amount int NOT NULL COMMENT '任务核定积分',
    Status varchar(24) NOT NULL COMMENT '奖励申请处理状态',
    GrantId binary(16) NULL COMMENT '积分申请凭证标识',
    OccurredAtUtc datetime(6) NOT NULL COMMENT '原始事实发生时间（UTC）',
    CreatedAtUtc datetime(6) NOT NULL COMMENT '受理时间（UTC）',
    CONSTRAINT PK_fn_growth_task PRIMARY KEY (Id),
    CONSTRAINT UX_fn_growth_task_TenantId_ProductCode_UserId_Kind_ActivityDate UNIQUE (TenantId, ProductCode, UserId, Kind, ActivityDate),
    CONSTRAINT UX_fn_growth_task_TenantId_Kind_SourceId UNIQUE (TenantId, Kind, SourceId)
) COMMENT='每日任务事实与奖励申请凭证' ENGINE=InnoDB DEFAULT CHARSET=utf8mb4;
