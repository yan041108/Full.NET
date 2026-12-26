-- 386：将 FAQ 写、目录管理、订阅管理和发布授权管理展开为精确动作权限，并改写存量 API Key JSON。

INSERT INTO fn_identity_role_permission (RoleId, PermissionCode)
SELECT legacy.RoleId, actions.PermissionCode
FROM fn_identity_role_permission AS legacy
INNER JOIN (
    SELECT 'ai.knowledge_faqs.create' AS PermissionCode
    UNION ALL SELECT 'ai.knowledge_faqs.update'
    UNION ALL SELECT 'ai.knowledge_faqs.restore'
    UNION ALL SELECT 'ai.knowledge_faqs.copy'
) AS actions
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
INNER JOIN (
    SELECT 'ai.knowledge_directories.create' AS PermissionCode
    UNION ALL SELECT 'ai.knowledge_directories.update'
    UNION ALL SELECT 'ai.knowledge_directories.delete'
    UNION ALL SELECT 'ai.knowledge_directories.batch'
) AS actions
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
INNER JOIN (
    SELECT 'tenancy.tenant_subscriptions.create' AS PermissionCode
    UNION ALL SELECT 'tenancy.tenant_subscriptions.cancel'
    UNION ALL SELECT 'tenancy.tenant_subscriptions.purchase'
    UNION ALL SELECT 'tenancy.tenant_subscriptions.checkout'
    UNION ALL SELECT 'tenancy.tenant_subscriptions.fulfillment_retry'
) AS actions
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
INNER JOIN (
    SELECT 'reporting.definition_grants.update' AS PermissionCode
) AS actions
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
INNER JOIN (
    SELECT
        source.Id,
        CAST(
            CONCAT(
                '[',
                GROUP_CONCAT(JSON_QUOTE(mapped.elem) ORDER BY mapped.elem SEPARATOR ','),
                ']')
            AS JSON) AS PermissionsJson
    FROM fn_identity_api_key AS source
    INNER JOIN (
        SELECT
            distinctMapped.Id,
            distinctMapped.elem
        FROM (
            SELECT
                preserved.Id,
                preserved.elem
            FROM (
                SELECT
                    sourceInner.Id,
                    elements.raw AS elem
                FROM fn_identity_api_key AS sourceInner
                CROSS JOIN JSON_TABLE(
                    sourceInner.PermissionsJson,
                    '$[*]' COLUMNS (
                        raw VARCHAR(160) PATH '$'
                    )
                ) AS elements
                WHERE elements.raw NOT IN ('ai.knowledge_faqs.write', 'ai.knowledge_directories.manage', 'tenancy.tenant_subscriptions.manage', 'reporting.definition_grants.manage')
            ) AS preserved
            UNION ALL
            
            SELECT
                expanded.Id,
                actionCodes.PermissionCode AS elem
            FROM (
                SELECT sourceInner.Id
                FROM fn_identity_api_key AS sourceInner
                CROSS JOIN JSON_TABLE(
                    sourceInner.PermissionsJson,
                    '$[*]' COLUMNS (
                        raw VARCHAR(160) PATH '$'
                    )
                ) AS elements
                WHERE elements.raw = 'ai.knowledge_faqs.write'
            ) AS expanded
            CROSS JOIN (
                SELECT 'ai.knowledge_faqs.create' AS PermissionCode
                UNION ALL SELECT 'ai.knowledge_faqs.update'
                UNION ALL SELECT 'ai.knowledge_faqs.restore'
                UNION ALL SELECT 'ai.knowledge_faqs.copy'
            ) AS actionCodes
            UNION ALL
            SELECT
                expanded.Id,
                actionCodes.PermissionCode AS elem
            FROM (
                SELECT sourceInner.Id
                FROM fn_identity_api_key AS sourceInner
                CROSS JOIN JSON_TABLE(
                    sourceInner.PermissionsJson,
                    '$[*]' COLUMNS (
                        raw VARCHAR(160) PATH '$'
                    )
                ) AS elements
                WHERE elements.raw = 'ai.knowledge_directories.manage'
            ) AS expanded
            CROSS JOIN (
                SELECT 'ai.knowledge_directories.create' AS PermissionCode
                UNION ALL SELECT 'ai.knowledge_directories.update'
                UNION ALL SELECT 'ai.knowledge_directories.delete'
                UNION ALL SELECT 'ai.knowledge_directories.batch'
            ) AS actionCodes
            UNION ALL
            SELECT
                expanded.Id,
                actionCodes.PermissionCode AS elem
            FROM (
                SELECT sourceInner.Id
                FROM fn_identity_api_key AS sourceInner
                CROSS JOIN JSON_TABLE(
                    sourceInner.PermissionsJson,
                    '$[*]' COLUMNS (
                        raw VARCHAR(160) PATH '$'
                    )
                ) AS elements
                WHERE elements.raw = 'tenancy.tenant_subscriptions.manage'
            ) AS expanded
            CROSS JOIN (
                SELECT 'tenancy.tenant_subscriptions.create' AS PermissionCode
                UNION ALL SELECT 'tenancy.tenant_subscriptions.cancel'
                UNION ALL SELECT 'tenancy.tenant_subscriptions.purchase'
                UNION ALL SELECT 'tenancy.tenant_subscriptions.checkout'
                UNION ALL SELECT 'tenancy.tenant_subscriptions.fulfillment_retry'
            ) AS actionCodes
            UNION ALL
            SELECT
                expanded.Id,
                actionCodes.PermissionCode AS elem
            FROM (
                SELECT sourceInner.Id
                FROM fn_identity_api_key AS sourceInner
                CROSS JOIN JSON_TABLE(
                    sourceInner.PermissionsJson,
                    '$[*]' COLUMNS (
                        raw VARCHAR(160) PATH '$'
                    )
                ) AS elements
                WHERE elements.raw = 'reporting.definition_grants.manage'
            ) AS expanded
            CROSS JOIN (
                SELECT 'reporting.definition_grants.update' AS PermissionCode
            ) AS actionCodes
        ) AS distinctMapped
        GROUP BY distinctMapped.Id, distinctMapped.elem
    ) AS mapped
        ON mapped.Id = source.Id
    WHERE source.PermissionsJson LIKE '%ai.knowledge_faqs.write%'
       OR source.PermissionsJson LIKE '%ai.knowledge_directories.manage%'
       OR source.PermissionsJson LIKE '%tenancy.tenant_subscriptions.manage%'
       OR source.PermissionsJson LIKE '%reporting.definition_grants.manage%'
    GROUP BY source.Id
) AS rebuilt ON rebuilt.Id = apiKey.Id
SET apiKey.PermissionsJson = rebuilt.PermissionsJson
WHERE apiKey.PermissionsJson LIKE '%ai.knowledge_faqs.write%'
   OR apiKey.PermissionsJson LIKE '%ai.knowledge_directories.manage%'
   OR apiKey.PermissionsJson LIKE '%tenancy.tenant_subscriptions.manage%'
   OR apiKey.PermissionsJson LIKE '%reporting.definition_grants.manage%';
