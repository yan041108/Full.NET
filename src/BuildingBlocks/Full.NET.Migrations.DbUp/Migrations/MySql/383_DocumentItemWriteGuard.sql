-- 未分类文档使用同一 Host 行锁串行校验标题，租户数据不能借用此行。
CREATE TABLE IF NOT EXISTS fn_document_item_write_guard (
    Id BINARY(16) NOT NULL COMMENT '逻辑主键',
    TenantId BINARY(16) NULL COMMENT '租户标识；NULL 表示 Host 级',
    CONSTRAINT PK_fn_document_item_write_guard PRIMARY KEY (Id),
    CONSTRAINT CK_fn_document_item_write_guard_HostScope CHECK (TenantId IS NULL)
) COMMENT='文档item write guard表' ENGINE=InnoDB;
INSERT INTO fn_document_item_write_guard (Id, TenantId)
SELECT UUID_TO_BIN('01a12eb3-0272-733d-910a-117839ae8c66', 0), NULL
WHERE NOT EXISTS (SELECT 1 FROM fn_document_item_write_guard WHERE Id = UUID_TO_BIN('01a12eb3-0272-733d-910a-117839ae8c66', 0));
