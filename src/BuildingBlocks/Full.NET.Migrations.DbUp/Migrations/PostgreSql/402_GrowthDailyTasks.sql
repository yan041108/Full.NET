-- 402：同一来源只受理一次，同一产品的当日同类任务只奖励一次。
CREATE TABLE IF NOT EXISTS fn_growth_task (
    Id uuid NOT NULL,
    TenantId uuid NOT NULL,
    ProductCode varchar(48) NOT NULL,
    ProgramId uuid NOT NULL,
    UserId uuid NOT NULL,
    Kind varchar(24) NOT NULL,
    SourceId uuid NOT NULL,
    AdmissionVersion integer NOT NULL,
    RuleVersion integer NOT NULL,
    TimeZoneId varchar(96) NOT NULL,
    ActivityDate integer NOT NULL,
    Amount integer NOT NULL,
    Status varchar(24) NOT NULL,
    GrantId uuid NULL,
    OccurredAtUtc timestamptz(6) NOT NULL,
    CreatedAtUtc timestamptz(6) NOT NULL,
    CONSTRAINT PK_fn_growth_task PRIMARY KEY (Id),
    CONSTRAINT UX_fn_growth_task_TenantId_ProductCode_UserId_Kind_ActivityDate UNIQUE (TenantId, ProductCode, UserId, Kind, ActivityDate),
    CONSTRAINT UX_fn_growth_task_TenantId_Kind_SourceId UNIQUE (TenantId, Kind, SourceId)
);
COMMENT ON TABLE fn_growth_task IS '每日任务事实与奖励申请凭证';
COMMENT ON COLUMN fn_growth_task.Id IS '应用生成的任务主键';
COMMENT ON COLUMN fn_growth_task.TenantId IS '运营租户标识';
COMMENT ON COLUMN fn_growth_task.ProductCode IS '可信产品稳定编码';
COMMENT ON COLUMN fn_growth_task.ProgramId IS '受理时积分计划标识';
COMMENT ON COLUMN fn_growth_task.UserId IS '任务受益人标识';
COMMENT ON COLUMN fn_growth_task.Kind IS '每日任务类型';
COMMENT ON COLUMN fn_growth_task.SourceId IS '交互登录或工作流实例标识';
COMMENT ON COLUMN fn_growth_task.AdmissionVersion IS '受理时产品授权版本';
COMMENT ON COLUMN fn_growth_task.RuleVersion IS '发生时的任务规则版本';
COMMENT ON COLUMN fn_growth_task.TimeZoneId IS '固定活动时区';
COMMENT ON COLUMN fn_growth_task.ActivityDate IS '活动日年月日八位整数';
COMMENT ON COLUMN fn_growth_task.Amount IS '任务核定积分';
COMMENT ON COLUMN fn_growth_task.Status IS '奖励申请处理状态';
COMMENT ON COLUMN fn_growth_task.GrantId IS '积分申请凭证标识';
COMMENT ON COLUMN fn_growth_task.OccurredAtUtc IS '原始事实发生时间（UTC）';
COMMENT ON COLUMN fn_growth_task.CreatedAtUtc IS '受理时间（UTC）';
