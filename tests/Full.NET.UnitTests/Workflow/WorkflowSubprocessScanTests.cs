using Full.NET.Abstractions.Results;
using Full.NET.Modules.Workflow.Execution;
using Full.NET.Modules.Workflow.Persistence;

namespace Full.NET.UnitTests.Workflow;

/// <summary>子调用按最后更新时间和调用编号续扫，异常、取消及尾页分别处理。</summary>
[TestClass]
public sealed class WorkflowSubprocessScanTests
{
    [TestMethod]
    public async Task Full_page_continues_after_failures_and_short_page_wraps()
    {
        var cursor = new WorkflowSubprocessScanCursor();
        var rows = new[] { Row(), Row(), Row() };
        var visited = new List<Guid>();
        var error = await Assert.ThrowsExactlyAsync<AggregateException>(() => cursor.ProcessPageAsync(rows, 3, (row, _) =>
        {
            visited.Add(row.Id);
            if (row != rows[1]) throw new IOException();
            return Task.FromResult(true);
        }, default));
        Assert.HasCount(2, error.InnerExceptions);
        CollectionAssert.AreEqual(rows.Select(row => row.Id).ToArray(), visited);
        Assert.AreEqual(rows[^1].Id, cursor.Read().Id);
        Assert.AreEqual(rows[^1].UpdatedAtUtc, cursor.Read().UpdatedAtUtc);
        Assert.AreEqual(1, await cursor.ProcessPageAsync(rows[..2], 3, (row, _) => Task.FromResult(row == rows[1]), default));
        Assert.IsNull(cursor.Read().Id);
        Assert.IsNull(cursor.Read().UpdatedAtUtc);
    }

    [TestMethod]
    [DataRow(true)]
    [DataRow(false)]
    public async Task Interrupted_scan_keeps_previous_position(bool cancel)
    {
        var cursor = new WorkflowSubprocessScanCursor();
        var anchor = Row();
        await cursor.ProcessPageAsync([anchor], 1, (_, _) => Task.FromResult(false), default);
        using var stop = new CancellationTokenSource();
        var attempts = 0;
        Task<int> Scan() => cursor.ProcessPageAsync([Row(), Row()], 2, (_, _) =>
        {
            attempts++;
            if (!cancel) throw new ServiceCapacityExceededException(ServiceCapacityFailureKind.Rejected, TimeSpan.FromSeconds(1));
            stop.Cancel();
            return Task.FromResult(false);
        }, stop.Token);
        if (cancel) await Assert.ThrowsAsync<OperationCanceledException>(Scan);
        else await Assert.ThrowsExactlyAsync<ServiceCapacityExceededException>(Scan);
        Assert.AreEqual(1, attempts);
        Assert.AreEqual(anchor.Id, cursor.Read().Id);
        Assert.AreEqual(anchor.UpdatedAtUtc, cursor.Read().UpdatedAtUtc);
    }

    private static WorkflowSubprocessCallRecord Row() => new(Guid.CreateVersion7(), Guid.CreateVersion7(), "host", "child", "end",
        Guid.CreateVersion7(), Guid.CreateVersion7(), "definition", "form", "{}", "{}", 1, null, null, 1, 4,
        "requested", false, null, 1, DateTimeOffset.UnixEpoch, DateTimeOffset.UnixEpoch, Guid.CreateVersion7());
}
