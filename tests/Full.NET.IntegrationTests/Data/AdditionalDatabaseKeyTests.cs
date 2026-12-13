using System.Data.Common;
using Dapper;
using Full.NET.Data.Abstractions;
using Full.NET.Data.Providers;
using Full.NET.IntegrationTests.Api;
using Full.NET.IntegrationTests.Workflow;

namespace Full.NET.IntegrationTests.Data;

/// <summary>在完整迁移的隔离库核对条件唯一键。先验证空键可重复，再只改变待测键并检查冲突类型。</summary>
[TestClass]
[DoNotParallelize]
public sealed class AdditionalDatabaseKeyTests
{
    [TestMethod]
    [DataRow(DatabaseProvider.PostgreSql)]
    [DataRow(DatabaseProvider.Oracle)]
    public async Task Sequential_approval_preserves_history_and_active_keys(DatabaseProvider provider)
    {
        using var timeout = new CancellationTokenSource(TimeSpan.FromMinutes(6));
        await using var database = await AdditionalDatabaseFixture.StartAsync(provider, timeout.Token);
        var instance = await WorkflowSequentialApprovalApiTests.VerifyAsync(provider, database.ConnectionString);
        await using var db = RelationalProvider.Create(provider, database.ConnectionString);
        await db.OpenAsync(timeout.Token);
        var now = DateTime.UtcNow;
        var step = await db.QuerySingleAsync<Guid>(
            "SELECT DISTINCT StepId FROM fn_workflow_todo WHERE InstanceId=@Instance", new { Instance = instance });

        // 已完成的同一步骤可以有多条历史待办，但同一办理人只能同时持有一条活动待办。
        var actor = Guid.CreateVersion7();
        Task<int> Todo(Guid id, Guid user, string status) => db.ExecuteAsync("""
            INSERT INTO fn_workflow_todo (Id, InstanceId, StepId, AssigneeUserId, StatusKey, Revision, ArrivedAtUtc)
            VALUES (@Id, @Instance, @Step, @UserId, @Status, 1, @Now)
            """, new { Id = id, Instance = instance, Step = step, UserId = user, Status = status, Now = now });
        Task<int> Slot(Guid user, Guid? todo, int? sequence) => db.ExecuteAsync("""
            INSERT INTO fn_workflow_approval_slot (Id, InstanceId, StepId, TodoId, AssigneeUserId, SequenceNo, CreatedAtUtc)
            VALUES (@Id, @Instance, @Step, @Todo, @UserId, @SequenceNo, @Now)
            """, new { Id = Guid.CreateVersion7(), Instance = instance, Step = step, Todo = todo, UserId = user, SequenceNo = sequence, Now = now });
        for (var i = 0; i < 2; i++)
        {
            var user = Guid.CreateVersion7();
            var todo = Guid.CreateVersion7();
            Assert.AreEqual(1, await Todo(todo, user, "completed"));
            Assert.AreEqual(1, await Slot(user, todo, null));
        }
        Assert.AreEqual(1, await Todo(Guid.CreateVersion7(), actor, "active"));
        await RejectDuplicateAsync(() => Todo(Guid.CreateVersion7(), actor, "active"));
        Assert.AreEqual(1, await Slot(Guid.CreateVersion7(), null, 4));
        await RejectDuplicateAsync(() => Slot(Guid.CreateVersion7(), null, 4));

        // 使用不同原因步骤排除 CauseStepId 本身的唯一约束，单独验证同父区域的轮次。
        async Task<int> EpochAsync(int iteration)
        {
            var cause = Guid.CreateVersion7();
            await db.ExecuteAsync("""
                INSERT INTO fn_workflow_step
                  (Id, InstanceId, NodeKey, NodeTypeKey, StatusKey, Revision, StartedAtUtc, ExecutionEpochId)
                VALUES (@Cause, @Instance, @Node, 'approval', 'completed', 1, @Now, @Instance)
                """, new { Cause = cause, Instance = instance, Node = cause.ToString("N"), Now = now });
            return await db.ExecuteAsync("""
                INSERT INTO fn_workflow_execution_epoch
                  (Id, InstanceId, TenantScopeKey, ParentEpochId, CauseStepId, RegionKey, IterationNumber, Depth, StatusKey, Revision, CreatedAtUtc)
                VALUES (@Id, @Instance, 'host', @Instance, @Cause, 'approval', @Iteration, 1, 'active', 1, @Now)
                """, new { Id = Guid.CreateVersion7(), Instance = instance, Cause = cause, Iteration = iteration, Now = now });
        }
        Assert.AreEqual(1, await EpochAsync(1));
        Assert.AreEqual(1, await EpochAsync(2));
        await RejectDuplicateAsync(() => EpochAsync(1));
    }

    [TestMethod]
    [DataRow(DatabaseProvider.PostgreSql)]
    [DataRow(DatabaseProvider.Oracle)]
    public async Task Payment_creation_lookup_and_optional_keys_are_tenant_scoped(DatabaseProvider provider)
    {
        using var timeout = new CancellationTokenSource(TimeSpan.FromMinutes(6));
        await using var database = await AdditionalDatabaseFixture.StartAsync(provider, timeout.Token);
        await PaymentOrderCreationLookupApiTests.VerifyAsync(provider, database.ConnectionString);
        await using var db = RelationalProvider.Create(provider, database.ConnectionString);
        await db.OpenAsync(timeout.Token);
        var tenant = Guid.CreateVersion7();
        var key = Guid.CreateVersion7();
        Task<int> Order(Guid tenantId, Guid? request)
        {
            var id = Guid.CreateVersion7();
            return db.ExecuteAsync("""
                INSERT INTO fn_payment_order
                  (Id, TenantId, MerchantConfigId, ChannelKey, OutTradeNo, TradeStateKey, AmountMinor, Currency, Subject, CreatedAtUtc, IdempotencyKey)
                VALUES (@Id, @TenantId, @Merchant, 'wechat_native', @Trade, 'created', 100, 'CNY', 'test', @Now, @Request)
                """, new { Id = id, TenantId = tenantId, Merchant = Guid.CreateVersion7(), Trade = id.ToString("N"), Now = DateTime.UtcNow, Request = request });
        }
        Assert.AreEqual(1, await Order(tenant, null));
        Assert.AreEqual(1, await Order(tenant, null));
        Assert.AreEqual(1, await Order(tenant, key));
        Assert.AreEqual(1, await Order(Guid.CreateVersion7(), key));
        await RejectDuplicateAsync(() => Order(tenant, key));
    }

    [TestMethod]
    [DataRow(DatabaseProvider.PostgreSql)]
    [DataRow(DatabaseProvider.Oracle)]
    public async Task Profiles_messages_and_knowledge_rebuilds_ignore_missing_keys(DatabaseProvider provider)
    {
        using var timeout = new CancellationTokenSource(TimeSpan.FromMinutes(6));
        await using var database = await AdditionalDatabaseFixture.StartAsync(provider, timeout.Token);
        await using var factory = new FullNetApiFactory(provider, database.ConnectionString);
        await factory.InitializeAsync(timeout.Token, useSchemaTemplate: false);
        await using var db = RelationalProvider.Create(provider, database.ConnectionString);
        await db.OpenAsync(timeout.Token);

        var first = await factory.CreateHostIdentityAsync("keys-first", []);
        var second = await factory.CreateHostIdentityAsync("keys-second", []);
        foreach (var user in new[] { first.UserId, second.UserId })
            Assert.AreEqual(1, await db.ExecuteAsync("""
                INSERT INTO fn_identity_user_profile (UserId, IdCardType) VALUES (@UserId, 'test')
                """, new { UserId = user }));
        Task<int> CompleteProfile(Guid user) => db.ExecuteAsync("""
            UPDATE fn_identity_user_profile SET IdCardNumber='sample-id' WHERE UserId=@UserId
            """, new { UserId = user });
        Assert.AreEqual(1, await CompleteProfile(first.UserId));
        await RejectDuplicateAsync(() => CompleteProfile(second.UserId));

        Task<int> Message(Guid? tenant, string? key) => db.ExecuteAsync("""
            INSERT INTO fn_mqtt_message
              (Id, TenantId, Topic, PayloadSizeBytes, Qos, Status, CreatedAtUtc, CreatedByUserId, IdempotencyKey)
            VALUES (@Id, @Tenant, 'test/keys', 1, 1, 'pending', @Now, @Actor, @Request)
            """, new { Id = Guid.CreateVersion7(), Tenant = tenant, Now = DateTime.UtcNow, Actor = first.UserId, Request = key });
        Assert.AreEqual(1, await Message(null, null));
        Assert.AreEqual(1, await Message(null, null));
        Assert.AreEqual(1, await Message(null, "request"));
        Assert.AreEqual(1, await Message(Guid.CreateVersion7(), "request"));
        await RejectDuplicateAsync(() => Message(null, "request"));
        await VerifyRebuildAsync(db, first.UserId);
    }

    private static async Task VerifyRebuildAsync(DbConnection db, Guid owner)
    {
        var knowledge = Guid.CreateVersion7();
        var document = Guid.CreateVersion7();
        var version = Guid.CreateVersion7();
        var now = DateTime.UtcNow;
        await db.ExecuteAsync("""
            INSERT INTO fn_ai_knowledge_base (Id, OwnerUserId, Name, IsEnabled, DataClassification, CreatedAtUtc, Version)
            VALUES (@Id, @OwnerId, 'keys', 1, 'internal', @Now, 1)
            """, new { Id = knowledge, OwnerId = owner, Now = now });
        await db.ExecuteAsync("""
            INSERT INTO fn_ai_knowledge_document (Id, KnowledgeBaseId, Title, IsDeleted, CreatedAtUtc, Version)
            VALUES (@Id, @Knowledge, 'keys', 0, @Now, 2)
            """, new { Id = document, Knowledge = knowledge, Now = now });
        await db.ExecuteAsync("""
            INSERT INTO fn_ai_knowledge_version
              (Id, DocumentId, FileId, VersionNumber, OriginalFileName, ContentType, ContentHash, SizeBytes, UploadedByUserId, CreatedAtUtc)
            VALUES (@Id, @Document, @FileId, 1, 'sample.txt', 'text/plain', @Hash, 1, @OwnerId, @Now)
            """, new { Id = version, Document = document, FileId = Guid.CreateVersion7(), Hash = new string('a', 64), OwnerId = owner, Now = now });
        var previous = Guid.CreateVersion7();
        var rebuild = Guid.CreateVersion7();
        Task<int> Queue(Guid id, int revision, int generation) => db.ExecuteAsync("""
            INSERT INTO fn_ai_knowledge_index_task
              (Id, DocumentId, VersionId, DocumentVersion, KnowledgeBaseVersion, ModelConfigId, ModelConfigVersion,
               StateKey, AttemptCount, CreatedAtUtc, UpdatedAtUtc, Generation, RebuildRequestId, RebuildPreviousTaskId)
            VALUES (@Id, @Document, @VersionId, @Revision, 1, @Model, 1, 'queued', 0, @Now, @Now, @Generation, @Request, @Previous)
            """, new
            {
                Id = id, Document = document, VersionId = version, Revision = revision, Model = Guid.CreateVersion7(),
                Now = now, Generation = generation, Request = generation == 0 ? (Guid?)null : rebuild,
                Previous = generation == 0 ? (Guid?)null : previous
            });
        Assert.AreEqual(1, await Queue(Guid.CreateVersion7(), 1, 0));
        Assert.AreEqual(1, await Queue(previous, 2, 0));
        Assert.AreEqual(1, await Queue(Guid.CreateVersion7(), 2, 1));
        // 改变代次确保来源唯一键不冲突，仍应拒绝重复的重建请求。
        await RejectDuplicateAsync(() => Queue(Guid.CreateVersion7(), 2, 2));
    }

    private static async Task RejectDuplicateAsync(Func<Task<int>> write)
    {
        var duplicate = await Assert.ThrowsAsync<DbException>(write);
        Assert.AreEqual(DataCommandFailureKind.UniqueConstraint, RelationalProvider.Classify(duplicate));
    }
}
