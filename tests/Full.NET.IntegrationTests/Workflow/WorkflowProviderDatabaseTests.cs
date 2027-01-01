using System.Text.Json;
using Full.NET.Abstractions.Ids;
using Full.NET.Abstractions.Messaging;
using Full.NET.Abstractions.Results;
using Full.NET.Abstractions.Tenancy;
using Full.NET.Abstractions.Time;
using Full.NET.Data.Abstractions;
using Full.NET.IntegrationTests.Api;
using Full.NET.IntegrationTests.Data;
using Full.NET.Modules.Identity.Contracts;
using Full.NET.Modules.Workflow.Domain;
using Full.NET.Modules.Workflow.Features;
using Full.NET.Modules.Workflow.Features.ManageInstances;
using Full.NET.Modules.Workflow.Features.ManageMyTodos;
using Full.NET.Modules.Workflow.Features.ManageOperations;
using Full.NET.Modules.Workflow.Features.ManageRecoveryTasks;
using Full.NET.Modules.Workflow.HostDashboard;
using Full.NET.Modules.Workflow.Persistence;
using Full.NET.Modules.Workflow.Serialization;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;

namespace Full.NET.IntegrationTests.Workflow;

[TestClass]
[DoNotParallelize]
public sealed class WorkflowProviderDatabaseTests
{
    [TestMethod]
    [DataRow(DatabaseProvider.SqlServer)]
    [DataRow(DatabaseProvider.MySql)]
    [DataRow(DatabaseProvider.PostgreSql)]
    [DataRow(DatabaseProvider.Oracle)]
    public async Task Workflow_lists_recheck_collaboration_scope_and_preserve_relative_delay(DatabaseProvider provider)
    {
        using var timeout = new CancellationTokenSource(TimeSpan.FromMinutes(7));
        var token = timeout.Token;
        await using var extra = provider is DatabaseProvider.PostgreSql or DatabaseProvider.Oracle
            ? await AdditionalDatabaseFixture.StartAsync(provider, token)
            : null;
        var connection = provider switch
        {
            DatabaseProvider.SqlServer => await SharedDatabaseFixture.CreateSqlServerDatabaseAsync(),
            DatabaseProvider.MySql => await SharedDatabaseFixture.CreateMySqlDatabaseAsync(),
            _ => extra!.ConnectionString,
        };
        await using var factory = new FullNetApiFactory(provider, connection);
        await factory.InitializeAsync(token, useSchemaTemplate: false);
        await using var scope = factory.Services.CreateAsyncScope();
        await new WorkflowProviderDatabaseScenario().VerifyAsync(scope.ServiceProvider, token);
    }
}

/// <summary>在同一份迁移后数据上验证协作可见性、退回事实与相对延时。</summary>
internal sealed class WorkflowProviderDatabaseScenario : IClock
{
    private const string DefinitionKey = "provider-fixture";
    private readonly Guid _sourceTenant = Guid.CreateVersion7();
    private readonly Guid _actor = Guid.CreateVersion7();
    private readonly Guid _definition = Guid.CreateVersion7();
    private readonly Guid _version = Guid.CreateVersion7();
    private readonly Guid _form = Guid.CreateVersion7();
    private readonly Guid _formVersion = Guid.CreateVersion7();
    private readonly Guid _ordinary = Guid.CreateVersion7();
    private readonly Guid _collaboration = Guid.CreateVersion7();
    private readonly Guid _step = Guid.CreateVersion7();
    private readonly Guid _claim = Guid.CreateVersion7();
    private readonly Guid _history = Guid.CreateVersion7();
    private readonly Guid _delay = Guid.CreateVersion7();
    private readonly Guid _todo = Guid.CreateVersion7();
    private readonly Guid _work = Guid.CreateVersion7();
    private readonly Guid _task = Guid.CreateVersion7();
    private readonly Guid _grant = Guid.CreateVersion7();
    private readonly Guid _call = Guid.CreateVersion7();
    public DateTimeOffset UtcNow { get; } = new(2032, 1, 1, 12, 0, 0, TimeSpan.Zero);

    internal async Task VerifyAsync(IServiceProvider services, CancellationToken token)
    {
        var tenant = services.GetRequiredService<ICurrentTenant>();
        var writer = (ICurrentTenantContextWriter)tenant;
        writer.SetHost();
        var query = services.GetRequiredService<IQueryExecutor>();
        var multi = services.GetRequiredService<IMultiResultQueryExecutor>();
        var commands = services.GetRequiredService<ICommandExecutor>();
        var transaction = services.GetRequiredService<ICommandTransaction>();
        var ids = services.GetRequiredService<IIdGenerator>();
        var options = services.GetRequiredService<IOptions<DatabaseOptions>>();
        var directory = new FixtureDirectory(new TenantContext(_sourceTenant, "source", "源租户"));
        var authorization = new WorkflowCollaborationListAuthorization(query, services.GetRequiredService<IDataTransactionState>(),
            tenant, this, directory, options);
        var instances = new WorkflowInstanceQueryService(multi, tenant, options, authorization);
        var todos = new WorkflowTodoQueryService(multi, tenant, options, authorization);
        var operations = new WorkflowOperationsService(query, tenant, this, options, authorization);
        var recovery = new WorkflowRecoveryTaskService(query, commands, transaction, tenant, this, ids, options, authorization);
        var claims = new WorkflowClaimPoolService(query, multi, commands, transaction, tenant, this, ids, null!, null!, null!,
            null!, null!, null!, options, authorization, null!);
        await SeedAsync(commands, token);

        var first = Read(await instances.ListAsync(_actor, 1, 1, "active", DefinitionKey, _version, null, null, token));
        var second = Read(await instances.ListAsync(_actor, 2, 1, "active", DefinitionKey, _version, null, null, token));
        Assert.AreEqual(2L, first.Total);
        Assert.AreEqual(2L, second.Total);
        CollectionAssert.AreEquivalent(new[] { _ordinary, _collaboration },
            new[] { first.Items.Single().Id, second.Items.Single().Id });
        var outsider = Read(await instances.ListAsync(Guid.CreateVersion7(), 1, 1, "active", DefinitionKey, _version, null, null, token));
        Assert.AreEqual(1L, outsider.Total);
        Assert.AreEqual(_ordinary, outsider.Items.Single().Id);
        Assert.AreEqual(_todo, Read(await todos.ListPendingAsync(_actor, 1, 1, DefinitionKey, null, null, null, token)).Items.Single().Id);
        Assert.AreEqual(_history, Read(await todos.ListHistoryAsync(_actor, 1, 1, DefinitionKey, null, "approve", null, null, token)).Items.Single().Id);
        Assert.AreEqual(_claim, Read(await claims.ListAsync(_actor, 1, 1, token)).Items.Single().Id);
        Assert.AreEqual(_task, Read(await recovery.ListAsync(_actor, 1, 1, token)).Items.Single().Id);

        var steps = Read(await operations.StepsAsync(_actor, 1, 1, _version, 0, false, token));
        Assert.AreEqual(3L, steps.Total);
        Assert.AreEqual(_collaboration, steps.Items.Single().InstanceId);
        var work = Read(await operations.BacklogAsync(_actor, 1, 1, _version, token)).Items.Single();
        Assert.AreEqual(_work, work.Id);
        Assert.IsTrue(work.IsReady);
        var metrics = await new HostDashboardWorkflowEntryReader(query, tenant, authorization, options).ReadAsync(_actor, token);
        Assert.AreEqual(new HostDashboardWorkflowEntryMetrics(1L, 2L), metrics);

        var instance = await query.QuerySingleOrDefaultAsync<WorkflowInstanceRecord>(WorkflowSql.FindInstanceById,
            WorkflowSqlParameters.Create(("Id", _collaboration), ("TenantScopeKey", "host")), token);
        Assert.IsNotNull(instance);
        var returnScope = await new WorkflowReturnScopeReader(query, options).ReadAsync(instance, _step, token);
        Assert.IsNotNull(returnScope);
        Assert.HasCount(4, returnScope.Steps);
        Assert.AreEqual(_work, returnScope.Work.Single().Id);
        await VerifyTimerAsync(query, commands, options.Value.Provider, token);
        await VerifyReadVariantsAsync(query, options.Value.Provider, token);

        var parameters = WorkflowSqlParameters.Create(("StatusKey", "active"), ("DefinitionVersionId", _version));
        var proof = Read(await authorization.PrepareAsync("instance", _actor, parameters, token));
        parameters["CollaborationProofs"] = proof;
        var count = SqlStatementSelector.SelectReference(options.Value.Provider, WorkflowSql.CountInstancesFilteredSqlServer,
            WorkflowSql.CountInstancesFilteredMySql, distributedReference: WorkflowSql.CountInstancesFilteredDistributed);
        Assert.AreEqual(2L, await query.QuerySingleOrDefaultAsync<long>(count, parameters, token));
        parameters["CollaborationProofs"] = proof.Replace("\"grantRevision\":2", "\"grantRevision\":1", StringComparison.Ordinal);
        Assert.AreEqual(1L, await query.QuerySingleOrDefaultAsync<long>(count, parameters, token));
        parameters["CollaborationProofs"] = proof;
        directory.Active = false;
        Assert.AreEqual(1L, Read(await instances.ListAsync(_actor, 1, 1, "active", DefinitionKey, _version, null, null, token)).Total);
        directory.Active = true;
        Assert.AreEqual(1, await ExecuteAsync(commands,
            """
            UPDATE fn_workflow_collaboration_grant
            SET StatusKey='revoked', Revision=3, RevokedAtUtc=@Now, RevokedById=@Actor,
                RevokedByScopeKey='host', RevocationReason='fixture'
            WHERE Id=@Id
            """, new { Id = _grant, Now = UtcNow, Actor = _actor }, token));
        Assert.AreEqual(1L, await query.QuerySingleOrDefaultAsync<long>(count, parameters, token));
        Assert.AreEqual(0L, Read(await recovery.ListAsync(_actor, 1, 1, token)).Total);

        writer.SetTenant(new TenantContext(_sourceTenant, "source", "源租户"));
        Assert.AreEqual(0L, Read(await instances.ListAsync(_actor, 1, 1, "active", DefinitionKey, _version, null, null, token)).Total);
    }

    private async Task VerifyReadVariantsAsync(IQueryExecutor query, DatabaseProvider provider, CancellationToken token)
    {
        async Task ExpectEmpty(SqlStatement sqlServer, SqlStatement mySql, object parameters)
        {
            var statement = SqlStatementSelector.SelectReference(provider, sqlServer, mySql, distributedReference: mySql);
            Assert.IsEmpty(await query.QueryAsync<object>(statement, parameters, token), statement.Name);
        }

        // 真库执行未命中引用的查询，查验语句可用且没有返回其他待办的证据。
        await ExpectEmpty(WorkflowSignatureSql.ListSqlServer, WorkflowSignatureSql.ListMySql,
            new { TodoId = _todo, ActorUserId = _actor, TenantScopeKey = "host" });
        await ExpectEmpty(WorkflowFormSubmissionAttachmentSql.ReadViewsSqlServer, WorkflowFormSubmissionAttachmentSql.ReadViewsMySql,
            new { InstanceId = _collaboration, ActorUserId = _actor, TenantScopeKey = "host" });
        await ExpectEmpty(WorkflowFormSubmissionAttachmentSql.ReadTodoViewSqlServer, WorkflowFormSubmissionAttachmentSql.ReadTodoViewMySql,
            new { TodoId = _todo, ActorUserId = _actor, TenantScopeKey = "host" });
        var vote = new { InstanceId = _collaboration, FileId = Guid.CreateVersion7(), ActorUserId = _actor, TenantScopeKey = "host" };
        await ExpectEmpty(WorkflowVoteAttachmentSql.ReadOwnedSqlServer, WorkflowVoteAttachmentSql.ReadOwnedMySql, vote);
        await ExpectEmpty(WorkflowVoteAttachmentSql.ReadOwnedForTodoSqlServer, WorkflowVoteAttachmentSql.ReadOwnedForTodoMySql,
            new { vote.InstanceId, vote.FileId, vote.ActorUserId, vote.TenantScopeKey, TodoId = _todo });
        await ExpectEmpty(WorkflowSql.ListExecutionLogsSqlServer, WorkflowSql.ListExecutionLogsMySql,
            new { InstanceId = _collaboration, TenantScopeKey = "host", Take = 1 });
        await ExpectEmpty(WorkflowSql.ListMyCcSqlServer, WorkflowSql.ListMyCcMySql,
            new { InstanceId = _collaboration, TenantScopeKey = "host", RecipientUserId = _actor, FilterInstance = 1, Take = 1, Offset = 0 });
        await ExpectEmpty(WorkflowSql.FindNextPendingCountersignItem, WorkflowSql.FindNextPendingCountersignItemMySql,
            new { ChainId = Guid.CreateVersion7() });
    }

    private async Task VerifyTimerAsync(IQueryExecutor query, ICommandExecutor commands, DatabaseProvider provider, CancellationToken token)
    {
        var parameters = WorkflowSqlParameters.Create(("InstanceId", _collaboration), ("TenantScopeKey", "host"), ("Now", UtcNow));
        var pause = SqlStatementSelector.SelectReference(provider, WorkflowDelaySql.PauseRelativeSqlServer,
            WorkflowDelaySql.PauseRelativeMySql, distributedReference: WorkflowDelaySql.PauseRelativeMySql);
        var resume = SqlStatementSelector.SelectReference(provider, WorkflowDelaySql.ResumeRelativeSqlServer,
            WorkflowDelaySql.ResumeRelativeMySql, distributedReference: WorkflowDelaySql.ResumeRelativeMySql);
        Assert.AreEqual(1, await commands.ExecuteAsync(pause, parameters, token));
        var timer = await query.QuerySingleOrDefaultAsync<long>(new("test.workflow.timer_remaining",
            "SELECT RemainingMilliseconds FROM fn_workflow_delay WHERE Id=@Id", SqlDataScope.Global), new { Id = _delay }, token);
        Assert.AreEqual(1250L, timer);
        parameters["Now"] = UtcNow.AddSeconds(10);
        Assert.AreEqual(1, await commands.ExecuteAsync(resume, parameters, token));
        Assert.AreEqual(0, await commands.ExecuteAsync(resume, parameters, token));
        var due = await query.QuerySingleOrDefaultAsync<DateTimeOffset>(new("test.workflow.timer_due",
            "SELECT DueAtUtc FROM fn_workflow_delay WHERE Id=@Id", SqlDataScope.Global), new { Id = _delay }, token);
        Assert.AreEqual(UtcNow.AddMilliseconds(11_250), due);
    }

    private async Task SeedAsync(ICommandExecutor commands, CancellationToken token)
    {
        Task<int> Write(string sql, object parameters) => ExecuteAsync(commands, sql, parameters, token);
        var now = UtcNow.AddMinutes(-1);
        var hash = WorkflowCollaborationCallPolicy.Hash("{}");
        await Write("""
            INSERT INTO fn_workflow_form_definition
                (Id,ScopeKey,TenantScopeKey,FormKey,DraftSchemaJson,DraftRevision,CreatedById,CreatedAtUtc)
            VALUES (@Id,'host','host','fixture-form','{}',1,@Actor,@Now)
            """, new { Id = _form, Actor = _actor, Now = now });
        await Write("""
            INSERT INTO fn_workflow_form_version
                (Id,FormDefinitionId,VersionNumber,SchemaVersion,AdapterVersion,ComponentCatalogVersion,FormSchemaJson,WebRenderSchemaJson,ContentHash,PublishedById,PublishedAtUtc)
            VALUES (@Id,@Form,1,1,1,1,'{}','{}',@Hash,@Actor,@Now)
            """, new { Id = _formVersion, Form = _form, Hash = hash, Actor = _actor, Now = now });
        await Write("""
            INSERT INTO fn_workflow_definition (Id,ScopeKey,TenantScopeKey,DefinitionKey,CreatedById,CreatedAtUtc)
            VALUES (@Id,'host','host',@Key,@Actor,@Now)
            """, new { Id = _definition, Key = DefinitionKey, Actor = _actor, Now = now });
        await Write("""
            INSERT INTO fn_workflow_definition_version
                (Id,DefinitionId,FormVersionId,VersionNumber,SchemaVersion,CanonicalJson,ContentHash,PublishedById,PublishedAtUtc)
            VALUES (@Id,@Definition,@FormVersion,1,1,'{}',@Hash,@Actor,@Now)
            """, new { Id = _version, Definition = _definition, FormVersion = _formVersion, Hash = hash, Actor = _actor, Now = now });
        foreach (var instance in new[] { _ordinary, _collaboration })
            await Write("""
                INSERT INTO fn_workflow_instance
                    (Id,ScopeKey,TenantScopeKey,DefinitionVersionId,BusinessType,BusinessId,StatusKey,Revision,StartedById,StartedAtUtc)
                VALUES (@Id,'host','host',@Version,'test.dialect',@BusinessId,'active',1,@Actor,@Now)
                """, new { Id = instance, Version = _version, BusinessId = instance.ToString("N"), Actor = _actor, Now = now });
        await Write("""
            INSERT INTO fn_workflow_execution_epoch
                (Id,InstanceId,TenantScopeKey,RegionKey,IterationNumber,Depth,StatusKey,Revision,CreatedAtUtc)
            VALUES (@Instance,@Instance,'host','root',0,0,'active',1,@Now)
            """, new { Instance = _collaboration, Now = now });
        var completedStep = Guid.CreateVersion7();
        foreach (var (id, key, type, status, sequence) in new[]
                 {
                     (_step, "review", "human.approval", "active", 1),
                     (completedStep, "history", "human.approval", "completed", 2),
                     (_claim, "claim", "human.claim", "active", 3),
                     (_delay, "delay", "timer.delay", "active", 4),
                 })
            await Write("""
                INSERT INTO fn_workflow_step
                    (Id,InstanceId,ExecutionEpochId,NodeKey,NodeTypeKey,StatusKey,AttemptCount,Revision,ExecutionSequence,StartedAtUtc,CompletedAtUtc)
                VALUES (@Id,@Instance,@Instance,@NodeKey,@NodeType,@Status,0,1,@Sequence,@Now,@Completed)
                """, new { Id = id, Instance = _collaboration, NodeKey = key, NodeType = type, Status = status, Sequence = sequence,
                    Now = now, Completed = status == "completed" ? now : (DateTimeOffset?)null });
        foreach (var (id, step, status) in new[] { (_todo, _step, "active"), (_history, completedStep, "completed") })
            await Write("""
                INSERT INTO fn_workflow_todo (Id,InstanceId,StepId,AssigneeUserId,StatusKey,Revision,ArrivedAtUtc,CompletedAtUtc,ResultActionKey)
                VALUES (@Id,@Instance,@Step,@Actor,@Status,1,@Now,@Completed,@Action)
                """, new { Id = id, Instance = _collaboration, Step = step, Actor = _actor, Status = status, Now = now,
                    Completed = status == "completed" ? now : (DateTimeOffset?)null, Action = status == "completed" ? "approve" : null });
        await Write("""
            INSERT INTO fn_workflow_claim
                (Id,InstanceId,StatusKey,Revision,ClaimCycle,AllowRelease,MaxReminderCount,ReminderIntervalMinutes,ReminderCount,CreatedAtUtc)
            VALUES (@Id,@Instance,'available',1,0,1,0,0,0,@Now)
            """, new { Id = _claim, Instance = _collaboration, Now = now });
        await Write("""
            INSERT INTO fn_workflow_claim_candidate (Id,InstanceId,PoolId,UserId,SequenceNo)
            VALUES (@Id,@Instance,@Pool,@Actor,1)
            """, new { Id = Guid.CreateVersion7(), Instance = _collaboration, Pool = _claim, Actor = _actor });
        await Write("""
            INSERT INTO fn_workflow_activity_work
                (Id,InstanceId,ExecutionEpochId,TenantScopeKey,NodeKey,InputJson,InputHash,InputFormRevision,ExecutionSequence,
                 DueAtUtc,StatusKey,LeaseGeneration,AttemptCount)
            VALUES (@Id,@Instance,@Instance,'host','continue','{}',@Hash,1,5,@Now,'pending',0,0)
            """, new { Id = _work, Instance = _collaboration, Hash = hash, Now = now });
        await Write("""
            INSERT INTO fn_workflow_delay
                (Id,InstanceId,TenantScopeKey,NodeKey,ContinuationNodeKey,InputJson,InputHash,InputFormRevision,
                 ModeKey,TimeZoneKey,DueAtUtc,StatusKey,Revision,CreatedAtUtc)
            VALUES (@Id,@Instance,'host','delay','continue','{}',@Hash,1,'relative','UTC',@Due,'waiting',1,@Now)
            """, new { Id = _delay, Instance = _collaboration, Hash = hash, Due = UtcNow.AddMilliseconds(1250), Now = now });
        await Write("""
            INSERT INTO fn_workflow_recovery_task
                (Id,ScopeKey,TenantScopeKey,InstanceId,KindKey,StatusKey,AttemptCount,Revision,LeaseGeneration,CreatedAtUtc,UpdatedAtUtc)
            VALUES (@Id,'host','host',@Instance,'stuck_instance','failed',0,1,0,@Now,@Now)
            """, new { Id = _task, Instance = _collaboration, Now = now });

        var expires = UtcNow.AddHours(1);
        var sourceScope = WorkflowCollaborationGrantPolicy.ScopeKey(_sourceTenant);
        var offer = new WorkflowCollaborationOfferPolicy(1, _definition, _formVersion, DefinitionKey, [], [], 10, expires);
        var acceptance = new WorkflowCollaborationAcceptancePolicy(1, _version, _actor, 4, [_actor],
            new Dictionary<string, string>(), new Dictionary<string, string>(), hash);
        var policy = WorkflowCollaborationGrantPolicy.Hash(_grant, _sourceTenant, null, _actor, _actor, offer, acceptance);
        await Write("""
            INSERT INTO fn_workflow_collaboration_grant
                (Id,SourceTenantId,SourceTenantScopeKey,TargetTenantScopeKey,SourceDefinitionId,SourceFormVersionId,TargetDefinitionVersionId,
                 SourceActorId,TargetActorId,OfferJson,AcceptanceJson,PolicyHash,TargetSummaryJson,TargetSummaryHash,ProposalKey,ProposalHash,
                 Revision,StatusKey,ExpiresAtUtc,CreatedAtUtc,AcceptedAtUtc)
            VALUES (@Id,@Tenant,@SourceScope,'host',@Definition,@FormVersion,@TargetVersion,@Actor,@Actor,
                    @Offer,@Acceptance,@Policy,'{}',@Hash,'fixture',@Hash,2,'active',@Expires,@Now,@Now)
            """, new { Id = _grant, Tenant = _sourceTenant, SourceScope = sourceScope, Definition = _definition, FormVersion = _formVersion,
                TargetVersion = _version, Actor = _actor, Offer = JsonSerializer.Serialize(offer, WorkflowJsonSerializerContext.Default.WorkflowCollaborationOfferPolicy),
                Acceptance = JsonSerializer.Serialize(acceptance, WorkflowJsonSerializerContext.Default.WorkflowCollaborationAcceptancePolicy),
                Policy = policy, Hash = hash, Expires = expires, Now = now });
        var delivery = Guid.CreateVersion7();
        var binding = new WorkflowCollaborationCallBinding(_call, delivery, Guid.CreateVersion7(), _version, _formVersion,
            Guid.CreateVersion7(), sourceScope, "host", _sourceTenant, null, "request", "continue", null, null,
            1, hash, _grant, 2, policy, _version, hash, 4, 1, hash);
        var json = JsonSerializer.Serialize(binding, WorkflowJsonSerializerContext.Default.WorkflowCollaborationCallBinding);
        await Write("""
            INSERT INTO fn_workflow_collaboration_admission
                (Id,SourceTenantScopeKey,TargetTenantScopeKey,DeliveryId,GrantId,BindingJson,BindingHash,
                 ProjectionJson,ProjectionHash,StatusKey,TargetInstanceId,Revision,CreatedAtUtc,UpdatedAtUtc)
            VALUES (@Id,@SourceScope,'host',@Delivery,@Grant,@Binding,@BindingHash,'{}',@Hash,'active',@Instance,1,@Now,@Now)
            """, new { Id = _call, SourceScope = sourceScope, Delivery = delivery, Grant = _grant, Binding = json,
                BindingHash = WorkflowCollaborationCallPolicy.Hash(json), Hash = hash, Instance = _collaboration, Now = now });
        await Write("""
            INSERT INTO fn_workflow_collaboration_origin (Id,CallId,RootInstanceId,TenantScopeKey,Depth)
            VALUES (@Instance,@Call,@Instance,'host',1)
            """, new { Instance = _collaboration, Call = _call });
    }

    private static Task<int> ExecuteAsync(ICommandExecutor commands, string sql, object parameters, CancellationToken token) =>
        commands.ExecuteAsync(new SqlStatement("test.workflow.provider_fixture", sql, SqlDataScope.Global), parameters, token);

    private static T Read<T>(Result<T> result) where T : class
    {
        Assert.IsTrue(result.IsSuccess, result.Error?.Code);
        Assert.IsNotNull(result.Value);
        return result.Value;
    }

    private sealed class FixtureDirectory(TenantContext source) : IActiveTenantContextResolver
    {
        public bool Active { get; set; } = true;

        public Task<TenantContext?> ResolveActiveByIdAsync(Guid tenantId, CancellationToken cancellationToken = default) =>
            Task.FromResult(Active && tenantId == source.Id ? source : null);

        public Task<IReadOnlyDictionary<Guid, TenantContext>> ResolveActiveByIdsAsync(
            IReadOnlyCollection<Guid> tenantIds, CancellationToken cancellationToken = default) =>
            Task.FromResult<IReadOnlyDictionary<Guid, TenantContext>>(Active && tenantIds.Contains(source.Id)
                ? new Dictionary<Guid, TenantContext> { [source.Id] = source }
                : new Dictionary<Guid, TenantContext>());
    }
}
