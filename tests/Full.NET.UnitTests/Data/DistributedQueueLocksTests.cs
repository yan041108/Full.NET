using Full.NET.Data.Abstractions;
using Full.NET.Data.Dapper;
using NSubstitute;

namespace Full.NET.UnitTests.Data;

[TestClass]
public sealed class DistributedQueueLocksTests
{
    private static readonly SqlStatement Candidates =
        new("test.queue.candidates", "SELECT Id, NextAttemptAtUtc, CreatedAtUtc FROM fn_test_queue ORDER BY Id LIMIT @Limit", SqlDataScope.HostOnly);
    private static readonly SqlStatement LockCandidate =
        new("test.queue.lock_candidate", "SELECT Id FROM fn_test_queue WHERE Id=@Id FOR UPDATE NOWAIT", SqlDataScope.HostOnly);
    private static readonly DateTime Created = new(2026, 12, 27, 0, 0, 0, DateTimeKind.Utc);

    [TestMethod]
    public async Task A_full_unavailable_page_does_not_block_the_next_candidate()
    {
        var query = Substitute.For<IQueryExecutor>();
        var firstPage = NewPage(16);
        var eligible = Guid.CreateVersion7();
        query.QueryAsync<DistributedQueuePosition>(Candidates, Arg.Any<object?>(), Arg.Any<CancellationToken>())
            .Returns(Task.FromResult<IReadOnlyList<DistributedQueuePosition>>(firstPage),
                Task.FromResult<IReadOnlyList<DistributedQueuePosition>>([firstPage[0], new(eligible, null, Created)]));
        query.QuerySingleOrDefaultAsync<Guid?>(LockCandidate, Arg.Any<object?>(), Arg.Any<CancellationToken>())
            .Returns(call => Equals(Parameters(call.ArgAt<object>(1))["Id"], eligible) ? eligible : (Guid?)null);

        var claimed = await DistributedQueueLocks.SelectAsync(
            DatabaseProvider.TiDb, query, Candidates, LockCandidate, 1, null, CancellationToken.None);

        CollectionAssert.AreEqual(new[] { eligible }, claimed.Ids.ToArray());
        Assert.IsNull(claimed.NextPosition);
        var pageEnd = firstPage[^1];
        await query.Received(1).QueryAsync<DistributedQueuePosition>(Candidates, Arg.Is<object>(value =>
            Equals(Parameters(value)["Limit"], 16) &&
            Equals(Parameters(value)["AfterId"], pageEnd.Id) &&
            Equals(Parameters(value)["AfterCreatedAtUtc"], pageEnd.CreatedAtUtc)), Arg.Any<CancellationToken>());
        await query.Received(17).QuerySingleOrDefaultAsync<Guid?>(LockCandidate, Arg.Any<object?>(), Arg.Any<CancellationToken>());
    }

    [TestMethod]
    public async Task Repeated_rows_do_not_expand_the_scan_budget_or_retry_the_same_lock()
    {
        var query = Substitute.For<IQueryExecutor>();
        var firstPage = NewPage(16);
        query.QueryAsync<DistributedQueuePosition>(Candidates, Arg.Any<object?>(), Arg.Any<CancellationToken>())
            .Returns(Task.FromResult<IReadOnlyList<DistributedQueuePosition>>(firstPage));
        query.QuerySingleOrDefaultAsync<Guid?>(LockCandidate, Arg.Any<object?>(), Arg.Any<CancellationToken>())
            .Returns((Guid?)null);

        var claimed = await DistributedQueueLocks.SelectAsync(
            DatabaseProvider.OceanBase, query, Candidates, LockCandidate, 1, null, CancellationToken.None);

        Assert.HasCount(0, claimed.Ids);
        Assert.AreEqual(firstPage[^1], claimed.NextPosition);
        await query.Received(4).QueryAsync<DistributedQueuePosition>(Candidates, Arg.Any<object?>(), Arg.Any<CancellationToken>());
        await query.Received(16).QuerySingleOrDefaultAsync<Guid?>(LockCandidate, Arg.Any<object?>(), Arg.Any<CancellationToken>());
    }

    [TestMethod]
    public async Task Exhausted_window_resumes_after_last_candidate_and_short_tail_wraps()
    {
        var query = Substitute.For<IQueryExecutor>();
        var rows = NewPage(65);
        var due = Created.AddMinutes(1);
        rows[63] = rows[63] with { NextAttemptAtUtc = due };
        rows[64] = rows[64] with { NextAttemptAtUtc = due };
        query.QueryAsync<DistributedQueuePosition>(Candidates, Arg.Any<object?>(), Arg.Any<CancellationToken>())
            .Returns(call =>
            {
                var parameters = Parameters(call.ArgAt<object>(1));
                var after = Array.FindIndex(rows, row => Equals(row.Id, parameters["AfterId"]));
                var page = rows.Skip(after + 1).Take((int)parameters["Limit"]!).ToArray();
                return Task.FromResult<IReadOnlyList<DistributedQueuePosition>>(page);
            });
        var available = rows[^1].Id;
        query.QuerySingleOrDefaultAsync<Guid?>(LockCandidate, Arg.Any<object?>(), Arg.Any<CancellationToken>())
            .Returns(call => Equals(Parameters(call.ArgAt<object>(1))["Id"], available) ? available : (Guid?)null);

        var first = await DistributedQueueLocks.SelectAsync(
            DatabaseProvider.TiDb, query, Candidates, LockCandidate, 2, null, CancellationToken.None);
        var second = await DistributedQueueLocks.SelectAsync(
            DatabaseProvider.TiDb, query, Candidates, LockCandidate, 2, first.NextPosition, CancellationToken.None);
        available = rows[0].Id;
        var third = await DistributedQueueLocks.SelectAsync(
            DatabaseProvider.TiDb, query, Candidates, LockCandidate, 1, second.NextPosition, CancellationToken.None);

        Assert.HasCount(0, first.Ids);
        Assert.AreEqual(rows[63], first.NextPosition);
        CollectionAssert.AreEqual(new[] { rows[64].Id }, second.Ids.ToArray());
        Assert.IsNull(second.NextPosition);
        CollectionAssert.AreEqual(new[] { rows[0].Id }, third.Ids.ToArray());
        await query.Received(1).QueryAsync<DistributedQueuePosition>(Candidates, Arg.Is<object>(value =>
            Equals(Parameters(value)["AfterId"], rows[63].Id) &&
            Equals(Parameters(value)["AfterNextAttemptAtUtc"], due)), Arg.Any<CancellationToken>());
    }

    private static DistributedQueuePosition[] NewPage(int count) =>
        Enumerable.Range(0, count).Select(offset => new DistributedQueuePosition(
            Guid.CreateVersion7(), null, Created.AddTicks(offset * 10))).ToArray();

    private static IReadOnlyDictionary<string, object?> Parameters(object? value) =>
        value as IReadOnlyDictionary<string, object?> ?? throw new InvalidOperationException("缺少队列查询参数。");
}
