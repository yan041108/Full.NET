using Full.NET.Abstractions.Results;
using Full.NET.Abstractions.Tenancy;
using Full.NET.Data.Abstractions;
using Full.NET.Data.Dapper;
using Full.NET.Modules.Ai.Features.ManageAgentTools;
using Full.NET.Modules.Ai.Features.ManageChatSessions;
using Full.NET.Modules.Ai.Persistence;
using Full.NET.Modules.Ai.Features.ManageModelConfigs;
using Full.NET.Modules.Ai.Features.ManageTenantQuotas;
using Full.NET.Modules.Payments.Features.ManageMerchantConfigs;
using Full.NET.Modules.Payments.Features.ManageRefunds;
using Microsoft.Extensions.Options;
using NSubstitute;

namespace Full.NET.UnitTests.Data;

/// <summary>Host 分页须保留越界页的真实总数，同一命令按顺序消费两个结果集。</summary>
[TestClass]
public sealed class HostPagedQueryRoundTripTests
{
    [TestMethod]
    [DataRow(DatabaseProvider.SqlServer)]
    [DataRow(DatabaseProvider.MySql)]
    [DataRow(DatabaseProvider.PostgreSql)]
    [DataRow(DatabaseProvider.Oracle)]
    public async Task Host_pages_keep_total_and_large_offset_in_one_command(DatabaseProvider provider)
    {
        var query = Substitute.For<IQueryExecutor>();
        var pages = new PageExecutor(provider);
        var options = Options.Create(new DatabaseOptions { Provider = provider });
        Verify(await new PaymentRefundQueryService(query, pages, options).ListAsync(int.MaxValue, 100, null, null, null));
        Verify(await new PaymentMerchantConfigQueryService(query, pages, options).ListAsync(int.MaxValue, 100, null, null, null, null));
        Verify(await new AiModelConfigQueryService(query, pages, options).ListAsync(int.MaxValue, 100, null, null, null));
        Verify(await new AiTenantQuotaQueryService(query, pages, options).ListAsync(int.MaxValue, 100, null));
        Assert.AreEqual(4, pages.Calls);
        Assert.IsEmpty(query.ReceivedCalls().ToArray());
    }

    private static void Verify<T>(Result<PagedResult<T>> result)
    {
        Assert.IsTrue(result.IsSuccess);
        Assert.AreEqual(37L, result.Value!.Total);
        Assert.IsEmpty(result.Value.Items);
    }

    [TestMethod]
    [DataRow(DatabaseProvider.SqlServer)]
    [DataRow(DatabaseProvider.MySql)]
    [DataRow(DatabaseProvider.PostgreSql)]
    [DataRow(DatabaseProvider.Oracle)]
    public async Task Agent_pages_separate_optional_filter_from_trusted_tenant(DatabaseProvider provider)
    {
        var tenant = new CurrentTenantAccessor();
        var other = Guid.CreateVersion7();
        var pages = new PageExecutor(provider);
        var service = new AiAgentToolCallQueryService(pages, tenant, Options.Create(new DatabaseOptions { Provider = provider }));
        var chats = new AiChatSessionListQueryService(pages, tenant, Options.Create(new DatabaseOptions { Provider = provider }));
        tenant.SetHost();
        Verify(await chats.ListAsync(other, int.MaxValue, 100));
        Verify(await service.ListAsync(new(int.MaxValue, 100, other)));
        tenant.Clear();
        tenant.SetTenant(new TenantContext(Guid.CreateVersion7(), "tenant", "租户"));
        pages.ExpectedScope = SqlDataScope.TenantRequired;
        Verify(await service.ListAsync(new(int.MaxValue, 100, other)));
        Verify(await chats.ListAsync(other, int.MaxValue, 100));
        Assert.AreEqual(4, pages.Calls);
        foreach (var statement in new[] { AiChatSql.TenantSessionsSqlServer,
            AiChatSql.TenantSessionsMySql, AiMcpRemoteSql.TenantToolsSqlServer, AiMcpRemoteSql.TenantToolsMySql,
            AiAgentToolCallSql.TenantSqlServer, AiAgentToolCallSql.TenantMySql })
        {
            SqlScopeGuard.Validate(statement, tenant);
            Assert.AreEqual(SqlTenantBinding.CurrentTenantId, statement.TenantBinding);
        }
    }

    private sealed class PageExecutor(DatabaseProvider provider) : IMultiResultQueryExecutor
    {
        public int Calls { get; private set; }
        public SqlDataScope ExpectedScope { get; set; } = SqlDataScope.HostOnly;

        public async Task<TResult> QueryMultipleAsync<TResult>(SqlStatement statement, object? parameters,
            Func<IMultiResultReader, CancellationToken, Task<TResult>> projector, CancellationToken cancellationToken = default)
        {
            Calls++;
            Assert.AreEqual(ExpectedScope, statement.Scope);
            StringAssert.EndsWith(statement.Name, provider == DatabaseProvider.SqlServer ? ".sql_server" : ".mysql");
            StringAssert.Contains(statement.Text, ";\n");
            var filter = (IReadOnlyDictionary<string, object?>)parameters!;
            if (ExpectedScope == SqlDataScope.TenantRequired)
            {
                Assert.IsFalse(filter.ContainsKey("TenantId"));
                Assert.IsFalse(filter.ContainsKey("ScopeTenantId"));
                var chats = statement.Name.StartsWith("ai.chat_sessions.", StringComparison.Ordinal);
                Assert.IsTrue(filter.ContainsKey(chats ? "OwnerUserId" : "FilterTenantId"));
                var alias = chats ? "session" : "auditRow";
                Assert.AreEqual(2, statement.Text.Split(alias + ".TenantId = @TenantId").Length - 1);
            }
            Assert.AreEqual((int.MaxValue - 1L) * 100, (long)filter["Offset"]!);
            var reader = new PageReader();
            var result = await projector(reader, cancellationToken);
            Assert.AreEqual(2, reader.Reads);
            return result;
        }
    }

    private sealed class PageReader : IMultiResultReader
    {
        public int Reads { get; private set; }

        public Task<T?> ReadSingleOrDefaultAsync<T>()
        {
            Assert.AreEqual(0, Reads++);
            return Task.FromResult((T?)(object)37L);
        }

        public Task<IReadOnlyList<T>> ReadAsync<T>()
        {
            Assert.AreEqual(1, Reads++);
            return Task.FromResult<IReadOnlyList<T>>([]);
        }
    }
}
