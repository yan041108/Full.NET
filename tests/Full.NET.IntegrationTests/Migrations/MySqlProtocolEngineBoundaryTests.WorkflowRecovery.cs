using Dapper;
using Full.NET.Data.Abstractions;
using Full.NET.IntegrationTests.Api;
using Full.NET.Migrations.DbUp;
using Full.NET.Modules.Workflow.Execution;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using MySqlConnector;

namespace Full.NET.IntegrationTests.Migrations;

public sealed partial class MySqlProtocolEngineBoundaryTests
{
    [TestMethod]
    [DataRow(false, DisplayName = "TiDB Workflow 后台发现、跨轮领取与恢复提交")]
    [DataRow(true, DisplayName = "OceanBase Workflow 后台发现、跨轮领取与恢复提交")]
    public Task Distributed_workflow_hosted_recovery(bool oceanBase) =>
        WithWorkflowDatabaseAsync(oceanBase, VerifyHostedWorkflowRecoveryAsync);

    private static async Task VerifyHostedWorkflowRecoveryAsync(
        MySqlConnectionStringBuilder settings, bool oceanBase, FrameworkManifestMigrationOptions manifest, CancellationToken token)
    {
        settings.GuidFormat = MySqlGuidFormat.Binary16;
        await using var admin = new MySqlConnection(settings.ConnectionString);
        await admin.OpenAsync(token);
        Task<int> ExecuteAsync(string sql, object? parameters = null) =>
            admin.ExecuteAsync(new CommandDefinition(sql, parameters, cancellationToken: token));

        if (!oceanBase) await ExecuteAsync("SET GLOBAL tidb_enable_check_constraint = ON");
        await ExecuteAsync("CREATE DATABASE fullnet_recovery");
        settings.Database = "fullnet_recovery";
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

        var actor = Guid.CreateVersion7();
        var form = Guid.CreateVersion7();
        var formVersion = Guid.CreateVersion7();
        var definition = Guid.CreateVersion7();
        var definitionVersion = Guid.CreateVersion7();
        var created = DateTime.UtcNow.AddHours(-1);
        await ExecuteAsync("""
            INSERT INTO fn_workflow_form_definition
                (Id,ScopeKey,TenantScopeKey,FormKey,DraftSchemaJson,DraftRevision,CreatedById,CreatedAtUtc)
                VALUES (@Form,'host','host','recovery-form','{}',1,@Actor,@Created);
            INSERT INTO fn_workflow_form_version
                (Id,FormDefinitionId,VersionNumber,SchemaVersion,AdapterVersion,ComponentCatalogVersion,
                 FormSchemaJson,WebRenderSchemaJson,ContentHash,PublishedById,PublishedAtUtc)
                VALUES (@FormVersion,@Form,1,1,1,1,'{}','{}',REPEAT('0',64),@Actor,@Created);
            INSERT INTO fn_workflow_definition
                (Id,ScopeKey,TenantScopeKey,DefinitionKey,CreatedById,CreatedAtUtc)
                VALUES (@Definition,'host','host','worker-recovery',@Actor,@Created);
            INSERT INTO fn_workflow_definition_version
                (Id,DefinitionId,FormVersionId,VersionNumber,SchemaVersion,CanonicalJson,ContentHash,PublishedById,PublishedAtUtc)
                VALUES (@DefinitionVersion,@Definition,@FormVersion,1,1,'{}',REPEAT('1',64),@Actor,@Created);
            """, new { Actor = actor, Form = form, FormVersion = formVersion, Definition = definition,
                DefinitionVersion = definitionVersion, Created = created });

        Task<int> AddInstanceAsync(Guid id, string status, DateTime? leaseExpiry) => ExecuteAsync("""
            INSERT INTO fn_workflow_instance
                (Id,ScopeKey,TenantScopeKey,DefinitionVersionId,BusinessType,BusinessId,StatusKey,Revision,
                 StartedById,StartedAtUtc,LeaseOwnerKey,LeaseExpiresAtUtc)
            VALUES (@Id,'host','host',@Version,'test.recovery',@BusinessId,@Status,1,@Actor,@Created,@Owner,@LeaseExpiry)
            """, new { Id = id, Version = definitionVersion, BusinessId = id.ToString("N"), Status = status,
                Actor = actor, Created = created, Owner = leaseExpiry.HasValue ? "interrupted-worker" : null, LeaseExpiry = leaseExpiry });

        var taskIds = Enumerable.Range(0, 65).Select(_ => Guid.CreateVersion7()).ToArray();
        for (var index = 0; index < taskIds.Length; index++)
        {
            var instance = Guid.CreateVersion7();
            Assert.AreEqual(1, await AddInstanceAsync(instance, "completed", null));
            Assert.AreEqual(1, await ExecuteAsync("""
                INSERT INTO fn_workflow_recovery_task
                    (Id,ScopeKey,TenantScopeKey,InstanceId,KindKey,StatusKey,AttemptCount,Revision,LeaseGeneration,
                     NextAttemptAtUtc,CreatedAtUtc,UpdatedAtUtc)
                VALUES (@Id,'host','host',@Instance,'expired_lease','pending',0,1,0,@NextAttemptAtUtc,@Created,@Created)
                """, new
                {
                    Id = taskIds[index], Instance = instance, NextAttemptAtUtc = index < 32 ? (DateTime?)null : created,
                    Created = created.AddTicks(index * 10),
                }));
        }

        // 只允许本场景使用的写入，迁移与种子数据仍由单独身份完成。
        settings.UserID = oceanBase ? "recovery_worker@test" : "recovery_worker";
        settings.Password = Guid.NewGuid().ToString("N");
        await ExecuteAsync($"CREATE USER 'recovery_worker'@'%' IDENTIFIED BY '{settings.Password}'");
        await ExecuteAsync("GRANT SELECT ON fullnet_recovery.* TO 'recovery_worker'@'%'");
        await ExecuteAsync("GRANT INSERT, UPDATE ON fullnet_recovery.fn_workflow_recovery_task TO 'recovery_worker'@'%'");
        await ExecuteAsync("GRANT UPDATE ON fullnet_recovery.fn_workflow_instance TO 'recovery_worker'@'%'");
        await ExecuteAsync("GRANT INSERT ON fullnet_recovery.fn_workflow_execution_log TO 'recovery_worker'@'%'");
        await ExecuteAsync("GRANT INSERT ON fullnet_recovery.fn_workflow_domain_audit TO 'recovery_worker'@'%'");
        if (oceanBase) await ExecuteAsync("GRANT SELECT ON oceanbase.DBA_OB_TENANTS TO 'recovery_worker'@'%'");
        await using (var runtimeAccount = new MySqlConnection(settings.ConnectionString))
        {
            await runtimeAccount.OpenAsync(token);
            var denied = await Assert.ThrowsExactlyAsync<MySqlException>(() => runtimeAccount.ExecuteAsync(
                new CommandDefinition("ALTER TABLE fn_workflow_recovery_task ADD COLUMN ForbiddenProbe INT NULL",
                    cancellationToken: token)));
            Assert.IsTrue(denied.Number is 1044 or 1142 or 8121, $"意外的 DDL 失败编号 {denied.Number}。");
        }

        using var worker = await IntegrationWorkerHostFactory.BuildAsync(provider, settings.ConnectionString,
            new Dictionary<string, string?>
            {
                ["Database:OceanBaseTenant"] = oceanBase ? "test" : null,
                ["FullNet:FrameworkManifest:ContentRoot"] = manifest.ContentRoot,
                ["Workflow:RecoveryWorker:BatchSize"] = "1",
                ["Workflow:RecoveryWorker:PollMilliseconds"] = "100",
                ["Workflow:RecoveryWorker:ScanIntervalSeconds"] = "1",
                ["Workflow:RecoveryWorker:MaxAttempts"] = "1",
            },
            "Full.NET.IntegrationTests.DistributedWorkflowRecovery", nameof(WorkflowRecoveryHostedProcessor),
            migrationValidation: true);
        var hosted = worker.Services.GetServices<IHostedService>().OfType<WorkflowRecoveryHostedProcessor>().Single();
        var lockedIds = taskIds[..64];
        await using (var locks = await admin.BeginTransactionAsync(System.Data.IsolationLevel.ReadCommitted, token))
        {
            foreach (var id in lockedIds)
            {
                Assert.AreEqual(id, await admin.QuerySingleAsync<Guid>(new CommandDefinition(
                    "SELECT Id FROM fn_workflow_recovery_task WHERE Id=@Id FOR UPDATE",
                    new { Id = id }, locks, cancellationToken: token)));
            }

            Assert.AreEqual(0, await hosted.ProcessOnceAsync(token));
            Assert.AreEqual(1, await hosted.ProcessOnceAsync(token));
            Assert.AreEqual("succeeded", await admin.QuerySingleAsync<string>(new CommandDefinition(
                "SELECT StatusKey FROM fn_workflow_recovery_task WHERE Id=@Id AND LeaseGeneration=2 AND AttemptCount=1",
                new { Id = taskIds[^1] }, locks, cancellationToken: token)));
            await locks.RollbackAsync(token);
        }

        Assert.AreEqual(1, await hosted.ProcessOnceAsync(token));
        Assert.AreEqual("succeeded", await admin.QuerySingleAsync<string>(new CommandDefinition(
            "SELECT StatusKey FROM fn_workflow_recovery_task WHERE Id=@Id AND LeaseGeneration=2 AND AttemptCount=1",
            new { Id = taskIds[0] }, cancellationToken: token)));
        Assert.AreEqual(2L, await admin.QuerySingleAsync<long>(new CommandDefinition("""
            SELECT COUNT(*) FROM fn_workflow_domain_audit
            WHERE ResourceId IN @Ids AND OutcomeKey='succeeded'
            """, new { Ids = new[] { taskIds[0], taskIds[^1] } }, cancellationToken: token)));

        // 推迟其余夹具任务，让真实后台循环从扫描发现一条此前没有恢复记录的异常实例。
        await ExecuteAsync("""
            UPDATE fn_workflow_recovery_task SET NextAttemptAtUtc=TIMESTAMPADD(HOUR,1,UTC_TIMESTAMP(6))
            WHERE Id IN @Ids AND StatusKey='pending'
            """, new { Ids = lockedIds });
        var activeId = Guid.CreateVersion7();
        Assert.AreEqual(1, await AddInstanceAsync(activeId, "active", created));
        await worker.StartAsync(token);
        using var deadline = CancellationTokenSource.CreateLinkedTokenSource(token);
        deadline.CancelAfter(TimeSpan.FromSeconds(25));
        try
        {
            using var timer = new PeriodicTimer(TimeSpan.FromMilliseconds(100));
            while (await timer.WaitForNextTickAsync(deadline.Token))
            {
                if (await admin.QuerySingleAsync<long>(new CommandDefinition("""
                    SELECT COUNT(*) FROM fn_workflow_instance AS instance
                    JOIN fn_workflow_recovery_task AS task ON task.InstanceId=instance.Id
                    JOIN fn_workflow_domain_audit AS audit ON audit.ResourceId=task.Id
                    WHERE instance.Id=@Id AND instance.StatusKey='suspended'
                        AND task.StatusKey='dead_lettered' AND task.AttemptCount=1 AND audit.OutcomeKey='dead_lettered'
                    """, new { Id = activeId }, cancellationToken: deadline.Token)) == 1)
                    return;
            }
        }
        catch (OperationCanceledException) when (deadline.IsCancellationRequested && !token.IsCancellationRequested)
        {
            Assert.Fail("Workflow 后台循环未在验证时限内提交实例暂停、任务死信与审计。");
        }
        finally
        {
            await worker.StopAsync(CancellationToken.None);
        }
    }
}
