using System.Text.Json;
using Dapper;
using Full.NET.Data.Abstractions;
using Full.NET.IntegrationTests.Workflow;
using Full.NET.Migrations.DbUp;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using MySqlConnector;

namespace Full.NET.IntegrationTests.Migrations;

public sealed partial class MySqlProtocolEngineBoundaryTests
{
    [TestMethod]
    [DataRow(false, DisplayName = "TiDB Workflow 协作分页、退回事实与相对延时")]
    [DataRow(true, DisplayName = "OceanBase Workflow 协作分页、退回事实与相对延时")]
    public Task Distributed_workflow_dialects(bool oceanBase) =>
        WithWorkflowDatabaseAsync(oceanBase, VerifyWorkflowDialectsAsync);

    private static Task WithWorkflowDatabaseAsync(bool oceanBase,
        Func<MySqlConnectionStringBuilder, bool, FrameworkManifestMigrationOptions, CancellationToken, Task> verify) =>
        WithDatabaseAsync(oceanBase, async (settings, engine, token) =>
        {
            // 使用已发布的 Workflow 基线对象与 UUID 契约，其他模块的部署由迁移套件验收。
            var root = Directory.CreateTempSubdirectory("fullnet-workflow-preset-");
            try
            {
                var manifest = new FrameworkManifestMigrationOptions { ContentRoot = root.FullName };
                string[] scripts =
                [
                    "009_UuidBinaryContract.sql", "102_WorkflowFirstVerticalSlice.sql",
                    "110_WorkflowRecoveryTask.sql", "113_WorkflowMultiApproval.sql",
                    "114_WorkflowCountersign.sql", "115_WorkflowParallelGateway.sql",
                    "127_WorkflowFormSubmissionAttachment.sql", "286_WorkflowDesignerAsset.sql",
                    "288_WorkflowActivityFoundation.sql", "289_WorkflowActionEvidence.sql",
                    "290_WorkflowHumanViews.sql", "298_WorkflowTodoTransfer.sql",
                    "299_WorkflowApprovalGroups.sql", "300_WorkflowHumanTasks.sql",
                    "301_WorkflowVotes.sql", "302_WorkflowClaimPools.sql",
                    "303_WorkflowManualReminders.sql", "304_WorkflowStarterSelections.sql",
                    "310_WorkflowDurableDelay.sql", "311_WorkflowFieldActivityResult.sql",
                    "312_WorkflowConnectorCalls.sql", "313_WorkflowAsyncBarriers.sql",
                    "314_WorkflowWorkingCalendars.sql", "315_WorkflowActivitySla.sql",
                    "317_WorkflowBusinessCommands.sql", "319_WorkflowSubprocesses.sql",
                    "320_WorkflowSubprocessVersionReferences.sql", "321_WorkflowMultiInstanceSets.sql",
                    "322_WorkflowSubprocessTimeouts.sql", "323_WorkflowExecutionEpochs.sql",
                    "325_WorkflowRegionFrames.sql", "326_WorkflowActivationBindings.sql",
                    "327_WorkflowCausality.sql", "328_WorkflowRouteDecisions.sql",
                    "329_WorkflowReturnRounds.sql", "330_WorkflowCollaborationGrants.sql",
                    "333_WorkflowCollaborationRequests.sql", "336_WorkflowCollaborationTargets.sql",
                    "337_WorkflowCollaborationControls.sql", "339_WorkflowCollaborationFiles.sql",
                ];
                var inventory = new
                {
                    migrationInventory = new
                    {
                        selectionStatus = "preset-test",
                        scripts = scripts.Select(name => new { name }),
                    },
                };
                await File.WriteAllTextAsync(Path.Combine(root.FullName, manifest.RelativePath),
                    JsonSerializer.Serialize(inventory), token);
                await verify(settings, engine, manifest, token);
            }
            finally
            {
                root.Delete(true);
            }
        });

    private static async Task VerifyWorkflowDialectsAsync(
        MySqlConnectionStringBuilder settings, bool oceanBase, FrameworkManifestMigrationOptions manifest, CancellationToken token)
    {
        settings.GuidFormat = MySqlGuidFormat.Binary16;
        await using var admin = new MySqlConnection(settings.ConnectionString);
        await admin.OpenAsync(token);
        Task<int> ExecuteAsync(string sql) => admin.ExecuteAsync(new CommandDefinition(sql, cancellationToken: token));
        if (!oceanBase) await ExecuteAsync("SET GLOBAL tidb_enable_check_constraint=ON");
        await ExecuteAsync("CREATE DATABASE fullnet_workflow");
        settings.Database = "fullnet_workflow";
        await admin.ChangeDatabaseAsync(settings.Database, token);
        var provider = oceanBase ? DatabaseProvider.OceanBase : DatabaseProvider.TiDb;
        var runner = new DbUpMigrationRunner(Options.Create(new DatabaseOptions
        {
            Provider = provider,
            ConnectionString = settings.ConnectionString,
            MySqlGuidStorageMode = MySqlGuidStorageMode.Binary16,
            OceanBaseTenant = oceanBase ? "test" : null,
        }), NullLoggerFactory.Instance, Options.Create(new UuidBinaryContractOptions()),
            Options.Create(new PreV1NamingContractOptions()), Options.Create(manifest));
        Assert.AreEqual(1, (await runner.MigrateAsync(token)).ExecutedScriptCount);

        settings.UserID = oceanBase ? "workflow_runtime@test" : "workflow_runtime";
        settings.Password = Guid.NewGuid().ToString("N");
        await ExecuteAsync($"""
            CREATE USER 'workflow_runtime'@'%' IDENTIFIED BY '{settings.Password}';
            GRANT SELECT ON fullnet_workflow.* TO 'workflow_runtime'@'%';
            GRANT UPDATE ON fullnet_workflow.fn_workflow_collaboration_grant TO 'workflow_runtime'@'%';
            GRANT UPDATE ON fullnet_workflow.fn_workflow_delay TO 'workflow_runtime'@'%';
            """);
        // 夹具只准备本场景的工作流表，运行账号无法更改表结构。
        string[] fixtureTables =
        [
            "form_definition", "form_version", "definition", "definition_version", "instance", "execution_epoch",
            "step", "todo", "claim", "claim_candidate", "activity_work", "delay", "recovery_task",
            "collaboration_grant", "collaboration_admission", "collaboration_origin",
        ];
        foreach (var table in fixtureTables)
            await ExecuteAsync($"GRANT INSERT ON fullnet_workflow.fn_workflow_{table} TO 'workflow_runtime'@'%'");
        if (oceanBase) await ExecuteAsync("GRANT SELECT ON oceanbase.DBA_OB_TENANTS TO 'workflow_runtime'@'%'");

        await using var services = IdentityDatabaseServices(settings, oceanBase, manifest.ContentRoot!)
            .BuildServiceProvider();
        await using var scope = services.CreateAsyncScope();
        await new WorkflowProviderDatabaseScenario().VerifyAsync(scope.ServiceProvider, token);
    }
}
