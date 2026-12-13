-- 原有分享保持空值。新请求的身份与创建策略在同一行写入，清理分享时一并释放。
IF COL_LENGTH(N'dbo.fn_document_share', N'ActorUserId') IS NULL
    ALTER TABLE dbo.fn_document_share ADD ActorUserId uniqueidentifier NULL;
IF NOT EXISTS (SELECT 1 FROM sys.extended_properties WHERE major_id = OBJECT_ID(N'dbo.fn_document_share')
    AND minor_id = COLUMNPROPERTY(OBJECT_ID(N'dbo.fn_document_share'), N'ActorUserId', 'ColumnId') AND name = N'MS_Description')
    EXEC sys.sp_addextendedproperty @name=N'MS_Description', @value=N'创建分享的 Host 用户标识，原有分享为空', @level0type=N'SCHEMA', @level0name=N'dbo', @level1type=N'TABLE', @level1name=N'fn_document_share', @level2type=N'COLUMN', @level2name=N'ActorUserId';
IF COL_LENGTH(N'dbo.fn_document_share', N'RequestKey') IS NULL
    ALTER TABLE dbo.fn_document_share ADD RequestKey uniqueidentifier NULL;
IF NOT EXISTS (SELECT 1 FROM sys.extended_properties WHERE major_id = OBJECT_ID(N'dbo.fn_document_share')
    AND minor_id = COLUMNPROPERTY(OBJECT_ID(N'dbo.fn_document_share'), N'RequestKey', 'ColumnId') AND name = N'MS_Description')
    EXEC sys.sp_addextendedproperty @name=N'MS_Description', @value=N'同一操作者对同一文档的创建请求键，原有分享为空', @level0type=N'SCHEMA', @level0name=N'dbo', @level1type=N'TABLE', @level1name=N'fn_document_share', @level2type=N'COLUMN', @level2name=N'RequestKey';
GO
IF NOT EXISTS (SELECT 1 FROM sys.indexes WHERE object_id = OBJECT_ID(N'dbo.fn_document_share') AND name = N'UX_fn_document_share_DocumentId_ActorUserId_RequestKey')
    CREATE UNIQUE INDEX UX_fn_document_share_DocumentId_ActorUserId_RequestKey ON dbo.fn_document_share (DocumentId, ActorUserId, RequestKey) WHERE RequestKey IS NOT NULL;
