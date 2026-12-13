-- 未分类文档使用同一 Host 行锁串行校验标题，租户数据不能借用此行。
CREATE TABLE IF NOT EXISTS fn_document_item_write_guard (
    Id RAW(16) NOT NULL,
    TenantId RAW(16) NULL,
    CONSTRAINT PK_fn_document_item_write_guard PRIMARY KEY (Id),
    CONSTRAINT CK_fn_document_item_write_guard_HostScope CHECK (TenantId IS NULL)
);
COMMENT ON TABLE fn_document_item_write_guard IS '文档item write guard表';
COMMENT ON COLUMN fn_document_item_write_guard.Id IS '逻辑主键';
COMMENT ON COLUMN fn_document_item_write_guard.TenantId IS '租户标识；NULL 表示 Host 级';
INSERT INTO fn_document_item_write_guard (Id, TenantId)
SELECT HEXTORAW('01a12eb30272733d910a117839ae8c66'), NULL
WHERE NOT EXISTS (SELECT 1 FROM fn_document_item_write_guard WHERE Id = HEXTORAW('01a12eb30272733d910a117839ae8c66'));
