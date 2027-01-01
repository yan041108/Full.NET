-- 397：Host 套餐写入回执与业务数据原子提交，保留可核对的原始结果。
IF OBJECT_ID(N'dbo.fn_tenancy_package_receipt', N'U') IS NULL
BEGIN
CREATE TABLE fn_tenancy_package_receipt (
    Id uniqueidentifier NOT NULL,
    ActorId uniqueidentifier NULL,
    RequestId uniqueidentifier NOT NULL,
    PackageId uniqueidentifier NOT NULL,
    Code varchar(64) NOT NULL,
    Name nvarchar(128) NOT NULL,
    Description nvarchar(512) NULL,
    IsActive bit NOT NULL,
    Version int NOT NULL,
    AssignedTenantCount bigint NOT NULL,
    CreatedAtUtc datetimeoffset(6) NOT NULL,
    CONSTRAINT PK_fn_tenancy_package_receipt PRIMARY KEY CLUSTERED (Id),
    UNIQUE (ActorId, RequestId)
);
END;
IF NOT EXISTS (SELECT 1 FROM sys.extended_properties WHERE major_id = OBJECT_ID(N'dbo.fn_tenancy_package_receipt') AND minor_id = 0 AND name = N'MS_Description')
    EXEC sys.sp_addextendedproperty @name=N'MS_Description', @value=N'Host 租户套餐写入回执', @level0type=N'SCHEMA', @level0name=N'dbo', @level1type=N'TABLE', @level1name=N'fn_tenancy_package_receipt';
IF NOT EXISTS (SELECT 1 FROM sys.extended_properties WHERE major_id = OBJECT_ID(N'dbo.fn_tenancy_package_receipt') AND minor_id = COLUMNPROPERTY(OBJECT_ID(N'dbo.fn_tenancy_package_receipt'), N'Id', 'ColumnId') AND name = N'MS_Description')
    EXEC sys.sp_addextendedproperty @name=N'MS_Description', @value=N'回执逻辑主键', @level0type=N'SCHEMA', @level0name=N'dbo', @level1type=N'TABLE', @level1name=N'fn_tenancy_package_receipt', @level2type=N'COLUMN', @level2name=N'Id';
IF NOT EXISTS (SELECT 1 FROM sys.extended_properties WHERE major_id = OBJECT_ID(N'dbo.fn_tenancy_package_receipt') AND minor_id = COLUMNPROPERTY(OBJECT_ID(N'dbo.fn_tenancy_package_receipt'), N'ActorId', 'ColumnId') AND name = N'MS_Description')
    EXEC sys.sp_addextendedproperty @name=N'MS_Description', @value=N'操作用户标识，内部操作留空', @level0type=N'SCHEMA', @level0name=N'dbo', @level1type=N'TABLE', @level1name=N'fn_tenancy_package_receipt', @level2type=N'COLUMN', @level2name=N'ActorId';
IF NOT EXISTS (SELECT 1 FROM sys.extended_properties WHERE major_id = OBJECT_ID(N'dbo.fn_tenancy_package_receipt') AND minor_id = COLUMNPROPERTY(OBJECT_ID(N'dbo.fn_tenancy_package_receipt'), N'RequestId', 'ColumnId') AND name = N'MS_Description')
    EXEC sys.sp_addextendedproperty @name=N'MS_Description', @value=N'操作人范围内的请求标识', @level0type=N'SCHEMA', @level0name=N'dbo', @level1type=N'TABLE', @level1name=N'fn_tenancy_package_receipt', @level2type=N'COLUMN', @level2name=N'RequestId';
IF NOT EXISTS (SELECT 1 FROM sys.extended_properties WHERE major_id = OBJECT_ID(N'dbo.fn_tenancy_package_receipt') AND minor_id = COLUMNPROPERTY(OBJECT_ID(N'dbo.fn_tenancy_package_receipt'), N'PackageId', 'ColumnId') AND name = N'MS_Description')
    EXEC sys.sp_addextendedproperty @name=N'MS_Description', @value=N'套餐标识', @level0type=N'SCHEMA', @level0name=N'dbo', @level1type=N'TABLE', @level1name=N'fn_tenancy_package_receipt', @level2type=N'COLUMN', @level2name=N'PackageId';
IF NOT EXISTS (SELECT 1 FROM sys.extended_properties WHERE major_id = OBJECT_ID(N'dbo.fn_tenancy_package_receipt') AND minor_id = COLUMNPROPERTY(OBJECT_ID(N'dbo.fn_tenancy_package_receipt'), N'Code', 'ColumnId') AND name = N'MS_Description')
    EXEC sys.sp_addextendedproperty @name=N'MS_Description', @value=N'提交时的套餐编码', @level0type=N'SCHEMA', @level0name=N'dbo', @level1type=N'TABLE', @level1name=N'fn_tenancy_package_receipt', @level2type=N'COLUMN', @level2name=N'Code';
IF NOT EXISTS (SELECT 1 FROM sys.extended_properties WHERE major_id = OBJECT_ID(N'dbo.fn_tenancy_package_receipt') AND minor_id = COLUMNPROPERTY(OBJECT_ID(N'dbo.fn_tenancy_package_receipt'), N'Name', 'ColumnId') AND name = N'MS_Description')
    EXEC sys.sp_addextendedproperty @name=N'MS_Description', @value=N'提交时的名称', @level0type=N'SCHEMA', @level0name=N'dbo', @level1type=N'TABLE', @level1name=N'fn_tenancy_package_receipt', @level2type=N'COLUMN', @level2name=N'Name';
IF NOT EXISTS (SELECT 1 FROM sys.extended_properties WHERE major_id = OBJECT_ID(N'dbo.fn_tenancy_package_receipt') AND minor_id = COLUMNPROPERTY(OBJECT_ID(N'dbo.fn_tenancy_package_receipt'), N'Description', 'ColumnId') AND name = N'MS_Description')
    EXEC sys.sp_addextendedproperty @name=N'MS_Description', @value=N'提交时的描述', @level0type=N'SCHEMA', @level0name=N'dbo', @level1type=N'TABLE', @level1name=N'fn_tenancy_package_receipt', @level2type=N'COLUMN', @level2name=N'Description';
IF NOT EXISTS (SELECT 1 FROM sys.extended_properties WHERE major_id = OBJECT_ID(N'dbo.fn_tenancy_package_receipt') AND minor_id = COLUMNPROPERTY(OBJECT_ID(N'dbo.fn_tenancy_package_receipt'), N'IsActive', 'ColumnId') AND name = N'MS_Description')
    EXEC sys.sp_addextendedproperty @name=N'MS_Description', @value=N'提交时的启用状态', @level0type=N'SCHEMA', @level0name=N'dbo', @level1type=N'TABLE', @level1name=N'fn_tenancy_package_receipt', @level2type=N'COLUMN', @level2name=N'IsActive';
IF NOT EXISTS (SELECT 1 FROM sys.extended_properties WHERE major_id = OBJECT_ID(N'dbo.fn_tenancy_package_receipt') AND minor_id = COLUMNPROPERTY(OBJECT_ID(N'dbo.fn_tenancy_package_receipt'), N'Version', 'ColumnId') AND name = N'MS_Description')
    EXEC sys.sp_addextendedproperty @name=N'MS_Description', @value=N'提交后的套餐版本', @level0type=N'SCHEMA', @level0name=N'dbo', @level1type=N'TABLE', @level1name=N'fn_tenancy_package_receipt', @level2type=N'COLUMN', @level2name=N'Version';
IF NOT EXISTS (SELECT 1 FROM sys.extended_properties WHERE major_id = OBJECT_ID(N'dbo.fn_tenancy_package_receipt') AND minor_id = COLUMNPROPERTY(OBJECT_ID(N'dbo.fn_tenancy_package_receipt'), N'AssignedTenantCount', 'ColumnId') AND name = N'MS_Description')
    EXEC sys.sp_addextendedproperty @name=N'MS_Description', @value=N'提交时已分配租户数', @level0type=N'SCHEMA', @level0name=N'dbo', @level1type=N'TABLE', @level1name=N'fn_tenancy_package_receipt', @level2type=N'COLUMN', @level2name=N'AssignedTenantCount';
IF NOT EXISTS (SELECT 1 FROM sys.extended_properties WHERE major_id = OBJECT_ID(N'dbo.fn_tenancy_package_receipt') AND minor_id = COLUMNPROPERTY(OBJECT_ID(N'dbo.fn_tenancy_package_receipt'), N'CreatedAtUtc', 'ColumnId') AND name = N'MS_Description')
    EXEC sys.sp_addextendedproperty @name=N'MS_Description', @value=N'回执创建时间（UTC）', @level0type=N'SCHEMA', @level0name=N'dbo', @level1type=N'TABLE', @level1name=N'fn_tenancy_package_receipt', @level2type=N'COLUMN', @level2name=N'CreatedAtUtc';
