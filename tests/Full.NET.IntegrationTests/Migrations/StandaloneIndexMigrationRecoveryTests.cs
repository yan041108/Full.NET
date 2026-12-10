using System.Data.Common;
using Dapper;
using Full.NET.Data.Abstractions;
using Microsoft.Data.SqlClient;

namespace Full.NET.IntegrationTests.Migrations;

/// <summary>验证已建表且部分索引已提交时，迁移重跑可以补齐缺失索引并正确记账。</summary>
[TestClass]
public sealed class StandaloneIndexMigrationRecoveryTests
{
    private static readonly (string Script, string Table, string Index)[] Cases =
    [
        ("127_WorkflowFormSubmissionAttachment.sql", "fn_workflow_form_submission_attachment", "IX_fn_workflow_form_submission_attachment_FileId"),
        ("144_NotificationsIntentAttachment.sql", "fn_notifications_intent_attachment", "IX_fn_notifications_intent_attachment_FileId"),
        ("180_ReportingExportTask.sql", "fn_reporting_export_task", "IX_fn_reporting_export_task_DefinitionId"),
        ("182_PrintingTemplate.sql", "fn_printing_template_version", "UX_fn_printing_template_version_TemplateId_VersionNumber"),
        ("195_GoViewProject.sql", "fn_goview_project_version", "UX_fn_goview_project_version_ProjectId_VersionNumber"),
        ("197_K3CloudFoundation.sql", "fn_k3cloud_document_sync", "IX_fn_k3cloud_document_sync_StatusKey"),
    ];

    [TestMethod]
    public Task MySql_resumes_after_an_index_was_committed() => VerifyRecoveryAsync(DatabaseProvider.MySql);

    [TestMethod]
    public Task SqlServer_resumes_after_an_index_was_committed() => VerifyRecoveryAsync(DatabaseProvider.SqlServer);

    private static async Task VerifyRecoveryAsync(DatabaseProvider provider)
    {
        var sqlServer = provider == DatabaseProvider.SqlServer;
        var connectionString = sqlServer
            ? await SharedDatabaseFixture.CreateSqlServerDatabaseAsync()
            : await SharedDatabaseFixture.CreateMySqlDatabaseAsync();
        var runner = ReviewFixMigrationRecoverySupport.CreateRunner(provider, connectionString);
        await MigrationRecoverySchema.InitializeAsync(runner, provider, connectionString,
            template => ReviewFixMigrationRecoverySupport.CreateRunner(provider, template));
        await using DbConnection connection = sqlServer
            ? new SqlConnection(connectionString)
            : ReviewFixMigrationRecoverySupport.MySqlConnection(connectionString);
        foreach (var (script, table, index) in Cases)
        {
            await connection.ExecuteAsync(sqlServer
                ? $"DROP INDEX {index} ON dbo.{table}"
                : $"ALTER TABLE {table} DROP INDEX {index}");
            await ReviewFixMigrationRecoverySupport.DeleteScriptAsync(connection, script, sqlServer);
        }

        Assert.AreEqual(Cases.Length, (await runner.MigrateAsync()).ExecutedScriptCount);
        foreach (var (_, table, index) in Cases)
        {
            Assert.AreEqual(1, await ReviewFixMigrationRecoverySupport.IndexExistsAsync(connection, table, index, sqlServer), index);
        }
        Assert.AreEqual(0, (await runner.MigrateAsync()).ExecutedScriptCount);

        if (!sqlServer)
        {
            // 同名索引列或排序不一致时，迁移必须失败且不能记账。
            var (script, table, index) = Cases[2];
            await connection.ExecuteAsync($"ALTER TABLE {table} DROP INDEX {index}, ADD INDEX {index} (DefinitionId)");
            await ReviewFixMigrationRecoverySupport.DeleteScriptAsync(connection, script, sqlServer);
            var error = await Assert.ThrowsExactlyAsync<InvalidOperationException>(() => runner.MigrateAsync());
            StringAssert.Contains(error.InnerException?.Message ?? string.Empty, index);
            Assert.AreEqual(0, await connection.ExecuteScalarAsync<int>(
                "SELECT COUNT(*) FROM schemaversions WHERE ScriptName LIKE @Pattern", new { Pattern = "%" + script }));
        }
    }
}
