-- 401：同一钱包每天仅产生一笔签到奖励，跨日重试以原请求键定位。
CREATE TABLE fn_growth_checkin (
    Id RAW(16) NOT NULL,
    TenantId RAW(16) NOT NULL,
    ProductCode VARCHAR2(48 CHAR) NOT NULL,
    ProgramId RAW(16) NOT NULL,
    UserId RAW(16) NOT NULL,
    RequestId RAW(16) NOT NULL,
    AdmissionVersion NUMBER(10) NOT NULL,
    TimeZoneId VARCHAR2(96 CHAR) NOT NULL,
    ActivityDate NUMBER(10) NOT NULL,
    StreakDay NUMBER(10) NOT NULL,
    Amount NUMBER(10) NOT NULL,
    Status VARCHAR2(24 CHAR) NOT NULL,
    GrantId RAW(16) NULL,
    CreatedAtUtc TIMESTAMP(6) NOT NULL,
    CONSTRAINT PK_fn_growth_checkin PRIMARY KEY (Id),
    CONSTRAINT UX_fn_growth_checkin_TenantId_ProgramId_UserId_ActivityDate UNIQUE (TenantId, ProgramId, UserId, ActivityDate),
    CONSTRAINT UX_fn_growth_checkin_TenantId_ProductCode_UserId_RequestId UNIQUE (TenantId, ProductCode, UserId, RequestId)
);
COMMENT ON TABLE fn_growth_checkin IS '用户签到与奖励申请凭证';
COMMENT ON COLUMN fn_growth_checkin.Id IS '应用生成的签到主键';
COMMENT ON COLUMN fn_growth_checkin.TenantId IS '运营租户标识';
COMMENT ON COLUMN fn_growth_checkin.ProductCode IS '可信产品稳定编码';
COMMENT ON COLUMN fn_growth_checkin.ProgramId IS '受理时积分计划标识';
COMMENT ON COLUMN fn_growth_checkin.UserId IS '签到用户标识';
COMMENT ON COLUMN fn_growth_checkin.RequestId IS '客户端提交幂等键';
COMMENT ON COLUMN fn_growth_checkin.AdmissionVersion IS '受理时产品授权版本';
COMMENT ON COLUMN fn_growth_checkin.TimeZoneId IS '固定活动时区';
COMMENT ON COLUMN fn_growth_checkin.ActivityDate IS '活动日年月日八位整数';
COMMENT ON COLUMN fn_growth_checkin.StreakDay IS '本周期连续签到天数';
COMMENT ON COLUMN fn_growth_checkin.Amount IS '签到及里程碑合计积分';
COMMENT ON COLUMN fn_growth_checkin.Status IS '奖励申请处理状态';
COMMENT ON COLUMN fn_growth_checkin.GrantId IS '积分申请凭证标识';
COMMENT ON COLUMN fn_growth_checkin.CreatedAtUtc IS '签到时刻（UTC）';
