-- 未分类文档使用同一 Host 行锁串行校验标题，租户数据不能借用此行。
IF OBJECT_ID(N'dbo.fn_document_item_write_guard', N'U') IS NULL
BEGIN
CREATE TABLE dbo.fn_document_item_write_guard (
    Id uniqueidentifier NOT NULL,
    TenantId uniqueidentifier NULL,
    CONSTRAINT PK_fn_document_item_write_guard PRIMARY KEY CLUSTERED (Id),
    CONSTRAINT CK_fn_document_item_write_guard_HostScope CHECK (TenantId IS NULL)
);
EXEC sys.sp_addextendedproperty @name=N'MS_Description', @value=N'文档item write guard表', @level0type=N'SCHEMA', @level0name=N'dbo', @level1type=N'TABLE', @level1name=N'fn_document_item_write_guard';
EXEC sys.sp_addextendedproperty @name=N'MS_Description', @value=N'逻辑主键', @level0type=N'SCHEMA', @level0name=N'dbo', @level1type=N'TABLE', @level1name=N'fn_document_item_write_guard', @level2type=N'COLUMN', @level2name=N'Id';
EXEC sys.sp_addextendedproperty @name=N'MS_Description', @value=N'租户标识；NULL 表示 Host 级', @level0type=N'SCHEMA', @level0name=N'dbo', @level1type=N'TABLE', @level1name=N'fn_document_item_write_guard', @level2type=N'COLUMN', @level2name=N'TenantId';
END;
INSERT INTO dbo.fn_document_item_write_guard (Id, TenantId)
SELECT '01a12eb3-0272-733d-910a-117839ae8c66', NULL
WHERE NOT EXISTS (SELECT 1 FROM dbo.fn_document_item_write_guard WHERE Id = '01a12eb3-0272-733d-910a-117839ae8c66');
