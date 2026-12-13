-- 先保护活动名称，再移除会阻止复用已删除名称的旧约束。
CREATE UNIQUE INDEX UX_fn_document_category_Scope_Parent_Name_Active ON fn_document_category (
    CASE WHEN IsDeleted = 0 THEN TenantId END,
    CASE WHEN IsDeleted = 0 THEN ParentId END,
    CASE WHEN IsDeleted = 0 THEN Name END
);
ALTER TABLE fn_document_category DROP CONSTRAINT UX_fn_document_category_Scope_Parent_Name;
CREATE UNIQUE INDEX UX_fn_document_tag_Scope_Name_Active ON fn_document_tag (
    CASE WHEN IsDeleted = 0 THEN TenantId END,
    CASE WHEN IsDeleted = 0 THEN Name END
);
ALTER TABLE fn_document_tag DROP CONSTRAINT UX_fn_document_tag_Scope_Name;
CREATE UNIQUE INDEX UX_fn_files_folder_ParentId_Name_Active ON fn_files_folder (
    CASE WHEN DeletedAtUtc IS NULL THEN TenantId END,
    CASE WHEN DeletedAtUtc IS NULL THEN ParentId END,
    CASE WHEN DeletedAtUtc IS NULL THEN Name END
);
ALTER TABLE fn_files_folder DROP CONSTRAINT UX_fn_files_folder_ParentId_Name;
