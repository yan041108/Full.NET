using Full.NET.Abstractions.Messaging;
using Full.NET.Data.Abstractions;
using Full.NET.Data.Dapper;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;

namespace Full.NET.IntegrationTests.Data;

/// <summary>在独享空库验证双库控制锁；不运行迁移，不访问业务表。</summary>
[TestClass]
public sealed class DatabaseSessionLockTests
{
    [TestMethod]
    [DataRow(DatabaseProvider.SqlServer)]
    [DataRow(DatabaseProvider.MySql)]
    public async Task Session_and_transaction_bound_locks_preserve_connection_ownership(DatabaseProvider provider)
    {
        var connection = provider == DatabaseProvider.SqlServer
            ? await SharedDatabaseFixture.CreateSqlServerDatabaseAsync()
            : await SharedDatabaseFixture.CreateMySqlDatabaseAsync();
        var configuration = new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string, string?>
        {
            ["Database:Provider"] = provider.ToString(),
            ["Database:ConnectionString"] = connection,
            ["Database:MySqlGuidStorageMode"] = "Binary16",
        }).Build();
        await using var services = new ServiceCollection().AddSingleton<IConfiguration>(configuration).AddLogging().AddFullNetDapper(configuration, "Development").BuildServiceProvider();
        var resource = "fullnet-lock-test-" + Guid.NewGuid().ToString("N");
        var sessionLock = services.GetRequiredService<IDatabaseSessionLock>();
        var held = await sessionLock.TryAcquireAsync(resource);
        Assert.IsNotNull(held);
        await using (held)
        {
            await ((IDatabaseSessionLockLease)held).EnsureHeldAsync();
            Assert.IsNull(await sessionLock.TryAcquireAsync(resource));
        }
        await using (var reacquired = await sessionLock.TryAcquireAsync(resource)) Assert.IsNotNull(reacquired);

        await using var first = services.CreateAsyncScope();
        await using var second = services.CreateAsyncScope();
        var firstLock = first.ServiceProvider.GetRequiredService<IDatabaseTransactionBoundSessionLock>();
        var secondLock = second.ServiceProvider.GetRequiredService<IDatabaseTransactionBoundSessionLock>();
        var bound = await firstLock.TryAcquireAsync(resource);
        Assert.IsNotNull(bound);
        await using (bound)
        {
            Assert.IsNull(await secondLock.TryAcquireAsync(resource));
            await first.ServiceProvider.GetRequiredService<ICommandTransaction>().ExecuteAsync(async token =>
            {
                await bound.EnsureHeldAsync(token);
                Assert.IsNull(await secondLock.TryAcquireAsync(resource, token));
                return true;
            }, CancellationToken.None);
        }
        await using var afterCommit = await secondLock.TryAcquireAsync(resource);
        Assert.IsNotNull(afterCommit);
        await afterCommit.EnsureHeldAsync();
    }
}
