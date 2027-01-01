using Full.NET.Abstractions.Ids;
using Full.NET.Abstractions.Messaging;
using Full.NET.Abstractions.Results;
using Full.NET.Abstractions.Tenancy;
using Full.NET.Abstractions.Time;
using Full.NET.Data.Abstractions;
using Full.NET.Modules.Workflow.Domain;
using Full.NET.Modules.Workflow.Execution;
using Full.NET.Modules.Workflow.Persistence;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using NSubstitute;

namespace Full.NET.UnitTests.Workflow;

/// <summary>一整页停用租户不能让后续截止永远被挡住。</summary>
[TestClass]
public sealed class WorkflowSlaScanTests
{
    /// <summary>失败和暂时不可执行的记录不计入成功数，也不能阻塞同页其他截止信号。</summary>
    [TestMethod]
    public async Task Individual_failure_keeps_processing_and_uses_last_scanned_key()
    {
        var scan = new WorkflowDeadlineScan<WorkflowDueVoteRecord>(NullLogger<WorkflowDeadlineScan<WorkflowDueVoteRecord>>.Instance);
        var now = DateTimeOffset.UtcNow;
        var rows = Enumerable.Range(0, 3).Select(_ => new WorkflowDueVoteRecord(
            Guid.CreateVersion7(), Guid.CreateVersion7(), "host", now)).ToArray();
        var attempted = new List<Guid>();
        var count = await scan.ProcessAsync(rows, 3, (row, _) =>
        {
            attempted.Add(row.Id);
            if (row == rows[0]) throw new IOException("deadline unavailable");
            return Task.FromResult(row == rows[1]);
        }, default);
        Assert.AreEqual(1, count);
        CollectionAssert.AreEqual(rows.Select(row => row.Id).ToArray(), attempted);
        var next = scan.Parameters(now.AddMinutes(1), 3, "BatchSize");
        Assert.AreEqual(rows[^1].Id, next["AfterId"]);
        Assert.AreEqual(now, next["AfterDueAtUtc"]);
        Assert.AreEqual(3, next["BatchSize"]);
        Assert.AreEqual(0, await scan.ProcessAsync([], 3, (_, _) => throw new InvalidOperationException(), default));
        Assert.AreEqual(0, scan.Parameters(now, 3)["HasAfter"]);
    }

    /// <summary>宿主停机和数据库拒绝准入均应直接退出，不能把未处理的整页标记为已扫描。</summary>
    [TestMethod]
    [DataRow(true)]
    [DataRow(false)]
    public async Task Interrupted_page_keeps_prior_cursor(bool cancel)
    {
        var scan = new WorkflowDeadlineScan<WorkflowDueVoteRecord>(NullLogger<WorkflowDeadlineScan<WorkflowDueVoteRecord>>.Instance);
        var first = new WorkflowDueVoteRecord(Guid.CreateVersion7(), Guid.CreateVersion7(), "host", DateTimeOffset.UtcNow);
        var second = first with { Id = Guid.CreateVersion7() };
        await scan.ProcessAsync([first], 1, (_, _) => Task.FromResult(false), default);
        using var stop = new CancellationTokenSource();
        Task<int> Run() => scan.ProcessAsync([second], 1, (_, _) =>
        {
            if (!cancel) throw new ServiceCapacityExceededException(ServiceCapacityFailureKind.Rejected, TimeSpan.FromSeconds(1));
            stop.Cancel();
            return Task.FromResult(false);
        }, stop.Token);
        if (cancel) await Assert.ThrowsAsync<OperationCanceledException>(Run);
        else await Assert.ThrowsExactlyAsync<ServiceCapacityExceededException>(Run);
        Assert.AreEqual(first.Id, scan.Parameters(DateTimeOffset.UtcNow, 1)["AfterId"]);
    }

    [TestMethod]
    public async Task Inactive_tenant_page_advances_scan_cursor_without_dispatching()
    {
        var now = DateTimeOffset.UtcNow; var tenantId = Guid.CreateVersion7(); var instanceId = Guid.CreateVersion7();
        var rows = Enumerable.Range(0, 10).Select(index => new WorkflowSlaRecord(Guid.CreateVersion7(), instanceId, $"tenant:{tenantId:N}",
            "suspend", "elapsed", now.AddMinutes(-20 + index), null, null, "waiting", 1, now.AddHours(-1), null,
            "review", "human.approval", 1, null, null, "active")).ToArray();
        var query = Substitute.For<IQueryExecutor>(); var commands = Substitute.For<ICommandExecutor>();
        query.QueryAsync<WorkflowSlaRecord>(Arg.Any<SqlStatement>(), Arg.Any<object?>(), Arg.Any<CancellationToken>())
            .Returns(Task.FromResult<IReadOnlyList<WorkflowSlaRecord>>(rows), Task.FromResult<IReadOnlyList<WorkflowSlaRecord>>([]));
        query.QuerySingleOrDefaultAsync<WorkflowInstanceRecord>(WorkflowSql.FindInstanceById, Arg.Any<object?>(), Arg.Any<CancellationToken>())
            .Returns(new WorkflowInstanceRecord(instanceId, tenantId, "tenant", $"tenant:{tenantId:N}", Guid.CreateVersion7(), Guid.CreateVersion7(),
                "sla.test", "one", null, "active", 1, Guid.CreateVersion7(), now.AddHours(-1), null, null, null, null, null, null));
        var clock = Substitute.For<IClock>(); clock.UtcNow.Returns(now);
        var ids = Substitute.For<IIdGenerator>(); var tenants = Substitute.For<IActiveTenantContextResolver>();
        tenants.ResolveActiveByIdAsync(tenantId, Arg.Any<CancellationToken>()).Returns((TenantContext?)null);
        var outputs = new WorkflowAutomaticOutputCoordinator(query, commands, clock, new WorkflowBranchStateCoordinator(query, commands),
            WorkflowTodoManagementTestDependencies.CreateAttachmentCoordinator());
        var processor = new WorkflowSlaProcessor(query, commands, Substitute.For<ICommandTransaction>(), clock, ids,
            Options.Create(new DatabaseOptions { Provider = DatabaseProvider.SqlServer }), Options.Create(new WorkflowRecoveryWorkerOptions { BatchSize = 10 }),
            new WorkflowActivityScheduler(commands, ids), outputs, new WorkflowNotificationOutboxPublisher(Substitute.For<IOutboxWriter>()),
            tenants, Substitute.For<ICurrentTenantContextWriter>(), new WorkflowDeadlineScan<WorkflowSlaRecord>(NullLogger<WorkflowDeadlineScan<WorkflowSlaRecord>>.Instance),
            WorkflowTodoManagementTestDependencies.CreateResultCallbacks(query, commands, ids));
        Assert.AreEqual(0, await processor.ProcessPendingAsync(default)); Assert.AreEqual(0, await processor.ProcessPendingAsync(default));
        Assert.AreEqual(0, await processor.ProcessPendingAsync(default));
        var scans = query.ReceivedCalls().Where(call => call.GetMethodInfo().Name == nameof(IQueryExecutor.QueryAsync)).ToArray();
        var second = (IReadOnlyDictionary<string, object?>)scans[1].GetArguments()[1]!;
        Assert.IsTrue(second.TryGetValue("HasAfter", out var hasAfter) && Equals(hasAfter, 1), "停用页必须推进游标，不能每轮重读首批。");
        Assert.AreEqual(rows[^1].Id, second["AfterId"]); Assert.AreEqual(rows[^1].DueAtUtc, second["AfterDueAtUtc"]);
        var first = (IReadOnlyDictionary<string, object?>)scans[0].GetArguments()[1]!;
        var wrapped = (IReadOnlyDictionary<string, object?>)scans[2].GetArguments()[1]!;
        Assert.AreEqual(0, first["HasAfter"]); Assert.IsNull(first["AfterId"]);
        Assert.AreEqual(0, wrapped["HasAfter"]); Assert.IsNull(wrapped["AfterId"]);
        Assert.AreEqual(0, commands.ReceivedCalls().Count());
    }
}
