using Full.NET.Data.Abstractions;
using Full.NET.Migrations.DbUp;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using MySqlConnector;

namespace Full.NET.IntegrationTests.Migrations;

public sealed partial class MySqlProtocolEngineBoundaryTests
{
    [TestMethod]
    public Task TiDb_version_table_permissions_allow_append_and_reject_mutation() =>
        WithDatabaseAsync(false, VerifyTiDbVersionPermissionsAsync);

    private static async Task VerifyTiDbVersionPermissionsAsync(MySqlConnectionStringBuilder settings, bool _, CancellationToken token)
    {
        await using var admin = new MySqlConnection(settings.ConnectionString);
        await admin.OpenAsync(token);
        await ExecuteTiDbPermissionSqlAsync(admin, "SET GLOBAL tidb_enable_check_constraint=ON", token);
        await ExecuteTiDbPermissionSqlAsync(admin, "CREATE DATABASE fnimmutability", token);
        settings.Database = "fnimmutability";
        var root = Directory.CreateTempSubdirectory("fullnet-tidb-version-grants-");
        try
        {
            var manifest = new FrameworkManifestMigrationOptions { ContentRoot = root.FullName };
            await File.WriteAllTextAsync(Path.Combine(root.FullName, manifest.RelativePath), """
                {"migrationInventory":{"selectionStatus":"preset-test","scripts":[
                  {"name":"009_UuidBinaryContract.sql"},{"name":"102_WorkflowFirstVerticalSlice.sql"},
                  {"name":"104_NotificationsPlatformExtension.sql"},{"name":"323_WorkflowExecutionEpochs.sql"}]}}
                """, token);
            var options = new DatabaseOptions
            {
                Provider = DatabaseProvider.TiDb, ConnectionString = settings.ConnectionString,
                MySqlGuidStorageMode = MySqlGuidStorageMode.Binary16,
            };
            var runner = new DbUpMigrationRunner(Options.Create(options), NullLoggerFactory.Instance,
                Options.Create(new UuidBinaryContractOptions()), Options.Create(new PreV1NamingContractOptions()), Options.Create(manifest));
            Assert.AreEqual(1, (await runner.MigrateAsync(token)).ExecutedScriptCount);
            await admin.ChangeDatabaseAsync(settings.Database, token);

            const string parent = "UNHEX('01989abcdef070008000000000000001')";
            const string version = "UNHEX('01989abcdef070008000000000000002')";
            await ExecuteTiDbPermissionSqlAsync(admin, $$"""
                INSERT INTO fn_workflow_definition (Id,ScopeKey,TenantScopeKey,DefinitionKey,CreatedById,CreatedAtUtc)
                VALUES ({{parent}},'host','host','grant-probe',{{parent}},UTC_TIMESTAMP(6));
                INSERT INTO fn_workflow_form_definition (Id,ScopeKey,TenantScopeKey,FormKey,DraftSchemaJson,DraftRevision,CreatedById,CreatedAtUtc)
                VALUES ({{parent}},'host','host','grant-probe','{}',1,{{parent}},UTC_TIMESTAMP(6));
                INSERT INTO fn_notifications_template
                    (Id,ScopeKey,TenantScopeKey,TemplateKey,ChannelKey,ContentCategoryKey,DraftSubject,DraftBodyJson,
                     DraftParameterSchemaJson,DraftRevision,CreatedById,CreatedAtUtc)
                VALUES ({{parent}},'host','host','grant-probe','mail','transactional','试验','{}','{}',1,{{parent}},UTC_TIMESTAMP(6));
                INSERT INTO fn_notifications_provider_profile
                    (Id,ScopeKey,TenantScopeKey,ProfileKey,ProviderTypeKey,NonSecretConfigJson,DraftRevision,CreatedById,CreatedAtUtc)
                VALUES ({{parent}},'host','host','grant-probe','mail','{}',1,{{parent}},UTC_TIMESTAMP(6));
                INSERT INTO fn_notifications_binding
                    (Id,ScopeKey,TenantScopeKey,BindingKey,DraftDispatchModeKey,DraftJson,DraftRevision,CreatedById,CreatedAtUtc)
                VALUES ({{parent}},'host','host','grant-probe','single','{}',1,{{parent}},UTC_TIMESTAMP(6));
                """, token);

            (string Table, string ColumnsAndValues)[] appendCases =
            [
                ("fn_workflow_form_version", $$"""
                    (Id,FormDefinitionId,VersionNumber,SchemaVersion,AdapterVersion,ComponentCatalogVersion,
                     FormSchemaJson,WebRenderSchemaJson,ContentHash,PublishedById,PublishedAtUtc)
                    VALUES ({{version}},{{parent}},1,1,1,1,'{}','{}',REPEAT('a',64),{{parent}},UTC_TIMESTAMP(6))
                    """),
                ("fn_workflow_definition_version", $$"""
                    (Id,DefinitionId,FormVersionId,VersionNumber,SchemaVersion,CanonicalJson,ContentHash,PublishedById,PublishedAtUtc)
                    VALUES ({{version}},{{parent}},{{version}},1,1,'{}',REPEAT('a',64),{{parent}},UTC_TIMESTAMP(6))
                    """),
                ("fn_notifications_template_version", $$"""
                    (Id,TemplateId,VersionNumber,SchemaVersion,Subject,BodyJson,ParameterSchemaJson,ContentClassificationKey,
                     ContentHash,PublishedById,PublishedAtUtc)
                    VALUES ({{version}},{{parent}},1,1,'试验','{}','{}','normal',REPEAT('a',64),{{parent}},UTC_TIMESTAMP(6))
                    """),
                ("fn_notifications_provider_profile_version", $$"""
                    (Id,ProfileId,VersionNumber,ProviderTypeKey,AdapterVersion,NonSecretConfigJson,ContentHash,PublishedById,PublishedAtUtc)
                    VALUES ({{version}},{{parent}},1,'mail','1','{}',REPEAT('a',64),{{parent}},UTC_TIMESTAMP(6))
                    """),
                ("fn_notifications_binding_version", $$"""
                    (Id,BindingId,VersionNumber,ProducerKey,SceneKey,ChannelKey,DispatchModeKey,BindingTargetsJson,ContentHash,PublishedById,PublishedAtUtc)
                    VALUES ({{version}},{{parent}},1,'test','test','mail','single','[]',REPEAT('a',64),{{parent}},UTC_TIMESTAMP(6))
                    """),
            ];
            settings.UserID = "fn_version_app";
            settings.Password = Guid.NewGuid().ToString("N");
            await ExecuteTiDbPermissionSqlAsync(admin, $"CREATE USER 'fn_version_app'@'%' IDENTIFIED BY '{settings.Password}'", token);
            await ExecuteTiDbPermissionSqlAsync(admin,
                "GRANT SELECT,UPDATE ON fnimmutability.fn_workflow_definition TO 'fn_version_app'@'%'", token);
            foreach (var (table, _) in appendCases)
                await ExecuteTiDbPermissionSqlAsync(admin, $"GRANT SELECT,INSERT ON fnimmutability.{table} TO 'fn_version_app'@'%'", token);

            await using (var runtime = new MySqlConnection(settings.ConnectionString))
            {
                await runtime.OpenAsync(token);
                Assert.AreEqual(1, await ExecuteTiDbPermissionSqlAsync(runtime,
                    $"UPDATE fn_workflow_definition SET Version=2 WHERE Id={parent}", token));
                foreach (var (table, columnsAndValues) in appendCases)
                {
                    Assert.AreEqual(1, await ExecuteTiDbPermissionSqlAsync(runtime, $"INSERT INTO {table} {columnsAndValues}", token));
                    await AssertTiDbVersionAsync(runtime, table, version, token);
                    foreach (var sql in new[]
                    {
                        $"UPDATE {table} SET VersionNumber=2 WHERE Id={version}",
                        $"DELETE FROM {table} WHERE Id={version}",
                        $"REPLACE INTO {table} {columnsAndValues}",
                        $"INSERT INTO {table} {columnsAndValues} ON DUPLICATE KEY UPDATE VersionNumber=2",
                        $"ALTER TABLE {table} ADD COLUMN UnexpectedColumn INT NULL",
                    })
                    {
                        var denied = await Assert.ThrowsExactlyAsync<MySqlException>(() => ExecuteTiDbPermissionSqlAsync(runtime, sql, token));
                        Assert.IsTrue(denied.Number is 1142 or 8121, $"预期权限拒绝，实际为 {denied.Number}。");
                    }
                    await AssertTiDbVersionAsync(runtime, table, version, token);
                }
            }

            // 数据库级角色权限会与表级权限叠加。只在隔离库中用回滚事务验证授权反例。
            await ExecuteTiDbPermissionSqlAsync(admin, """
                CREATE ROLE 'fn_version_database_writer';
                GRANT UPDATE,DELETE ON fnimmutability.* TO 'fn_version_database_writer';
                GRANT 'fn_version_database_writer' TO 'fn_version_app'@'%';
                """, token);
            await using (var runtime = new MySqlConnection(settings.ConnectionString))
            {
                await runtime.OpenAsync(token);
                await ExecuteTiDbPermissionSqlAsync(runtime, "SET ROLE 'fn_version_database_writer'", token);
                await using var transaction = await runtime.BeginTransactionAsync(token);
                await using var probe = runtime.CreateCommand();
                probe.Transaction = transaction;
                foreach (var (table, _) in appendCases)
                {
                    probe.CommandText = $"UPDATE {table} SET VersionNumber=2 WHERE Id={version}";
                    Assert.AreEqual(1, await probe.ExecuteNonQueryAsync(token), table);
                }
                await transaction.RollbackAsync(token);
            }

            await ExecuteTiDbPermissionSqlAsync(admin, "REVOKE 'fn_version_database_writer' FROM 'fn_version_app'@'%'", token);
            await using var restricted = new MySqlConnection(settings.ConnectionString);
            await restricted.OpenAsync(token);
            foreach (var (table, _) in appendCases)
            {
                var denied = await Assert.ThrowsExactlyAsync<MySqlException>(() =>
                    ExecuteTiDbPermissionSqlAsync(restricted, $"UPDATE {table} SET VersionNumber=2 WHERE Id={version}", token));
                Assert.IsTrue(denied.Number is 1142 or 8121);
                await AssertTiDbVersionAsync(restricted, table, version, token);
            }
        }
        finally
        {
            root.Delete(true);
        }
    }

    private static async Task<int> ExecuteTiDbPermissionSqlAsync(MySqlConnection connection, string sql, CancellationToken token)
    {
        await using var command = connection.CreateCommand();
        command.CommandText = sql;
        return await command.ExecuteNonQueryAsync(token);
    }

    private static async Task AssertTiDbVersionAsync(MySqlConnection connection, string table, string version, CancellationToken token)
    {
        await using var command = connection.CreateCommand();
        command.CommandText = $"SELECT VersionNumber FROM {table} WHERE Id={version}";
        Assert.AreEqual(1, await command.ExecuteScalarAsync(token), table);
    }
}
