-- 空请求键的旧分享不进入索引，允许同一文档保留多条历史分享。
ALTER TABLE fn_document_share ADD ActorUserId RAW(16) NULL;
ALTER TABLE fn_document_share ADD RequestKey RAW(16) NULL;
COMMENT ON COLUMN fn_document_share.ActorUserId IS '创建分享的 Host 用户标识，原有分享为空';
COMMENT ON COLUMN fn_document_share.RequestKey IS '同一操作者对同一文档的创建请求键，原有分享为空';
CREATE UNIQUE INDEX IF NOT EXISTS UX_fn_document_share_DocumentId_ActorUserId_RequestKey
    ON fn_document_share (CASE WHEN RequestKey IS NOT NULL THEN DocumentId END,
        CASE WHEN RequestKey IS NOT NULL THEN ActorUserId END, RequestKey);
