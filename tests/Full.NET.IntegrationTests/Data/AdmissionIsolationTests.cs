using System.Diagnostics;
using Full.NET.Abstractions.Messaging;
using Full.NET.Abstractions.Results;
using Full.NET.Abstractions.Tenancy;
using Full.NET.Data.Abstractions;
using Full.NET.Data.Dapper;
using Microsoft.Data.SqlClient;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using MySqlConnector;

namespace Full.NET.IntegrationTests.Data;

/// <summary>在同一真实连接池内保持三笔普通事务，验证热点租户、批处理上限及两类预留互不借用。</summary>
[TestClass]
[DoNotParallelize]
public sealed class AdmissionIsolationTests
{
    private enum Lane { Ordinary, Bulk, Authorization, Critical }

    // 不读取业务表，专门测量 DI 作用域、连接准入、驱动和本地事务的组合。
    private static readonly SqlStatement Probe = new("fixture.admission.read", "SELECT 1", SqlDataScope.Global);

    [TestMethod]
    [DataRow(DatabaseProvider.SqlServer)]
    [DataRow(DatabaseProvider.MySql)]
    public async Task Hot_tenant_and_bulk_saturation_leave_other_tenants_and_reserves_available(DatabaseProvider provider)
    {
        using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(90));
        var token = timeout.Token;
        var connection = provider == DatabaseProvider.SqlServer
            ? new SqlConnectionStringBuilder(await SharedDatabaseFixture.CreateSqlServerDatabaseAsync())
                { MaxPoolSize = 6, MinPoolSize = 0, Pooling = true }.ConnectionString
            : new MySqlConnectionStringBuilder(await SharedDatabaseFixture.CreateMySqlDatabaseAsync())
                { MaximumPoolSize = 6, MinimumPoolSize = 0, Pooling = true }.ConnectionString;
        var config = new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string, string?>
        {
            ["Database:Provider"] = provider.ToString(), ["Database:ConnectionString"] = connection,
            ["Database:MySqlGuidStorageMode"] = "Binary16", ["DatabaseCapacity:Enabled"] = "true",
            ["DatabaseCapacity:HostRole"] = "Worker", ["DatabaseCapacity:PermitLimit"] = "3",
            ["DatabaseCapacity:TenantPermitLimit"] = "2", ["DatabaseCapacity:BulkPermitLimit"] = "1",
            ["DatabaseCapacity:ExpectedMaxPoolSize"] = "6", ["DatabaseCapacity:HealthReserve"] = "1",
            ["DatabaseCapacity:CriticalWorkerReserve"] = "1", ["DatabaseCapacity:AuthorizationReadReserve"] = "1",
            ["DatabaseCapacity:QueueLimit"] = "0", ["DatabaseCapacity:ApiMaxReplicas"] = "1",
            ["DatabaseCapacity:ApiMaxPoolSize"] = "6", ["DatabaseCapacity:WorkerMaxReplicas"] = "1",
            ["DatabaseCapacity:WorkerMaxPoolSize"] = "6", ["DatabaseCapacity:MigrationReserve"] = "1",
            ["DatabaseCapacity:OperationsReserve"] = "1", ["DatabaseCapacity:TotalBudget"] = "14"
        }).Build();
        await using var root = new ServiceCollection().AddLogging().AddSingleton<IConfiguration>(config)
            .AddScoped<CurrentTenantAccessor>().AddScoped<ICurrentTenant>(sp => sp.GetRequiredService<CurrentTenantAccessor>())
            .AddFullNetDapper(config, "Testing").BuildServiceProvider();

        var hot = Guid.CreateVersion7();
        var other = Guid.CreateVersion7();
        var third = Guid.CreateVersion7();
        await AccessAsync(other, Lane.Ordinary);
        await AccessAsync(hot, Lane.Bulk, async () =>
        {
            await RejectedAsync(other, Lane.Bulk);
            await AccessAsync(hot, Lane.Ordinary, async () =>
            {
                // 用独立请求作用域制造一批热点竞争。每轮冷租户仍能成功进入剩余的普通许可。
                var samples = new List<double>();
                for (var i = 0; i < 32; i++)
                {
                    var start = Stopwatch.GetTimestamp();
                    var cold = AccessAsync(other, Lane.Ordinary);
                    await Task.WhenAll(cold, RejectedAsync(hot, Lane.Ordinary), RejectedAsync(third, Lane.Bulk));
                    samples.Add(Stopwatch.GetElapsedTime(start).TotalMilliseconds);
                }
                samples.Sort();
                Console.WriteLine($"ISOLATION {provider} rounds=32 hotRejected=32 bulkRejected=32 otherPassed=32 " +
                    $"roundP95Ms={samples[30]:F2} roundMaxMs={samples[31]:F2}");
                await AccessAsync(other, Lane.Ordinary, async () =>
                {
                    await RejectedAsync(third, Lane.Ordinary);
                    await AccessAsync(hot, Lane.Authorization, async () =>
                    {
                        await RejectedAsync(third, Lane.Authorization);
                        await AccessAsync(hot, Lane.Critical, async () =>
                        {
                            await RejectedAsync(third, Lane.Critical);
                            await RejectedAsync(third, Lane.Ordinary);
                        });
                    });
                });
            });
        });

        // 交换租户重新同时取得所有许可，确保拒绝、正常提交和资源回收没有遗留占用。
        await AccessAsync(other, Lane.Bulk, () => AccessAsync(other, Lane.Ordinary,
            () => AccessAsync(hot, Lane.Ordinary, () => AccessAsync(third, Lane.Authorization,
                () => AccessAsync(third, Lane.Critical)))));

        async Task RejectedAsync(Guid tenant, Lane lane)
        {
            var error = await Assert.ThrowsExactlyAsync<ServiceCapacityExceededException>(() => AccessAsync(tenant, lane));
            Assert.AreEqual(ServiceCapacityFailureKind.Rejected, error.Kind);
        }

        async Task AccessAsync(Guid tenant, Lane lane, Func<Task>? whileHeld = null)
        {
            await using var scope = root.CreateAsyncScope();
            var sp = scope.ServiceProvider;
            sp.GetRequiredService<CurrentTenantAccessor>().SetTenant(new(tenant, "test", "Test"));
            using var priority = lane switch
            {
                Lane.Bulk => sp.GetRequiredService<IDatabaseBulkWorkload>().EnterBulk(),
                Lane.Critical => sp.GetRequiredService<IDatabaseAdmissionPriorityScope>().EnterCritical(),
                Lane.Authorization => sp.GetRequiredService<IDatabaseAuthorizationReadScope>().Enter(),
                _ => null
            };
            await sp.GetRequiredService<ICommandTransaction>().ExecuteAsync(async ct =>
            {
                var query = sp.GetRequiredService<IQueryExecutor>();
                Assert.AreEqual(1, await query.QuerySingleOrDefaultAsync<int>(Probe, cancellationToken: ct));
                if (whileHeld is not null) await whileHeld();
                // 事务内再次查询不重新争抢已饱和的连接。
                Assert.AreEqual(1, await query.QuerySingleOrDefaultAsync<int>(Probe, cancellationToken: ct));
                return true;
            }, token);
        }
    }
}
