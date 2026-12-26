-- 386：将 FAQ 写、目录管理、订阅管理和发布授权管理展开为精确动作权限，并改写存量 API Key JSON。

INSERT INTO dbo.fn_identity_role_permission (RoleId, PermissionCode)
SELECT legacy.RoleId, actions.PermissionCode
FROM dbo.fn_identity_role_permission AS legacy
CROSS JOIN (
    VALUES
        (N'ai.knowledge_faqs.create'),
        (N'ai.knowledge_faqs.update'),
        (N'ai.knowledge_faqs.restore'),
        (N'ai.knowledge_faqs.copy')
) AS actions(PermissionCode)
WHERE legacy.PermissionCode = N'ai.knowledge_faqs.write'
  AND NOT EXISTS (
    SELECT 1
    FROM dbo.fn_identity_role_permission AS existing
    WHERE existing.RoleId = legacy.RoleId
      AND existing.PermissionCode = actions.PermissionCode
  );

DELETE FROM dbo.fn_identity_role_permission
WHERE PermissionCode = N'ai.knowledge_faqs.write';


INSERT INTO dbo.fn_identity_role_permission (RoleId, PermissionCode)
SELECT legacy.RoleId, actions.PermissionCode
FROM dbo.fn_identity_role_permission AS legacy
CROSS JOIN (
    VALUES
        (N'ai.knowledge_directories.create'),
        (N'ai.knowledge_directories.update'),
        (N'ai.knowledge_directories.delete'),
        (N'ai.knowledge_directories.batch')
) AS actions(PermissionCode)
WHERE legacy.PermissionCode = N'ai.knowledge_directories.manage'
  AND NOT EXISTS (
    SELECT 1
    FROM dbo.fn_identity_role_permission AS existing
    WHERE existing.RoleId = legacy.RoleId
      AND existing.PermissionCode = actions.PermissionCode
  );

DELETE FROM dbo.fn_identity_role_permission
WHERE PermissionCode = N'ai.knowledge_directories.manage';


INSERT INTO dbo.fn_identity_role_permission (RoleId, PermissionCode)
SELECT legacy.RoleId, actions.PermissionCode
FROM dbo.fn_identity_role_permission AS legacy
CROSS JOIN (
    VALUES
        (N'tenancy.tenant_subscriptions.create'),
        (N'tenancy.tenant_subscriptions.cancel'),
        (N'tenancy.tenant_subscriptions.purchase'),
        (N'tenancy.tenant_subscriptions.checkout'),
        (N'tenancy.tenant_subscriptions.fulfillment_retry')
) AS actions(PermissionCode)
WHERE legacy.PermissionCode = N'tenancy.tenant_subscriptions.manage'
  AND NOT EXISTS (
    SELECT 1
    FROM dbo.fn_identity_role_permission AS existing
    WHERE existing.RoleId = legacy.RoleId
      AND existing.PermissionCode = actions.PermissionCode
  );

DELETE FROM dbo.fn_identity_role_permission
WHERE PermissionCode = N'tenancy.tenant_subscriptions.manage';


INSERT INTO dbo.fn_identity_role_permission (RoleId, PermissionCode)
SELECT legacy.RoleId, actions.PermissionCode
FROM dbo.fn_identity_role_permission AS legacy
CROSS JOIN (
    VALUES
        (N'reporting.definition_grants.update')
) AS actions(PermissionCode)
WHERE legacy.PermissionCode = N'reporting.definition_grants.manage'
  AND NOT EXISTS (
    SELECT 1
    FROM dbo.fn_identity_role_permission AS existing
    WHERE existing.RoleId = legacy.RoleId
      AND existing.PermissionCode = actions.PermissionCode
  );

DELETE FROM dbo.fn_identity_role_permission
WHERE PermissionCode = N'reporting.definition_grants.manage';


UPDATE dbo.fn_identity_api_key
SET PermissionsJson = rebuilt.Json
FROM dbo.fn_identity_api_key AS apiKey
CROSS APPLY (
    SELECT
        CASE
            WHEN COUNT(*) = 0 THEN N'[]'
            ELSE N'[' + STRING_AGG(quoted.Value, N',') WITHIN GROUP (ORDER BY quoted.SortKey) + N']'
        END AS Json
    FROM (
        SELECT DISTINCT
            permissions.PermissionCode AS SortKey,
            N'"' + STRING_ESCAPE(permissions.PermissionCode, N'json') + N'"' AS Value
        FROM (
            SELECT CAST(element.value AS nvarchar(160)) AS PermissionCode
            FROM OPENJSON(apiKey.PermissionsJson) AS element
            WHERE element.value NOT IN (N'ai.knowledge_faqs.write', N'ai.knowledge_directories.manage', N'tenancy.tenant_subscriptions.manage', N'reporting.definition_grants.manage')
            UNION ALL
            
            SELECT actions.PermissionCode
            FROM OPENJSON(apiKey.PermissionsJson) AS manageProbe
            CROSS JOIN (
                VALUES
                    (N'ai.knowledge_faqs.create'),
                    (N'ai.knowledge_faqs.update'),
                    (N'ai.knowledge_faqs.restore'),
                    (N'ai.knowledge_faqs.copy')
            ) AS actions(PermissionCode)
            WHERE manageProbe.value = N'ai.knowledge_faqs.write'
            UNION ALL
            SELECT actions.PermissionCode
            FROM OPENJSON(apiKey.PermissionsJson) AS manageProbe
            CROSS JOIN (
                VALUES
                    (N'ai.knowledge_directories.create'),
                    (N'ai.knowledge_directories.update'),
                    (N'ai.knowledge_directories.delete'),
                    (N'ai.knowledge_directories.batch')
            ) AS actions(PermissionCode)
            WHERE manageProbe.value = N'ai.knowledge_directories.manage'
            UNION ALL
            SELECT actions.PermissionCode
            FROM OPENJSON(apiKey.PermissionsJson) AS manageProbe
            CROSS JOIN (
                VALUES
                    (N'tenancy.tenant_subscriptions.create'),
                    (N'tenancy.tenant_subscriptions.cancel'),
                    (N'tenancy.tenant_subscriptions.purchase'),
                    (N'tenancy.tenant_subscriptions.checkout'),
                    (N'tenancy.tenant_subscriptions.fulfillment_retry')
            ) AS actions(PermissionCode)
            WHERE manageProbe.value = N'tenancy.tenant_subscriptions.manage'
            UNION ALL
            SELECT actions.PermissionCode
            FROM OPENJSON(apiKey.PermissionsJson) AS manageProbe
            CROSS JOIN (
                VALUES
                    (N'reporting.definition_grants.update')
            ) AS actions(PermissionCode)
            WHERE manageProbe.value = N'reporting.definition_grants.manage'
        ) AS permissions
    ) AS quoted
) AS rebuilt
WHERE apiKey.PermissionsJson LIKE N'%ai.knowledge_faqs.write%'
   OR apiKey.PermissionsJson LIKE N'%ai.knowledge_directories.manage%'
   OR apiKey.PermissionsJson LIKE N'%tenancy.tenant_subscriptions.manage%'
   OR apiKey.PermissionsJson LIKE N'%reporting.definition_grants.manage%';
