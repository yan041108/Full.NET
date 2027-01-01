using Full.NET.Abstractions.Ids;
using Full.NET.Abstractions.Messaging;
using Full.NET.Abstractions.Results;
using Full.NET.Abstractions.Tenancy;
using Full.NET.Abstractions.Time;
using Full.NET.Data.Abstractions;
using Full.NET.Modules.Workflow.Contracts;
using Full.NET.Modules.Workflow.Domain;
using Full.NET.Modules.Workflow.Execution;
using Full.NET.Modules.Workflow.Persistence;
using Microsoft.Extensions.Options;
using NSubstitute;

namespace Full.NET.UnitTests.Workflow;

/// <summary>验证超时 Worker 的收件人、升级优先和重复扫描 CAS 语义。</summary>
[TestClass]
public sealed class WorkflowTodoTimeoutProcessorTests
{
    /// <summary>首次扫描和尾页回绕都不能把 Guid.Empty 作为 SQL 参数传入持久化层。</summary>
    [TestMethod]
    public async Task Initial_scan_and_tail_wrap_bind_null_cursor_id()
    {
        var fixture = CreateFixture(CreateCandidate(escalateNow: false));

        await fixture.Processor.ProcessDueAsync(TestContext.CancellationToken);
        await fixture.Processor.ProcessDueAsync(TestContext.CancellationToken);

        await fixture.Query.Received(2).QueryAsync<WorkflowTodoTimeoutCandidateRecord>(
            WorkflowTodoTimeoutSql.ScanDueSqlServer,
            Arg.Is<object?>(value => Has(value, "HasAfter", 0) &&
                Has(value, "AfterTodoId", null)),
            TestContext.CancellationToken);
    }

    /// <summary>首轮和尾页回绕都绑定空游标，不能触发未分配 Guid 的数据库门禁。</summary>
    [TestMethod]
    [DataRow(DatabaseProvider.SqlServer)]
    [DataRow(DatabaseProvider.MySql)]
    public async Task Initial_and_reset_scan_do_not_bind_unassigned_identifier(DatabaseProvider provider)
    {
        var query = Substitute.For<IQueryExecutor>();
        var statement = provider == DatabaseProvider.SqlServer
            ? WorkflowTodoTimeoutSql.ScanDueSqlServer : WorkflowTodoTimeoutSql.ScanDueMySql;
        query.QueryAsync<WorkflowTodoTimeoutCandidateRecord>(statement,
                Arg.Any<object?>(), Arg.Any<CancellationToken>())
            .Returns(call =>
            {
                var parameters = (IReadOnlyDictionary<string, object?>)call[1]!;
                Assert.AreEqual(0, parameters["HasAfter"]);
                Assert.IsNull(parameters["AfterTodoId"], "初始游标不能绑定 Guid.Empty。");
                return Array.Empty<WorkflowTodoTimeoutCandidateRecord>();
            });
        var clock = Substitute.For<IClock>();
        clock.UtcNow.Returns(DateTimeOffset.Parse("2026-10-10T03:00:00Z"));
        var currentTenant = Substitute.For<ICurrentTenantContextWriter>();
        var outbox = Substitute.For<IOutboxWriter>();
        var processor = new WorkflowTodoTimeoutProcessor(query, Substitute.For<ICommandExecutor>(),
            new RecordingTransaction(), clock, Substitute.For<IIdGenerator>(),
            Options.Create(new DatabaseOptions { Provider = provider }),
            Substitute.For<IActiveTenantContextResolver>(), currentTenant,
            new WorkflowNotificationOutboxPublisher(outbox), new WorkflowTodoTimeoutScanCursor());

        Assert.AreEqual(0, await processor.ProcessDueAsync(TestContext.CancellationToken));
        Assert.AreEqual(0, await processor.ProcessDueAsync(TestContext.CancellationToken));
        await query.Received(2).QueryAsync<WorkflowTodoTimeoutCandidateRecord>(statement,
            Arg.Any<object?>(), TestContext.CancellationToken);
        currentTenant.Received(2).SetHost();
        currentTenant.Received(2).Clear();
        await outbox.DidNotReceiveWithAnyArgs().AddAsync<object>(default!, default, default!, default!, default);
    }

    /// <summary>催办应发送给扫描时的当前办理人，改派不会重置策略时钟。</summary>
    [TestMethod]
    public async Task Due_reminder_is_committed_and_published_to_current_assignee()
    {
        var fixture = CreateFixture(CreateCandidate(escalateNow: false));

        var count = await fixture.Processor.ProcessDueAsync(TestContext.CancellationToken);

        Assert.AreEqual(1, count);
        await fixture.Command.Received(1).ExecuteAsync(
            WorkflowTodoTimeoutSql.CommitReminder,
            Arg.Is<object?>(value => Has(value, "ReminderCount", 2)),
            TestContext.CancellationToken);
        await fixture.Outbox.Received(1).AddAsync(
            WorkflowNotificationIntegrationEventTypes.TodoReminderRequested, 1,
            Arg.Is<WorkflowTodoReminderRequestedIntegrationEvent>(value =>
                value != null && value.RecipientUserId == fixture.Candidate.AssigneeUserId &&
                value.ReminderSequence == 2),
            Arg.Any<Full.NET.Messaging.Abstractions.IntegrationEventMetadata>(),
            TestContext.CancellationToken);
    }

    /// <summary>同一时刻满足催办和升级时应只提交升级，并发送给固定升级接收人。</summary>
    [TestMethod]
    public async Task Escalation_has_priority_over_reminder()
    {
        var fixture = CreateFixture(CreateCandidate(escalateNow: true));

        await fixture.Processor.ProcessDueAsync(TestContext.CancellationToken);

        await fixture.Command.Received(1).ExecuteAsync(
            WorkflowTodoTimeoutSql.CommitEscalation,
            Arg.Any<object?>(), TestContext.CancellationToken);
        await fixture.Command.DidNotReceive().ExecuteAsync(
            WorkflowTodoTimeoutSql.CommitReminder,
            Arg.Any<object?>(), Arg.Any<CancellationToken>());
        await fixture.Outbox.Received(1).AddAsync(
            WorkflowNotificationIntegrationEventTypes.TodoEscalationRequested, 1,
            Arg.Is<WorkflowTodoEscalationRequestedIntegrationEvent>(value =>
                value != null && value.RecipientUserId == fixture.Candidate.EscalationRecipientUserId),
            Arg.Any<Full.NET.Messaging.Abstractions.IntegrationEventMetadata>(),
            TestContext.CancellationToken);
    }

    /// <summary>CAS 未命中代表重复扫描或并发办理，禁止追加重复事件。</summary>
    [TestMethod]
    public async Task Lost_compare_and_swap_does_not_publish_duplicate_event()
    {
        var fixture = CreateFixture(CreateCandidate(escalateNow: false), commitResult: 0);

        await fixture.Processor.ProcessDueAsync(TestContext.CancellationToken);

        await fixture.Outbox.DidNotReceive().AddAsync(
            Arg.Any<string>(), Arg.Any<int>(), Arg.Any<object>(),
            Arg.Any<Full.NET.Messaging.Abstractions.IntegrationEventMetadata>(),
            Arg.Any<CancellationToken>());
    }

    /// <summary>租户解析失败只影响当前行，后续 Host 按自身上下文发送升级，批次结束仍报告故障。</summary>
    [TestMethod]
    public async Task Failed_tenant_lookup_does_not_block_host_escalation()
    {
        var token = TestContext.CancellationToken;
        var fixture = CreateFixture(CreateCandidate(escalateNow: false));
        var host = CreateCandidate(escalateNow: true) with { TenantId = null, ScopeKey = "host", TenantScopeKey = "host" };
        fixture.Query.QueryAsync<WorkflowTodoTimeoutCandidateRecord>(WorkflowTodoTimeoutSql.ScanDueSqlServer,
            Arg.Any<object?>(), token).Returns([fixture.Candidate, host]);
        var unavailable = new InvalidOperationException("tenant lookup unavailable");
        fixture.Resolver.ResolveActiveByIdAsync(fixture.Candidate.TenantId!.Value, token)
            .Returns(Task.FromException<TenantContext?>(unavailable));

        var failure = await Assert.ThrowsExactlyAsync<AggregateException>(() => fixture.Processor.ProcessDueAsync(token));

        Assert.AreSame(unavailable, failure.InnerExceptions.Single());
        fixture.Tenant.Received(2).SetHost();
        fixture.Tenant.Received(3).Clear();
        await fixture.Command.DidNotReceive().ExecuteAsync(WorkflowTodoTimeoutSql.CommitReminder, Arg.Any<object?>(), token);
        await fixture.Outbox.Received(1).AddAsync(
            WorkflowNotificationIntegrationEventTypes.TodoEscalationRequested, 1,
            Arg.Is<WorkflowTodoEscalationRequestedIntegrationEvent>(value => value != null && value.TodoId == host.TodoId),
            Arg.Any<Full.NET.Messaging.Abstractions.IntegrationEventMetadata>(), token);
    }

    /// <summary>批次中断保留原扫描位置，恢复后不会越过尚未处理的记录。</summary>
    [TestMethod]
    [DataRow(true)]
    [DataRow(false)]
    public async Task Cancellation_or_capacity_rejection_stops_the_page_without_advancing(bool cancel)
    {
        using var stop = CancellationTokenSource.CreateLinkedTokenSource(TestContext.CancellationToken);
        var token = stop.Token;
        var fixture = CreateFixture(CreateCandidate(escalateNow: false));
        var page = Enumerable.Range(0, 50).Select(_ => fixture.Candidate with { TodoId = Guid.CreateVersion7() }).ToArray();
        fixture.Query.QueryAsync<WorkflowTodoTimeoutCandidateRecord>(WorkflowTodoTimeoutSql.ScanDueSqlServer,
            Arg.Any<object?>(), token).Returns(page);
        var capacity = new ServiceCapacityExceededException(ServiceCapacityFailureKind.Rejected, TimeSpan.FromSeconds(1));
        fixture.Command.ExecuteAsync(WorkflowTodoTimeoutSql.CommitReminder, Arg.Any<object?>(), token)
            .Returns(_ =>
            {
                if (!cancel) return Task.FromException<int>(capacity);
                stop.Cancel();
                return Task.FromCanceled<int>(token);
            });

        if (cancel)
            await Assert.ThrowsAsync<OperationCanceledException>(() => fixture.Processor.ProcessDueAsync(token));
        else
            Assert.AreSame(capacity, await Assert.ThrowsExactlyAsync<ServiceCapacityExceededException>(
                () => fixture.Processor.ProcessDueAsync(token)));

        Assert.IsNull(fixture.Cursor.Read().TodoId);
        fixture.Tenant.Received(2).Clear();
        await fixture.Command.Received(1).ExecuteAsync(WorkflowTodoTimeoutSql.CommitReminder, Arg.Any<object?>(), token);
    }

    /// <summary>满页停用租户不得让游标永远停在首批候选，下一批 Host 信号仍需被处理。</summary>
    [TestMethod]
    public async Task Inactive_tenant_page_advances_cursor_and_does_not_starve_host_candidate()
    {
        var inactiveCandidates = Enumerable.Range(0, 50)
            .Select(_ => CreateCandidate(escalateNow: false))
            .ToArray();
        var hostCandidate = CreateCandidate(escalateNow: false) with
        {
            TenantId = null,
            ScopeKey = "host",
            TenantScopeKey = "host",
        };
        var query = Substitute.For<IQueryExecutor>();
        query.QueryAsync<WorkflowTodoTimeoutCandidateRecord>(
                WorkflowTodoTimeoutSql.ScanDueSqlServer,
                Arg.Any<object?>(), Arg.Any<CancellationToken>())
            .Returns(inactiveCandidates, [hostCandidate]);
        var command = Substitute.For<ICommandExecutor>();
        command.ExecuteAsync(Arg.Any<SqlStatement>(), Arg.Any<object?>(), Arg.Any<CancellationToken>())
            .Returns(1);
        var resolver = Substitute.For<IActiveTenantContextResolver>();
        resolver.ResolveActiveByIdAsync(Arg.Any<Guid>(), Arg.Any<CancellationToken>())
            .Returns((TenantContext?)null);
        var currentTenant = Substitute.For<ICurrentTenantContextWriter>();
        var outbox = Substitute.For<IOutboxWriter>();
        var clock = Substitute.For<IClock>();
        clock.UtcNow.Returns(DateTimeOffset.Parse("2026-09-05T03:00:00Z"));
        var ids = Substitute.For<IIdGenerator>();
        ids.NewId().Returns(Guid.CreateVersion7());
        var processor = new WorkflowTodoTimeoutProcessor(
            query, command, new RecordingTransaction(), clock, ids,
            Options.Create(new DatabaseOptions { Provider = DatabaseProvider.SqlServer }),
            resolver, currentTenant, new WorkflowNotificationOutboxPublisher(outbox),
            new WorkflowTodoTimeoutScanCursor());

        Assert.AreEqual(50, await processor.ProcessDueAsync(TestContext.CancellationToken));
        Assert.AreEqual(1, await processor.ProcessDueAsync(TestContext.CancellationToken));

        await query.Received(1).QueryAsync<WorkflowTodoTimeoutCandidateRecord>(
            WorkflowTodoTimeoutSql.ScanDueSqlServer,
            Arg.Is<object?>(value => Has(value, "HasAfter", 1) &&
                HasNonNull(value, "AfterSignalAtUtc") &&
                Has(value, "AfterTodoId", inactiveCandidates[inactiveCandidates.Length - 1].TodoId)),
            TestContext.CancellationToken);
        await outbox.Received(1).AddAsync(
            WorkflowNotificationIntegrationEventTypes.TodoReminderRequested, 1,
            Arg.Is<WorkflowTodoReminderRequestedIntegrationEvent>(value =>
                value != null && value.TodoId == hostCandidate.TodoId),
            Arg.Any<Full.NET.Messaging.Abstractions.IntegrationEventMetadata>(),
            TestContext.CancellationToken);
    }

    /// <summary>扫描和 CAS SQL 必须同时锁定活动状态、租户锚点与预期调度版本。</summary>
    [TestMethod]
    public void Timeout_sql_closes_pause_terminal_tenant_and_concurrency_boundaries()
    {
        StringAssert.Contains(WorkflowTodoTimeoutSql.ScanDueSqlServer.Text,
            "instance.StatusKey = 'active'");
        StringAssert.Contains(WorkflowTodoTimeoutSql.ScanDueMySql.Text,
            "instance.StatusKey = 'active'");
        foreach (var statement in new[]
                 {
                     WorkflowTodoTimeoutSql.CommitReminder,
                     WorkflowTodoTimeoutSql.CommitEscalation,
                 })
        {
            StringAssert.Contains(statement.Text, "instance.TenantScopeKey = @TenantScopeKey");
            StringAssert.Contains(statement.Text, "Revision = @Revision");
            StringAssert.Contains(statement.Text,
                "NextTimeoutSignalAtUtc = @ExpectedSignalAtUtc");
            StringAssert.Contains(statement.Text, "instance.StatusKey = 'active'");
        }
    }

    private static TimeoutFixture CreateFixture(
        WorkflowTodoTimeoutCandidateRecord candidate,
        int commitResult = 1)
    {
        var query = Substitute.For<IQueryExecutor>();
        query.QueryAsync<WorkflowTodoTimeoutCandidateRecord>(
                WorkflowTodoTimeoutSql.ScanDueSqlServer, Arg.Any<object?>(), Arg.Any<CancellationToken>())
            .Returns([candidate]);
        var command = Substitute.For<ICommandExecutor>();
        command.ExecuteAsync(Arg.Any<SqlStatement>(), Arg.Any<object?>(), Arg.Any<CancellationToken>())
            .Returns(commitResult);
        var clock = Substitute.For<IClock>();
        clock.UtcNow.Returns(DateTimeOffset.Parse("2026-09-05T03:00:00Z"));
        var ids = Substitute.For<IIdGenerator>();
        ids.NewId().Returns(Guid.CreateVersion7());
        var resolver = Substitute.For<IActiveTenantContextResolver>();
        resolver.ResolveActiveByIdAsync(candidate.TenantId!.Value, Arg.Any<CancellationToken>())
            .Returns(new TenantContext(candidate.TenantId.Value, "tenant-a", "Tenant A"));
        var currentTenant = Substitute.For<ICurrentTenantContextWriter>();
        var outbox = Substitute.For<IOutboxWriter>();
        var cursor = new WorkflowTodoTimeoutScanCursor();
        var processor = new WorkflowTodoTimeoutProcessor(
            query, command, new RecordingTransaction(), clock, ids,
            Options.Create(new DatabaseOptions { Provider = DatabaseProvider.SqlServer }),
            resolver, currentTenant, new WorkflowNotificationOutboxPublisher(outbox), cursor);
        return new(processor, query, command, outbox, candidate, resolver, currentTenant, cursor);
    }

    private static WorkflowTodoTimeoutCandidateRecord CreateCandidate(bool escalateNow)
    {
        var now = DateTimeOffset.Parse("2026-09-05T03:00:00Z");
        return new(Guid.CreateVersion7(), "tenant", $"tenant:{Guid.CreateVersion7():N}",
            Guid.CreateVersion7(), Guid.CreateVersion7(), Guid.CreateVersion7(), Guid.CreateVersion7(),
            "contract", "C-004", 3, now.AddMinutes(-1),
            escalateNow ? now : now.AddHours(1), 15, 3, 1, Guid.CreateVersion7(), null,
            now.AddMinutes(-1));
    }

    private static bool Has(object? value, string name, object? expected) =>
        value is IReadOnlyDictionary<string, object?> values &&
        values.TryGetValue(name, out var actual) && Equals(actual, expected);

    /// <summary>判断参数字典包含指定的非空值。</summary>
    /// <param name="value">待检查的 SQL 参数对象。</param>
    /// <param name="name">参数名。</param>
    /// <returns>参数存在且非空时返回真。</returns>
    private static bool HasNonNull(object? value, string name) =>
        value is IReadOnlyDictionary<string, object?> values &&
        values.TryGetValue(name, out var actual) && actual is not null;

    private sealed record TimeoutFixture(
        WorkflowTodoTimeoutProcessor Processor,
        IQueryExecutor Query,
        ICommandExecutor Command,
        IOutboxWriter Outbox,
        WorkflowTodoTimeoutCandidateRecord Candidate,
        IActiveTenantContextResolver Resolver,
        ICurrentTenantContextWriter Tenant,
        WorkflowTodoTimeoutScanCursor Cursor);

    private sealed class RecordingTransaction : ICommandTransaction
    {
        public async Task<T> ExecuteAsync<T>(Func<CancellationToken, Task<T>> action,
            CancellationToken cancellationToken) => await action(cancellationToken);
    }

    /// <summary>获取 MSTest 当前测试上下文。</summary>
    public TestContext TestContext { get; set; } = null!;
}
