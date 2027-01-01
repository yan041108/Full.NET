-- 401：同一钱包每天仅产生一笔签到奖励，跨日重试以原请求键定位。
CREATE TABLE IF NOT EXISTS fn_growth_checkin (
    Id binary(16) NOT NULL COMMENT '应用生成的签到主键',
    TenantId binary(16) NOT NULL COMMENT '运营租户标识',
    ProductCode varchar(48) NOT NULL COMMENT '可信产品稳定编码',
    ProgramId binary(16) NOT NULL COMMENT '受理时积分计划标识',
    UserId binary(16) NOT NULL COMMENT '签到用户标识',
    RequestId binary(16) NOT NULL COMMENT '客户端提交幂等键',
    AdmissionVersion int NOT NULL COMMENT '受理时产品授权版本',
    TimeZoneId varchar(96) NOT NULL COMMENT '固定活动时区',
    ActivityDate int NOT NULL COMMENT '活动日年月日八位整数',
    StreakDay int NOT NULL COMMENT '本周期连续签到天数',
    Amount int NOT NULL COMMENT '签到及里程碑合计积分',
    Status varchar(24) NOT NULL COMMENT '奖励申请处理状态',
    GrantId binary(16) NULL COMMENT '积分申请凭证标识',
    CreatedAtUtc datetime(6) NOT NULL COMMENT '签到时刻（UTC）',
    CONSTRAINT PK_fn_growth_checkin PRIMARY KEY (Id),
    CONSTRAINT UX_fn_growth_checkin_TenantId_ProgramId_UserId_ActivityDate UNIQUE (TenantId, ProgramId, UserId, ActivityDate),
    CONSTRAINT UX_fn_growth_checkin_TenantId_ProductCode_UserId_RequestId UNIQUE (TenantId, ProductCode, UserId, RequestId)
) COMMENT='用户签到与奖励申请凭证' ENGINE=InnoDB DEFAULT CHARSET=utf8mb4;
