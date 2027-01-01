using Full.NET.Modules.Notifications.Contracts;
using Full.NET.Modules.Notifications.Features.ManageMyInboxMessages;
using Full.NET.Modules.Notifications.Persistence;
using Full.NET.Abstractions.Tenancy;
using Full.NET.Abstractions.Time;
using Full.NET.Data.Abstractions;
using Full.NET.Data.Dapper;
using Microsoft.Extensions.Options;
using NSubstitute;

namespace Full.NET.UnitTests.Notifications;

/// <summary>单元测试（通知）：My Inbox Query Service。</summary>
[TestClass]
public sealed class MyInboxQueryServiceTests
{
    [TestMethod]
    [DataRow(DatabaseProvider.SqlServer)]
    [DataRow(DatabaseProvider.MySql)]
    [DataRow(DatabaseProvider.PostgreSql)]
    [DataRow(DatabaseProvider.Oracle)]
    public async Task Cursor_keeps_the_exact_time_and_id_and_rejects_a_changed_scope(DatabaseProvider provider)
    {
        var actor = Guid.CreateVersion7();
        var tenant = new CurrentTenantAccessor();
        tenant.SetTenant(new TenantContext(Guid.CreateVersion7(), "a", "甲"));
        var time = DateTimeOffset.UnixEpoch.AddTicks(1234560);
        var one = new InboxMessageRecord { Id = Guid.CreateVersion7(), CreatedAtUtc = time };
        var two = new InboxMessageRecord { Id = Guid.CreateVersion7(), CreatedAtUtc = time };
        var batch = Substitute.For<IMultiResultQueryExecutor>();
        var calls = 0;
        var query = new CursorReader((statement, filter) =>
            {
                SqlScopeGuard.Validate(statement, tenant);
                Assert.AreEqual(2, filter["PageSize"]);
                Assert.IsFalse(filter.ContainsKey("Offset"));
                Assert.IsFalse(filter.ContainsKey("TenantId"));
                Assert.AreEqual(actor, filter["RecipientUserId"]);
                StringAssert.Contains(statement.Text, "ORDER BY CreatedAtUtc DESC, Id ASC");
                if (++calls == 1)
                {
                    Assert.IsFalse(filter.ContainsKey("AfterId"));
                    return [one, two];
                }

                Assert.AreEqual(one.Id, filter["AfterId"]);
                Assert.AreEqual(time.UtcDateTime, filter["BeforeUtc"]);
                StringAssert.Contains(statement.Text, "CreatedAtUtc = @BeforeUtc AND Id > @AfterId");
                return [two];
            });
        var service = new MyInboxQueryService(query, batch, tenant, Substitute.For<IClock>(),
            Options.Create(new DatabaseOptions { Provider = provider }));
        var filter = new InboxMessageListFilter(Status: "unread");
        var first = (await service.ListCursorAsync(actor, 1, null, filter, default)).Value!;
        Assert.IsTrue(first.HasMore);
        Assert.AreEqual(one.Id, first.Items.Single().Id);
        var next = first.NextCursor;
        Assert.IsNotNull(next);
        var last = (await service.ListCursorAsync(actor, 1, next, filter, default)).Value!;
        Assert.AreEqual(two.Id, last.Items.Single().Id);
        Assert.IsFalse(last.HasMore);
        Assert.IsNull(last.NextCursor);
        Assert.IsFalse((await service.ListCursorAsync(actor, 1, next, filter with { Archived = true }, default)).IsSuccess);
        Assert.IsFalse((await service.ListCursorAsync(Guid.CreateVersion7(), 1, next, filter, default)).IsSuccess);
        tenant.Clear();
        tenant.SetTenant(new TenantContext(Guid.CreateVersion7(), "b", "乙"));
        Assert.IsFalse((await service.ListCursorAsync(actor, 1, next, filter, default)).IsSuccess);
        tenant.Clear();
        tenant.SetHost();
        Assert.IsFalse((await service.ListCursorAsync(actor, 1, next, filter, default)).IsSuccess);
        Assert.AreEqual(2, calls);
        Assert.IsEmpty(batch.ReceivedCalls().ToArray());
    }

    // 不让动态代理构造模块内部行类型，同时拒绝查询额外总数或其他行集。
    private sealed class CursorReader(
        Func<SqlStatement, IReadOnlyDictionary<string, object?>, IReadOnlyList<InboxMessageRecord>> read) : IQueryExecutor
    {
        public Task<T?> QuerySingleOrDefaultAsync<T>(SqlStatement statement, object? parameters = null,
            CancellationToken cancellationToken = default) => throw new NotSupportedException();

        public Task<IReadOnlyList<T>> QueryAsync<T>(SqlStatement statement, object? parameters = null,
            CancellationToken cancellationToken = default)
        {
            cancellationToken.ThrowIfCancellationRequested();
            Assert.AreEqual(typeof(InboxMessageRecord), typeof(T));
            var rows = read(statement, (IReadOnlyDictionary<string, object?>)parameters!);
            return Task.FromResult((IReadOnlyList<T>)(object)rows);
        }
    }

    [TestMethod]
    public void NormalizeStatusFilter_accepts_read_and_unread_only()
    {
        Assert.AreEqual(InboxMessageStatuses.Read, MyInboxQueryService.NormalizeStatusFilter("read"));
        Assert.AreEqual(InboxMessageStatuses.Unread, MyInboxQueryService.NormalizeStatusFilter(" unread "));
        Assert.IsNull(MyInboxQueryService.NormalizeStatusFilter(null));
        Assert.IsNull(MyInboxQueryService.NormalizeStatusFilter(""));
        Assert.IsNull(MyInboxQueryService.NormalizeStatusFilter("archived"));
    }
}
