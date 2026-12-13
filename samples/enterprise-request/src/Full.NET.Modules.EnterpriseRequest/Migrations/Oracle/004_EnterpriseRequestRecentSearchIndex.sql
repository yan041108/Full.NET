-- 企业申请示例的应用迁移，按编号在框架迁移后执行。
CREATE INDEX IF NOT EXISTS IX_demo_enterprise_request_enterprise_request_Search_Recent ON demo_enterprise_request_enterprise_request(TenantId,IsDeleted,CreatedAtUtc DESC,Id DESC);
