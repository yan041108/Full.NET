-- 原有分享保持空值。新请求的身份与创建策略在同一行写入，清理分享时一并释放。
DROP PROCEDURE IF EXISTS fn_document_share_creation_expand;
DELIMITER $$
CREATE PROCEDURE fn_document_share_creation_expand()
BEGIN
    IF NOT EXISTS (SELECT 1 FROM information_schema.COLUMNS WHERE TABLE_SCHEMA=DATABASE() AND TABLE_NAME='fn_document_share' AND COLUMN_NAME='ActorUserId') THEN
        ALTER TABLE fn_document_share ADD COLUMN ActorUserId BINARY(16) NULL COMMENT '创建分享的 Host 用户标识，原有分享为空';
    ELSEIF EXISTS (SELECT 1 FROM information_schema.COLUMNS WHERE TABLE_SCHEMA=DATABASE() AND TABLE_NAME='fn_document_share' AND COLUMN_NAME='ActorUserId' AND COLUMN_COMMENT='') THEN
        ALTER TABLE fn_document_share MODIFY COLUMN ActorUserId BINARY(16) NULL COMMENT '创建分享的 Host 用户标识，原有分享为空';
    END IF;
    IF NOT EXISTS (SELECT 1 FROM information_schema.COLUMNS WHERE TABLE_SCHEMA=DATABASE() AND TABLE_NAME='fn_document_share' AND COLUMN_NAME='RequestKey') THEN
        ALTER TABLE fn_document_share ADD COLUMN RequestKey BINARY(16) NULL COMMENT '同一操作者对同一文档的创建请求键，原有分享为空';
    ELSEIF EXISTS (SELECT 1 FROM information_schema.COLUMNS WHERE TABLE_SCHEMA=DATABASE() AND TABLE_NAME='fn_document_share' AND COLUMN_NAME='RequestKey' AND COLUMN_COMMENT='') THEN
        ALTER TABLE fn_document_share MODIFY COLUMN RequestKey BINARY(16) NULL COMMENT '同一操作者对同一文档的创建请求键，原有分享为空';
    END IF;
    IF NOT EXISTS (SELECT 1 FROM information_schema.STATISTICS WHERE TABLE_SCHEMA=DATABASE() AND TABLE_NAME='fn_document_share' AND INDEX_NAME='UX_fn_document_share_DocumentId_ActorUserId_RequestKey') THEN
        CREATE UNIQUE INDEX UX_fn_document_share_DocumentId_ActorUserId_RequestKey ON fn_document_share (DocumentId, ActorUserId, RequestKey);
    END IF;
END$$
DELIMITER ;
CALL fn_document_share_creation_expand();
DROP PROCEDURE IF EXISTS fn_document_share_creation_expand;
