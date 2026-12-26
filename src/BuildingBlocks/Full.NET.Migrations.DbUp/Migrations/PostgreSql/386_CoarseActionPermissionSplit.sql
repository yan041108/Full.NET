-- 386：将 FAQ 写、目录管理、订阅管理和发布授权管理展开为精确动作权限，并改写存量 API Key JSON。

INSERT INTO fn_identity_role_permission (RoleId, PermissionCode)
SELECT legacy.RoleId, actions.PermissionCode
FROM fn_identity_role_permission AS legacy
CROSS JOIN (
    VALUES
        ('ai.knowledge_faqs.create'),
        ('ai.knowledge_faqs.update'),
        ('ai.knowledge_faqs.restore'),
        ('ai.knowledge_faqs.copy')
) AS actions(PermissionCode)
WHERE legacy.PermissionCode = 'ai.knowledge_faqs.write'
  AND NOT EXISTS (
    SELECT 1
    FROM fn_identity_role_permission AS existing
    WHERE existing.RoleId = legacy.RoleId
      AND existing.PermissionCode = actions.PermissionCode
  );

DELETE FROM fn_identity_role_permission
WHERE PermissionCode = 'ai.knowledge_faqs.write';


INSERT INTO fn_identity_role_permission (RoleId, PermissionCode)
SELECT legacy.RoleId, actions.PermissionCode
FROM fn_identity_role_permission AS legacy
CROSS JOIN (
    VALUES
        ('ai.knowledge_directories.create'),
        ('ai.knowledge_directories.update'),
        ('ai.knowledge_directories.delete'),
        ('ai.knowledge_directories.batch')
) AS actions(PermissionCode)
WHERE legacy.PermissionCode = 'ai.knowledge_directories.manage'
  AND NOT EXISTS (
    SELECT 1
    FROM fn_identity_role_permission AS existing
    WHERE existing.RoleId = legacy.RoleId
      AND existing.PermissionCode = actions.PermissionCode
  );

DELETE FROM fn_identity_role_permission
WHERE PermissionCode = 'ai.knowledge_directories.manage';


INSERT INTO fn_identity_role_permission (RoleId, PermissionCode)
SELECT legacy.RoleId, actions.PermissionCode
FROM fn_identity_role_permission AS legacy
CROSS JOIN (
    VALUES
        ('tenancy.tenant_subscriptions.create'),
        ('tenancy.tenant_subscriptions.cancel'),
        ('tenancy.tenant_subscriptions.purchase'),
        ('tenancy.tenant_subscriptions.checkout'),
        ('tenancy.tenant_subscriptions.fulfillment_retry')
) AS actions(PermissionCode)
WHERE legacy.PermissionCode = 'tenancy.tenant_subscriptions.manage'
  AND NOT EXISTS (
    SELECT 1
    FROM fn_identity_role_permission AS existing
    WHERE existing.RoleId = legacy.RoleId
      AND existing.PermissionCode = actions.PermissionCode
  );

DELETE FROM fn_identity_role_permission
WHERE PermissionCode = 'tenancy.tenant_subscriptions.manage';


INSERT INTO fn_identity_role_permission (RoleId, PermissionCode)
SELECT legacy.RoleId, actions.PermissionCode
FROM fn_identity_role_permission AS legacy
CROSS JOIN (
    VALUES
        ('reporting.definition_grants.update')
) AS actions(PermissionCode)
WHERE legacy.PermissionCode = 'reporting.definition_grants.manage'
  AND NOT EXISTS (
    SELECT 1
    FROM fn_identity_role_permission AS existing
    WHERE existing.RoleId = legacy.RoleId
      AND existing.PermissionCode = actions.PermissionCode
  );

DELETE FROM fn_identity_role_permission
WHERE PermissionCode = 'reporting.definition_grants.manage';


UPDATE fn_identity_api_key AS apiKey
SET PermissionsJson = rebuilt.Json
FROM (
    SELECT
        source.Id,
        COALESCE((
            SELECT jsonb_agg(to_jsonb(mapped.PermissionCode) ORDER BY mapped.PermissionCode)::text
            FROM (
                SELECT DISTINCT permissions.PermissionCode
                FROM (
                    SELECT elem AS PermissionCode
                    FROM jsonb_array_elements_text(source.PermissionsJson::jsonb) AS elem
                    WHERE elem NOT IN ('ai.knowledge_faqs.write', 'ai.knowledge_directories.manage', 'tenancy.tenant_subscriptions.manage', 'reporting.definition_grants.manage')
                    UNION ALL
                    
            SELECT unnest(ARRAY['ai.knowledge_faqs.create', 'ai.knowledge_faqs.update', 'ai.knowledge_faqs.restore', 'ai.knowledge_faqs.copy']) AS PermissionCode
            FROM jsonb_array_elements_text(source.PermissionsJson::jsonb) AS manageProbe(value)
            WHERE manageProbe.value = 'ai.knowledge_faqs.write'
            UNION ALL
            SELECT unnest(ARRAY['ai.knowledge_directories.create', 'ai.knowledge_directories.update', 'ai.knowledge_directories.delete', 'ai.knowledge_directories.batch']) AS PermissionCode
            FROM jsonb_array_elements_text(source.PermissionsJson::jsonb) AS manageProbe(value)
            WHERE manageProbe.value = 'ai.knowledge_directories.manage'
            UNION ALL
            SELECT unnest(ARRAY['tenancy.tenant_subscriptions.create', 'tenancy.tenant_subscriptions.cancel', 'tenancy.tenant_subscriptions.purchase', 'tenancy.tenant_subscriptions.checkout', 'tenancy.tenant_subscriptions.fulfillment_retry']) AS PermissionCode
            FROM jsonb_array_elements_text(source.PermissionsJson::jsonb) AS manageProbe(value)
            WHERE manageProbe.value = 'tenancy.tenant_subscriptions.manage'
            UNION ALL
            SELECT unnest(ARRAY['reporting.definition_grants.update']) AS PermissionCode
            FROM jsonb_array_elements_text(source.PermissionsJson::jsonb) AS manageProbe(value)
            WHERE manageProbe.value = 'reporting.definition_grants.manage'
                ) AS permissions
            ) AS mapped
        ), '[]') AS Json
    FROM fn_identity_api_key AS source
) AS rebuilt
WHERE apiKey.Id = rebuilt.Id
  AND (apiKey.PermissionsJson LIKE '%ai.knowledge_faqs.write%'
   OR apiKey.PermissionsJson LIKE '%ai.knowledge_directories.manage%'
   OR apiKey.PermissionsJson LIKE '%tenancy.tenant_subscriptions.manage%'
   OR apiKey.PermissionsJson LIKE '%reporting.definition_grants.manage%');
