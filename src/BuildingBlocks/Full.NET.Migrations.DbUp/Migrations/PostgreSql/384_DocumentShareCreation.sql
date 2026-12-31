-- 保留历史分享的空请求键，按文档和操作者约束新请求的唯一性。
ALTER TABLE fn_document_share ADD COLUMN IF NOT EXISTS ActorUserId uuid NULL;
ALTER TABLE fn_document_share ADD COLUMN IF NOT EXISTS RequestKey uuid NULL;
COMMENT ON COLUMN fn_document_share.ActorUserId IS '创建分享的 Host 用户标识，原有分享为空';
COMMENT ON COLUMN fn_document_share.RequestKey IS '同一操作者对同一文档的创建请求键，原有分享为空';
CREATE UNIQUE INDEX IF NOT EXISTS UX_fn_document_share_DocumentId_ActorUserId_RequestKey
    ON fn_document_share (DocumentId, ActorUserId, RequestKey) WHERE RequestKey IS NOT NULL;
