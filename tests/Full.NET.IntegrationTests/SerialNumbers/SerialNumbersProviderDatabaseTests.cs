using Full.NET.Abstractions.Ids;
using Full.NET.Abstractions.Messaging;
using Full.NET.Abstractions.Results;
using Full.NET.Abstractions.Tenancy;
using Full.NET.Abstractions.Time;
using Full.NET.Data.Abstractions;
using Full.NET.IntegrationTests.Api;
using Full.NET.IntegrationTests.Data;
using Full.NET.Modules.DataApproval.Contracts;
using Full.NET.Modules.SerialNumbers.Contracts;
using Full.NET.Modules.SerialNumbers.Features.AllocateSerialNumbers;
using Full.NET.Modules.SerialNumbers.Features.ManageHostSerialRules;
using Full.NET.Modules.SerialNumbers.Features.WorkflowCommands;
using Full.NET.Modules.SerialNumbers.Persistence;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;

namespace Full.NET.IntegrationTests.SerialNumbers;

[TestClass]
[DoNotParallelize]
public sealed class SerialNumbersProviderDatabaseTests
{
    [TestMethod]
    [DataRow(DatabaseProvider.SqlServer)]
    [DataRow(DatabaseProvider.MySql)]
    [DataRow(DatabaseProvider.PostgreSql)]
    [DataRow(DatabaseProvider.Oracle)]
    public async Task Allocation_and_approval_preserve_counter_scope(DatabaseProvider provider)
    {
        using var deadline = new CancellationTokenSource(TimeSpan.FromMinutes(7));
        var token = deadline.Token;
        await using var extra = provider is DatabaseProvider.PostgreSql or DatabaseProvider.Oracle
            ? await AdditionalDatabaseFixture.StartAsync(provider, token) : null;
        var connection = provider switch
        {
            DatabaseProvider.SqlServer => await SharedDatabaseFixture.CreateSqlServerDatabaseAsync(),
            DatabaseProvider.MySql => await SharedDatabaseFixture.CreateMySqlDatabaseAsync(),
            _ => extra!.ConnectionString,
        };
        await using var factory = new FullNetApiFactory(provider, connection);
        await factory.InitializeAsync(token, useSchemaTemplate: false);
        await new SerialNumbersDatabaseScenario().VerifyAsync(factory.Services, token);
    }
}

/// <summary>六库通过真实取号和审批事务验证作用域、根锁、重放、耗尽和回滚。</summary>
internal sealed class SerialNumbersDatabaseScenario : IClock
{
    private const string HostKey = "dialect.serial.host";
    private const string TenantKey = "dialect.serial.tenant";
    private readonly TenantContext _first = new(Guid.CreateVersion7(), "serial-a", "流水号租户甲");
    private readonly TenantContext _second = new(Guid.CreateVersion7(), "serial-b", "流水号租户乙");
    private readonly Guid _actor = Guid.CreateVersion7();
    public DateTimeOffset UtcNow { get; private set; } = new(2025, 1, 1, 12, 0, 0, TimeSpan.Zero);

    internal async Task VerifyAsync(IServiceProvider services, CancellationToken token)
    {
        await using var scope = services.CreateAsyncScope();
        var sp = scope.ServiceProvider;
        var query = sp.GetRequiredService<IQueryExecutor>();
        var commands = sp.GetRequiredService<ICommandExecutor>();
        var transaction = sp.GetRequiredService<ICommandTransaction>();
        var tenant = sp.GetRequiredService<ICurrentTenant>();
        var database = sp.GetRequiredService<IOptions<DatabaseOptions>>();
        sp.GetRequiredService<ICurrentTenantContextWriter>().SetHost();
        var rules = new HostSerialRuleService(query, sp.GetRequiredService<IMultiResultQueryExecutor>(), commands,
            transaction, this, sp.GetRequiredService<IIdGenerator>(), database, new(query));
        var hostRule = Read(await rules.CreateAsync(_actor, new(HostKey, "方言 Host", null,
            SerialNumberRuleScope.Host, SerialNumberResetInterval.Never, "HOST-{sequence:3}", 7, 13, 1, false), token));
        var tenantRule = Read(await rules.CreateAsync(_actor, new(TenantKey, "方言 Tenant", null,
            SerialNumberRuleScope.Tenant, SerialNumberResetInterval.Day, "TEN-{utc:yyyy}{utc:MM}{utc:dd}-{tenant}-{sequence:3}", 4, 20, 2, true), token));
        var first = Read(await rules.ListAsync(1, 1, key: "dialect.serial", sortBy: "key", cancellationToken: token));
        Assert.AreEqual(2L, first.Total);
        Assert.AreEqual(hostRule.Id, first.Items.Single().Id);
        Assert.AreEqual(tenantRule.Id, Read(await rules.ListAsync(2, 1, key: "dialect.serial",
            sortBy: "key", cancellationToken: token)).Items.Single().Id);
        var end = Read(await rules.ListAsync(int.MaxValue, 100, key: "dialect.serial", cancellationToken: token));
        Assert.AreEqual(2L, end.Total);
        Assert.IsEmpty(end.Items);

        var executor = new SerialRuleApprovedCommandExecutor(query, commands, transaction, rules, database, this, tenant);
        var enable = EnableCommand(hostRule.Id, hostRule.Version);
        var applied = Read(await executor.ApplyAsync(enable, token));
        Assert.AreEqual("applied", applied.OutcomeKey);
        Assert.AreEqual(hostRule.Version + 1, applied.AppliedVersion);
        Assert.AreEqual(applied, Read(await executor.ApplyAsync(enable, token)));

        // 外层事务回滚后，初始计数桶与幂等流水一起撤销。
        await Assert.ThrowsExactlyAsync<RollbackProbe>(async () =>
        {
            await transaction.ExecuteAsync<int>(async ct =>
            {
                var value = Read(await Allocator(sp).AllocateAsync(HostKey, "rolled-back", ct));
                Assert.AreEqual(7L, value.SequenceValue);
                throw new RollbackProbe();
            }, token);
        });
        var host = Read(await AllocateAsync(services, _first, HostKey, "host-first", token));
        Assert.AreEqual(7L, host.SequenceValue);
        Assert.AreEqual(host, Read(await AllocateAsync(services, _second, HostKey, "host-first", token)));
        Assert.AreEqual(8L, Read(await AllocateAsync(services, null, HostKey, "rolled-back", token)).SequenceValue);
        var hostClaims = await Task.WhenAll(Enumerable.Range(0, 5).Select(index =>
            AllocateAsync(services, index % 2 == 0 ? _first : _second, HostKey, $"host-{index}", token)));
        CollectionAssert.AreEquivalent(new long[] { 9, 10, 11, 12, 13 },
            hostClaims.Select(result => Read(result).SequenceValue).ToArray());
        Assert.AreEqual(SerialNumberErrorCodes.SequenceExhausted,
            (await AllocateAsync(services, _second, HostKey, "past-maximum", token)).Error?.Code);
        Assert.AreEqual(host, Read(await AllocateAsync(services, _first, HostKey, "host-first", token)));

        var tenantClaims = await Task.WhenAll(Enumerable.Range(0, 8).Select(index =>
            AllocateAsync(services, _first, TenantKey, $"tenant-{index}", token)));
        CollectionAssert.AreEquivalent(Enumerable.Range(4, 8).Select(value => (long)value).ToArray(),
            tenantClaims.Select(result => Read(result).SequenceValue).ToArray());
        var copies = await Task.WhenAll(Enumerable.Range(0, 5).Select(_ => AllocateAsync(services, _first, TenantKey, "same", token)));
        Assert.AreEqual(12L, copies.Select(result => Read(result).SequenceValue).Distinct().Single());
        var other = Read(await AllocateAsync(services, _second, TenantKey, "same", token));
        Assert.AreEqual(4L, other.SequenceValue);
        StringAssert.Contains(other.SerialNumber, "-serial-b-");
        Assert.AreEqual(SerialNumberErrorCodes.TenantContextRequired,
            (await AllocateAsync(services, null, TenantKey, "invalid-context", token)).Error?.Code);
        UtcNow = UtcNow.AddDays(1);
        var next = Read(await AllocateAsync(services, _first, TenantKey, "next-day", token));
        Assert.AreEqual(4L, next.SequenceValue);
        Assert.AreNotEqual(other.ResetBucket, next.ResetBucket);

        if (database.Value.Provider is DatabaseProvider.TiDb or DatabaseProvider.OceanBase)
        {
            // 一个规则的行锁只约束该规则，另一条规则的租户桶仍能推进。
            await transaction.ExecuteAsync(async ct =>
            {
                var locked = await query.QuerySingleOrDefaultAsync<SerialNumberRuleRecord>(
                    SerialNumberSql.LockRuleForAllocationDistributed, new { RuleKey = HostKey }, ct);
                Assert.IsNotNull(locked);
                using var probe = CancellationTokenSource.CreateLinkedTokenSource(ct);
                probe.CancelAfter(TimeSpan.FromSeconds(15));
                var independent = Read(await AllocateAsync(services, _first, TenantKey, "independent", probe.Token));
                Assert.AreEqual(5L, independent.SequenceValue);
                return true;
            }, token);
        }

        var compensated = Read(await executor.CompensateAsync(enable, token));
        Assert.AreEqual("compensated", compensated.OutcomeKey);
        Assert.AreEqual(hostRule.Version + 2, compensated.CompensatedVersion);
        Assert.IsFalse(Read(await rules.GetAsync(hostRule.Id, token)).IsEnabled);
        var cancelled = EnableCommand(hostRule.Id, compensated.CompensatedVersion!.Value);
        Assert.AreEqual("cancelled", Read(await executor.CompensateAsync(cancelled, token)).OutcomeKey);
        Assert.AreEqual("cancelled", Read(await executor.ApplyAsync(cancelled, token)).OutcomeKey);
        Assert.AreEqual(SerialNumberErrorCodes.RuleDisabled,
            (await AllocateAsync(services, null, HostKey, "disabled", token)).Error?.Code);
    }

    private DataApprovalScenarioCommand EnableCommand(Guid ruleId, long version) =>
        new(Guid.CreateVersion7(), Guid.CreateVersion7(), DataApprovalScenarioKeys.SerialRuleHostEnable,
            ruleId, FormattableString.Invariant($"{{\"version\":{version}}}"), _actor);

    private async Task<Result<SerialNumberAllocation>> AllocateAsync(IServiceProvider services, TenantContext? context,
        string key, string request, CancellationToken token)
    {
        await using var scope = services.CreateAsyncScope();
        var sp = scope.ServiceProvider;
        var tenant = sp.GetRequiredService<ICurrentTenantContextWriter>();
        if (context is null) tenant.SetHost();
        else tenant.SetTenant(context);
        return await Allocator(sp).AllocateAsync(key, request, token);
    }

    private SerialNumberAllocator Allocator(IServiceProvider sp) =>
        new(sp.GetRequiredService<IQueryExecutor>(), sp.GetRequiredService<ICommandExecutor>(),
            sp.GetRequiredService<ICommandTransaction>(), sp.GetRequiredService<ICurrentTenant>(), this,
            sp.GetRequiredService<IIdGenerator>(), sp.GetRequiredService<IOptions<DatabaseOptions>>());

    private static T Read<T>(Result<T> result) where T : class
    {
        Assert.IsTrue(result.IsSuccess, result.Error?.Code);
        Assert.IsNotNull(result.Value);
        return result.Value;
    }

    private sealed class RollbackProbe : Exception { }
}
