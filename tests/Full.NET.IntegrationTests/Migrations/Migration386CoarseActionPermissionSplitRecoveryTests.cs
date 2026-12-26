using System.Data.Common;
using System.Text.Json;
using Dapper;
using Full.NET.Data.Abstractions;
using Full.NET.Data.Providers;
using Full.NET.IntegrationTests.Data;
using Full.NET.Migrations.DbUp;
using Microsoft.Data.SqlClient;

namespace Full.NET.IntegrationTests.Migrations;

/// <summary>
/// 验证 386 将 FAQ 写、目录管理、订阅管理和发布授权管理展开为精确动作权限，并安全处理角色重复授权与 API Key JSON 去重。
/// </summary>
[TestClass]
[DoNotParallelize]
public sealed class Migration386CoarseActionPermissionSplitRecoveryTests
{
    private const string ScriptToken = "386_CoarseActionPermissionSplit.sql";
    private const string UnrelatedPermission = "identity.roles.read";

    private static readonly string[] LegacyPermissions =
    [
        "ai.knowledge_faqs.write",
        "ai.knowledge_directories.manage",
        "tenancy.tenant_subscriptions.manage",
        "reporting.definition_grants.manage",
    ];

    private static readonly string[] ActionPermissions =
    [
        "ai.knowledge_faqs.create",
        "ai.knowledge_faqs.update",
        "ai.knowledge_faqs.restore",
        "ai.knowledge_faqs.copy",
        "ai.knowledge_directories.create",
        "ai.knowledge_directories.update",
        "ai.knowledge_directories.delete",
        "ai.knowledge_directories.batch",
        "tenancy.tenant_subscriptions.create",
        "tenancy.tenant_subscriptions.cancel",
        "tenancy.tenant_subscriptions.purchase",
        "tenancy.tenant_subscriptions.checkout",
        "tenancy.tenant_subscriptions.fulfillment_retry",
        "reporting.definition_grants.update",
    ];

    [TestMethod]
    public async Task SqlServer_expands_legacy_role_and_api_key_grants() =>
        await ExpandAsync(DatabaseProvider.SqlServer, insertExistingAction: false, duplicateApiKey: false);

    [TestMethod]
    public async Task MySql_expands_legacy_role_and_api_key_grants() =>
        await ExpandAsync(DatabaseProvider.MySql, insertExistingAction: false, duplicateApiKey: false);

    [TestMethod]
    public async Task SqlServer_deduplicates_existing_action_grants() =>
        await ExpandAsync(DatabaseProvider.SqlServer, insertExistingAction: true, duplicateApiKey: true);

    [TestMethod]
    public async Task MySql_partial_expansion_converges_on_rerun() =>
        await ExpandAsync(DatabaseProvider.MySql, insertExistingAction: true, duplicateApiKey: true);

    [TestMethod]
    [DataRow(DatabaseProvider.PostgreSql)]
    [DataRow(DatabaseProvider.Oracle)]
    public async Task Additional_provider_expands_legacy_role_and_api_key_grants(DatabaseProvider provider) =>
        await ExpandAsync(provider, insertExistingAction: false, duplicateApiKey: false);

    private static async Task ExpandAsync(DatabaseProvider provider, bool insertExistingAction, bool duplicateApiKey)
    {
        using var deadline = new CancellationTokenSource(TimeSpan.FromMinutes(8));
        await using var extra = provider is DatabaseProvider.PostgreSql or DatabaseProvider.Oracle
            ? await AdditionalDatabaseFixture.StartAsync(provider, deadline.Token) : null;
        var connectionString = provider switch
        {
            DatabaseProvider.SqlServer => await SharedDatabaseFixture.CreateSqlServerDatabaseAsync(),
            DatabaseProvider.MySql => await SharedDatabaseFixture.CreateMySqlDatabaseAsync(),
            _ => extra!.ConnectionString,
        };
        var runner = ReviewFixMigrationRecoverySupport.CreateRunner(provider, connectionString);
        if (provider is DatabaseProvider.SqlServer or DatabaseProvider.MySql)
        {
            await MigrationRecoverySchema.InitializeAsync(runner, provider, connectionString,
                template => ReviewFixMigrationRecoverySupport.CreateRunner(provider, template));
        }
        else
        {
            await runner.MigrateAsync(deadline.Token);
        }

        await using var connection = await OpenAsync(provider, connectionString, deadline.Token);
        var roleId = Guid.CreateVersion7();
        var userId = Guid.CreateVersion7();
        var apiKeyId = Guid.CreateVersion7();
        var apiKeyJson = duplicateApiKey
            ? JsonSerializer.Serialize(new[] { LegacyPermissions[0], ActionPermissions[0], UnrelatedPermission, LegacyPermissions[0], ActionPermissions[0] })
            : JsonSerializer.Serialize(LegacyPermissions.Concat([UnrelatedPermission]).ToArray());
        await SeedAsync(connection, provider, roleId, userId, apiKeyId, apiKeyJson, insertExistingAction, deadline.Token);
        await DeleteScriptAsync(connection, provider, deadline.Token);

        var recovered = await runner.MigrateAsync(deadline.Token);
        Assert.AreEqual(1, recovered.ExecutedScriptCount);
        await AssertRolePermissionsAsync(connection, roleId, ActionPermissions, deadline.Token);
        Assert.AreEqual(0, await CountLegacyRolePermissionsAsync(connection, deadline.Token));
        // 去重场景的 API Key 只带 FAQ 写权限及其已存在动作，展开后只能得到四个 FAQ 动作加无关权限。
        await AssertApiKeyPermissionsAsync(connection, apiKeyId, duplicateApiKey
            ? [ActionPermissions[0], ActionPermissions[1], ActionPermissions[2], ActionPermissions[3], UnrelatedPermission]
            : [.. ActionPermissions, UnrelatedPermission], deadline.Token);
        Assert.AreEqual(0, (await runner.MigrateAsync(deadline.Token)).ExecutedScriptCount);
    }

    private static async Task<DbConnection> OpenAsync(DatabaseProvider provider, string connectionString, CancellationToken token)
    {
        DbConnection connection = provider switch
        {
            DatabaseProvider.SqlServer => new SqlConnection(connectionString),
            DatabaseProvider.MySql => ReviewFixMigrationRecoverySupport.MySqlConnection(connectionString),
            // PostgreSQL/Oracle 走框架连接包装：Oracle 原生驱动不接受 DbType.Guid，PostgreSQL 原生连接会把字符串数组绑成单个参数。
            _ => RelationalProvider.Create(provider, connectionString),
        };
        await connection.OpenAsync(token);
        return connection;
    }

    private static async Task SeedAsync(DbConnection connection, DatabaseProvider provider, Guid roleId, Guid userId,
        Guid apiKeyId, string apiKeyPermissionsJson, bool insertExistingAction, CancellationToken token)
    {
        var prefix = provider == DatabaseProvider.SqlServer ? "dbo." : "";
        await connection.ExecuteAsync(new CommandDefinition($"""
            INSERT INTO {prefix}fn_identity_role
                (Id, TenantId, ScopeKey, Code, Name, IsSystem, IsActive,
                 IsSuperAdministrator, CreatedAtUtc, UpdatedAtUtc, Version)
            VALUES
                (@RoleId, NULL, 'host', @RoleCode, 'Legacy Split Role', 0, 1,
                 0, @Now, NULL, 1);
            INSERT INTO {prefix}fn_identity_user
                (Id, TenantId, ScopeKey, Username, NormalizedUsername, DisplayName,
                 PasswordHash, IsActive, FailedLoginCount, LockoutEndUtc,
                 SecurityStamp, CreatedAtUtc, UpdatedAtUtc, Version)
            VALUES
                (@UserId, NULL, 'host', @Username, @NormalizedUsername, 'API Split User',
                 'unused', 1, 0, NULL, @SecurityStamp, @Now, NULL, 1);
            INSERT INTO {prefix}fn_identity_api_key
                (Id, UserId, DisplayName, KeyPrefix, KeyHash, PermissionsJson,
                 ExpiresAtUtc, IsActive, LastUsedAtUtc, DisabledAtUtc,
                 CreatedAtUtc, UpdatedAtUtc, Version)
            VALUES
                (@ApiKeyId, @UserId, 'Legacy Split Key', @KeyPrefix, @KeyHash,
                 @PermissionsJson, NULL, 1, NULL, NULL, @Now, NULL, 1);
            """,
            new
            {
                RoleId = roleId,
                RoleCode = $"split-{roleId:N}"[..24],
                UserId = userId,
                Username = $"split-{userId:N}"[..24],
                NormalizedUsername = $"split-{userId:N}"[..24],
                SecurityStamp = Guid.NewGuid().ToString("N"),
                ApiKeyId = apiKeyId,
                KeyPrefix = userId.ToString("N")[..12],
                KeyHash = Guid.NewGuid().ToString("N"),
                PermissionsJson = apiKeyPermissionsJson,
                Now = DateTimeOffset.UtcNow,
            }, cancellationToken: token));

        foreach (var permission in LegacyPermissions)
        {
            await connection.ExecuteAsync(new CommandDefinition(
                $"INSERT INTO {prefix}fn_identity_role_permission (RoleId, PermissionCode) VALUES (@RoleId, @PermissionCode)",
                new { RoleId = roleId, PermissionCode = permission }, cancellationToken: token));
        }

        if (insertExistingAction)
        {
            await connection.ExecuteAsync(new CommandDefinition(
                $"INSERT INTO {prefix}fn_identity_role_permission (RoleId, PermissionCode) VALUES (@RoleId, @PermissionCode)",
                new { RoleId = roleId, PermissionCode = ActionPermissions[0] }, cancellationToken: token));
        }
    }

    private static Task DeleteScriptAsync(DbConnection connection, DatabaseProvider provider, CancellationToken token) =>
        provider switch
        {
            DatabaseProvider.SqlServer => connection.ExecuteAsync(new CommandDefinition(
                "DELETE FROM dbo.SchemaVersions WHERE ScriptName LIKE @Pattern",
                new { Pattern = "%" + ScriptToken }, cancellationToken: token)),
            DatabaseProvider.Oracle => connection.ExecuteAsync(new CommandDefinition(
                "DELETE FROM SchemaVersions WHERE ScriptName LIKE @Pattern",
                new { Pattern = "%" + ScriptToken }, cancellationToken: token)),
            _ => connection.ExecuteAsync(new CommandDefinition(
                "DELETE FROM schemaversions WHERE ScriptName LIKE @Pattern",
                new { Pattern = "%" + ScriptToken }, cancellationToken: token)),
        };

    private static async Task AssertRolePermissionsAsync(DbConnection connection, Guid roleId, string[] expected, CancellationToken token)
    {
        var permissions = (await connection.QueryAsync<string>(new CommandDefinition(
            "SELECT PermissionCode FROM fn_identity_role_permission WHERE RoleId = @RoleId ORDER BY PermissionCode",
            new { RoleId = roleId }, cancellationToken: token))).ToArray();
        CollectionAssert.AreEquivalent(expected, permissions);
    }

    private static Task<int> CountLegacyRolePermissionsAsync(DbConnection connection, CancellationToken token) =>
        connection.ExecuteScalarAsync<int>(new CommandDefinition(
            """
            SELECT COUNT(*)
            FROM fn_identity_role_permission
            WHERE PermissionCode IN (@FaqWrite, @DirectoryManage, @SubscriptionManage, @GrantManage)
            """,
            new
            {
                FaqWrite = LegacyPermissions[0],
                DirectoryManage = LegacyPermissions[1],
                SubscriptionManage = LegacyPermissions[2],
                GrantManage = LegacyPermissions[3],
            }, cancellationToken: token));

    private static async Task AssertApiKeyPermissionsAsync(DbConnection connection, Guid apiKeyId, string[] expected, CancellationToken token)
    {
        var json = await connection.ExecuteScalarAsync<string>(new CommandDefinition(
            "SELECT PermissionsJson FROM fn_identity_api_key WHERE Id = @ApiKeyId",
            new { ApiKeyId = apiKeyId }, cancellationToken: token));
        var permissions = JsonSerializer.Deserialize<string[]>(json ?? "[]") ?? [];
        CollectionAssert.AreEquivalent(expected, permissions);
    }
}
