-- 流程图、绑定表单及业务标题共同标识一次发布；图摘要仍供运行时验证规范化 JSON。
IF COL_LENGTH(N'dbo.fn_workflow_definition_version', N'PublicationTitleHash') IS NULL
    ALTER TABLE dbo.fn_workflow_definition_version ADD PublicationTitleHash AS
        CONVERT(binary(32), HASHBYTES('SHA2_256', ISNULL(BusinessTitleTemplate, N''))) PERSISTED;
GO
IF NOT EXISTS (SELECT 1 FROM sys.indexes WHERE object_id = OBJECT_ID(N'dbo.fn_workflow_definition_version')
               AND name = N'UX_fn_workflow_definition_version_Publication')
    CREATE UNIQUE INDEX UX_fn_workflow_definition_version_Publication
        ON dbo.fn_workflow_definition_version(DefinitionId, ContentHash, FormVersionId, PublicationTitleHash);

-- 先建立新约束，再移除旧约束；中途失败可以重新执行，历史版本及编号保持完整。
DROP INDEX IF EXISTS UX_fn_workflow_definition_version_Definition_Hash ON dbo.fn_workflow_definition_version;
