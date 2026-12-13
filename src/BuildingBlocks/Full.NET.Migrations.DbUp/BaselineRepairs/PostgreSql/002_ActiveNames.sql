-- 只让活动记录占用名称，Host 和根节点的空作用域也必须参与唯一性判断。
CREATE UNIQUE INDEX UX_fn_document_category_Scope_Parent_Name_Active ON fn_document_category (TenantId, ParentId, Name) NULLS NOT DISTINCT WHERE IsDeleted = 0;
DROP INDEX UX_fn_document_category_Scope_Parent_Name;
CREATE UNIQUE INDEX UX_fn_document_tag_Scope_Name_Active ON fn_document_tag (TenantId, Name) NULLS NOT DISTINCT WHERE IsDeleted = 0;
DROP INDEX UX_fn_document_tag_Scope_Name;
CREATE UNIQUE INDEX UX_fn_files_folder_ParentId_Name_Active ON fn_files_folder (TenantId, ParentId, Name) NULLS NOT DISTINCT WHERE DeletedAtUtc IS NULL;
DROP INDEX UX_fn_files_folder_ParentId_Name;
