using Full.NET.Data.Abstractions;
using Full.NET.Modules.Workflow.Features.ManageMyTodos;

namespace Full.NET.UnitTests.Workflow;

/// <summary>事务外只读查询仅在驱动报告死锁时有界重试。</summary>
[TestClass]
public sealed class WorkflowTodoPreflightReadTests
{
    [TestMethod]
    [DataRow(0)]
    [DataRow(1)]
    [DataRow(2)]
    public async Task Reads_the_current_value_after_transient_deadlocks(int deadlocks)
    {
        var calls = 0;
        var current = await WorkflowTodoPreflightRead.ExecuteAsync(
            () => ++calls <= deadlocks
                ? Task.FromException<int>(new DataCommandException(DataCommandFailureKind.Deadlock, new InvalidOperationException()))
                : Task.FromResult(17),
            CancellationToken.None);

        Assert.AreEqual(17, current);
        Assert.AreEqual(deadlocks + 1, calls);
    }

    [TestMethod]
    [DataRow(DataCommandFailureKind.Deadlock, 3)]
    [DataRow(DataCommandFailureKind.InvalidValue, 1)]
    public async Task Exhausted_or_other_failures_preserve_the_original_exception(DataCommandFailureKind kind, int expectedCalls)
    {
        var calls = 0;
        var failure = new DataCommandException(kind, new InvalidOperationException());
        var exception = await Assert.ThrowsExactlyAsync<DataCommandException>(() => WorkflowTodoPreflightRead.ExecuteAsync(
            () =>
            {
                calls++;
                return Task.FromException<int>(failure);
            },
            CancellationToken.None));

        Assert.AreSame(failure, exception);
        Assert.AreEqual(expectedCalls, calls);
    }

    [TestMethod]
    public async Task Cancellation_interrupts_backoff_before_the_next_read()
    {
        using var cancellation = new CancellationTokenSource();
        var calls = 0;
        await Assert.ThrowsExactlyAsync<TaskCanceledException>(() => WorkflowTodoPreflightRead.ExecuteAsync(
            () =>
            {
                calls++;
                cancellation.Cancel();
                return Task.FromException<int>(new DataCommandException(DataCommandFailureKind.Deadlock, new InvalidOperationException()));
            },
            cancellation.Token));
        Assert.AreEqual(1, calls);
    }
}
