-- 386：将 FAQ 写、目录管理、订阅管理和发布授权管理展开为精确动作权限，并改写存量 API Key JSON。

INSERT INTO fn_identity_role_permission (RoleId, PermissionCode)
SELECT legacy.RoleId, actions.PermissionCode
FROM fn_identity_role_permission legacy
CROSS JOIN (
        SELECT 'ai.knowledge_faqs.create' AS PermissionCode FROM dual
        UNION ALL SELECT 'ai.knowledge_faqs.update' FROM dual
        UNION ALL SELECT 'ai.knowledge_faqs.restore' FROM dual
        UNION ALL SELECT 'ai.knowledge_faqs.copy' FROM dual
) actions
WHERE legacy.PermissionCode = 'ai.knowledge_faqs.write'
  AND NOT EXISTS (
    SELECT 1
    FROM fn_identity_role_permission existing
    WHERE existing.RoleId = legacy.RoleId
      AND existing.PermissionCode = actions.PermissionCode
  );

DELETE FROM fn_identity_role_permission
WHERE PermissionCode = 'ai.knowledge_faqs.write';


INSERT INTO fn_identity_role_permission (RoleId, PermissionCode)
SELECT legacy.RoleId, actions.PermissionCode
FROM fn_identity_role_permission legacy
CROSS JOIN (
        SELECT 'ai.knowledge_directories.create' AS PermissionCode FROM dual
        UNION ALL SELECT 'ai.knowledge_directories.update' FROM dual
        UNION ALL SELECT 'ai.knowledge_directories.delete' FROM dual
        UNION ALL SELECT 'ai.knowledge_directories.batch' FROM dual
) actions
WHERE legacy.PermissionCode = 'ai.knowledge_directories.manage'
  AND NOT EXISTS (
    SELECT 1
    FROM fn_identity_role_permission existing
    WHERE existing.RoleId = legacy.RoleId
      AND existing.PermissionCode = actions.PermissionCode
  );

DELETE FROM fn_identity_role_permission
WHERE PermissionCode = 'ai.knowledge_directories.manage';


INSERT INTO fn_identity_role_permission (RoleId, PermissionCode)
SELECT legacy.RoleId, actions.PermissionCode
FROM fn_identity_role_permission legacy
CROSS JOIN (
        SELECT 'tenancy.tenant_subscriptions.create' AS PermissionCode FROM dual
        UNION ALL SELECT 'tenancy.tenant_subscriptions.cancel' FROM dual
        UNION ALL SELECT 'tenancy.tenant_subscriptions.purchase' FROM dual
        UNION ALL SELECT 'tenancy.tenant_subscriptions.checkout' FROM dual
        UNION ALL SELECT 'tenancy.tenant_subscriptions.fulfillment_retry' FROM dual
) actions
WHERE legacy.PermissionCode = 'tenancy.tenant_subscriptions.manage'
  AND NOT EXISTS (
    SELECT 1
    FROM fn_identity_role_permission existing
    WHERE existing.RoleId = legacy.RoleId
      AND existing.PermissionCode = actions.PermissionCode
  );

DELETE FROM fn_identity_role_permission
WHERE PermissionCode = 'tenancy.tenant_subscriptions.manage';


INSERT INTO fn_identity_role_permission (RoleId, PermissionCode)
SELECT legacy.RoleId, actions.PermissionCode
FROM fn_identity_role_permission legacy
CROSS JOIN (
        SELECT 'reporting.definition_grants.update' AS PermissionCode FROM dual
) actions
WHERE legacy.PermissionCode = 'reporting.definition_grants.manage'
  AND NOT EXISTS (
    SELECT 1
    FROM fn_identity_role_permission existing
    WHERE existing.RoleId = legacy.RoleId
      AND existing.PermissionCode = actions.PermissionCode
  );

DELETE FROM fn_identity_role_permission
WHERE PermissionCode = 'reporting.definition_grants.manage';


UPDATE fn_identity_api_key apiKey
SET PermissionsJson = (
    SELECT COALESCE(JSON_ARRAYAGG(mapped.PermissionCode ORDER BY mapped.PermissionCode RETURNING VARCHAR2(4000)), '[]')
    FROM (
        SELECT DISTINCT permissions.PermissionCode
        FROM (
            SELECT preserved.PermissionCode
            FROM JSON_TABLE(apiKey.PermissionsJson, '$[*]' COLUMNS (PermissionCode VARCHAR2(160 CHAR) PATH '$')) preserved
            WHERE preserved.PermissionCode NOT IN ('ai.knowledge_faqs.write', 'ai.knowledge_directories.manage', 'tenancy.tenant_subscriptions.manage', 'reporting.definition_grants.manage')
            UNION ALL
            
            SELECT actions.PermissionCode
            FROM JSON_TABLE(apiKey.PermissionsJson, '$[*]' COLUMNS (PermissionCode VARCHAR2(160 CHAR) PATH '$')) manageProbe
            CROSS JOIN (SELECT 'ai.knowledge_faqs.create' AS PermissionCode FROM dual UNION ALL SELECT 'ai.knowledge_faqs.update' FROM dual UNION ALL SELECT 'ai.knowledge_faqs.restore' FROM dual UNION ALL SELECT 'ai.knowledge_faqs.copy' FROM dual) actions
            WHERE manageProbe.PermissionCode = 'ai.knowledge_faqs.write'
            UNION ALL
            SELECT actions.PermissionCode
            FROM JSON_TABLE(apiKey.PermissionsJson, '$[*]' COLUMNS (PermissionCode VARCHAR2(160 CHAR) PATH '$')) manageProbe
            CROSS JOIN (SELECT 'ai.knowledge_directories.create' AS PermissionCode FROM dual UNION ALL SELECT 'ai.knowledge_directories.update' FROM dual UNION ALL SELECT 'ai.knowledge_directories.delete' FROM dual UNION ALL SELECT 'ai.knowledge_directories.batch' FROM dual) actions
            WHERE manageProbe.PermissionCode = 'ai.knowledge_directories.manage'
            UNION ALL
            SELECT actions.PermissionCode
            FROM JSON_TABLE(apiKey.PermissionsJson, '$[*]' COLUMNS (PermissionCode VARCHAR2(160 CHAR) PATH '$')) manageProbe
            CROSS JOIN (SELECT 'tenancy.tenant_subscriptions.create' AS PermissionCode FROM dual UNION ALL SELECT 'tenancy.tenant_subscriptions.cancel' FROM dual UNION ALL SELECT 'tenancy.tenant_subscriptions.purchase' FROM dual UNION ALL SELECT 'tenancy.tenant_subscriptions.checkout' FROM dual UNION ALL SELECT 'tenancy.tenant_subscriptions.fulfillment_retry' FROM dual) actions
            WHERE manageProbe.PermissionCode = 'tenancy.tenant_subscriptions.manage'
            UNION ALL
            SELECT actions.PermissionCode
            FROM JSON_TABLE(apiKey.PermissionsJson, '$[*]' COLUMNS (PermissionCode VARCHAR2(160 CHAR) PATH '$')) manageProbe
            CROSS JOIN (SELECT 'reporting.definition_grants.update' AS PermissionCode FROM dual) actions
            WHERE manageProbe.PermissionCode = 'reporting.definition_grants.manage'
        ) permissions
    ) mapped
)
WHERE apiKey.PermissionsJson LIKE '%ai.knowledge_faqs.write%'
   OR apiKey.PermissionsJson LIKE '%ai.knowledge_directories.manage%'
   OR apiKey.PermissionsJson LIKE '%tenancy.tenant_subscriptions.manage%'
   OR apiKey.PermissionsJson LIKE '%reporting.definition_grants.manage%';
