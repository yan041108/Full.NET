using Full.NET.Abstractions.Ids;
using Full.NET.Abstractions.Messaging;
using Full.NET.Abstractions.Results;
using Full.NET.Abstractions.Tenancy;
using Full.NET.Abstractions.Time;
using Full.NET.Data.Abstractions;
using Full.NET.Data.Dapper;
using Full.NET.IntegrationTests.Messaging;
using Full.NET.IntegrationTests.Migrations;
using Full.NET.Migrations.DbUp;
using Full.NET.Modules.Tenancy.Contracts;
using Full.NET.Modules.Tenancy.Features.ManageHostTenantPackages;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using Npgsql;
using Oracle.ManagedDataAccess.Client;

namespace Full.NET.IntegrationTests.Data;

/// <summary>数据库已经提交但驱动未收到应答时，使用独立连接对账并验证旧版本无法重复写入。</summary>
[TestClass]
[DoNotParallelize]
public sealed partial class AdditionalDatabaseCommitReplyTests
{
    [TestMethod]
    [DataRow(DatabaseProvider.PostgreSql)]
    [DataRow(DatabaseProvider.Oracle)]
    public async Task Lost_commit_replies_allow_reconciliation_without_duplicate_creation_or_update(DatabaseProvider provider)
    {
        using var deadline = new CancellationTokenSource(TimeSpan.FromMinutes(5));
        var token = deadline.Token;
        await using var database = await AdditionalDatabaseFixture.StartAsync(provider, token);
        var options = new DatabaseOptions { Provider = provider, ConnectionString = database.ConnectionString };
        await new DbUpMigrationRunner(Options.Create(options), NullLoggerFactory.Instance).MigrateAsync(token);

        await using var direct = BuildServices(provider, database.ConnectionString);
        await using var reader = direct.CreateAsyncScope();
        var packages = reader.ServiceProvider.GetRequiredService<HostTenantPackageManagementService>();
        var queries = reader.ServiceProvider.GetRequiredService<HostTenantPackageQueryService>();
        var create = new CreateHostTenantPackageRequest("lost-commit-reply", "before", null);

        // 创建应答丢失时调用方没有新 ID，必须从独立连接按业务编码查找并核对内容。
        async Task<TenantPackageSummary?> FindByCodeAsync()
        {
            var result = await queries.ListAsync(1, 2, token, new(Code: create.Code));
            Assert.IsTrue(result.IsSuccess);
            var page = result.Value!;
            Assert.AreEqual((long)page.Items.Count, page.Total);
            return page.Items.SingleOrDefault();
        }

        await LoseCommitReplyAsync(options, packages, (service, ct) => service.CreateAsync(create, ct),
            TenancyErrorCodes.PackageCodeExists, FindByCodeAsync, before: null, token);
        var original = await FindByCodeAsync();
        Assert.IsNotNull(original);
        Assert.AreNotEqual(Guid.Empty, original.Id);
        Assert.AreEqual(create.Code, original.Code);
        Assert.AreEqual(create.Name, original.Name);
        Assert.AreEqual(create.Description, original.Description);
        Assert.AreEqual(1, original.Version);
        var actor = Guid.CreateVersion7();
        var change = new UpdateHostTenantPackageRequest("after", "committed", original.Version, Guid.CreateVersion7());
        var expected = original with { Name = change.Name, Description = change.Description, Version = 2 };
        await LoseCommitReplyAsync(options, packages, (service, ct) => service.UpdateAsync(actor, original.Id, change, ct),
            TenancyErrorCodes.PackageVersionConflict, async () => (await queries.GetByIdAsync(original.Id, token)).Value,
            original, token, () => packages.UpdateAsync(actor, original.Id, change with { RequestId = null }, token));
        Assert.AreEqual(expected, await FindByCodeAsync());
    }

    private static async Task LoseCommitReplyAsync(
        DatabaseOptions options,
        HostTenantPackageManagementService direct,
        Func<HostTenantPackageManagementService, CancellationToken, Task<Result<TenantPackageSummary>>> command,
        string conflictCode,
        Func<Task<TenantPackageSummary?>> read,
        TenantPackageSummary? before,
        CancellationToken token,
        Func<Task<Result<TenantPackageSummary>>>? unkeyedReplay = null)
    {
        var gate = new MessagingDatabaseFaultProxy.ResponseGate();
        await using var proxy = CreateProxy(options.Provider, options.ConnectionString, gate, out var connection);
        await using var proxied = BuildServices(options.Provider, connection);
        await using var writer = proxied.CreateAsyncScope();
        var transaction = writer.ServiceProvider.GetRequiredService<ICommandTransaction>();
        var observer = writer.ServiceProvider.GetRequiredService<ICommandCommitObserver>();
        var observed = false;
        var attempts = 0;
        TenantPackageSummary? staged = null;

        // 仅在隔离库中重发相同命令。不能用对账读到的版本替换原版本。
        async Task AssertReplayRejectedAsync()
        {
            if (unkeyedReplay is not null)
                Assert.AreEqual(staged, (await command(direct, token)).Value);
            var replay = unkeyedReplay is null ? await command(direct, token) : await unkeyedReplay();
            Assert.IsFalse(replay.IsSuccess);
            Assert.AreEqual(conflictCode, replay.Error!.Code);
            Assert.AreEqual(staged, await read());
        }

        var boundary = new CommitBoundary(transaction, async value =>
        {
            attempts++;
            observer.Observe(() => observed = true);
            var result = (Result<TenantPackageSummary>)value!;
            Assert.IsTrue(result.IsSuccess);
            staged = result.Value;
            Assert.IsNotNull(staged);
            Assert.AreNotEqual(before, staged);
            Assert.AreEqual(before, await read());
            // 仅拦截驱动的提交应答，生产服务仍然拥有最外层事务和恢复流程。
            gate.Arm();
        });
        var service = ActivatorUtilities.CreateInstance<HostTenantPackageManagementService>(writer.ServiceProvider, boundary);
        var write = command(service, token);

        try
        {
            var first = await Task.WhenAny(gate.Held, write).WaitAsync(TimeSpan.FromSeconds(45), token);
            if (first == write)
            {
                await write;
                Assert.Fail("未拦截到提交应答。");
            }
            // 禁止仅凭连接错误推断提交结果。断开前必须已能从另一条连接读到完整新状态。
            Assert.AreEqual(staged, await read());
            // 让第二个请求在首个请求尚未得到结果时完成，覆盖等待提交应答期间的重复提交。
            await AssertReplayRejectedAsync();
            Assert.IsFalse(write.IsCompleted);
        }
        finally
        {
            gate.DropHeldConnection();
            // 即使对账断言失败也先等写操作退出，避免作用域析构与事务清理竞争。
            await ((Task)write).WaitAsync(TimeSpan.FromSeconds(30), token)
                .ConfigureAwait(ConfigureAwaitOptions.SuppressThrowing);
        }

        var recovered = await write;
        Assert.IsTrue(recovered.IsSuccess);
        Assert.AreEqual(staged, recovered.Value);
        Assert.AreEqual(1, attempts);
        Assert.IsFalse(observed);
        Assert.AreEqual(staged, await read());
        await AssertReplayRejectedAsync();
    }

    [TestMethod]
    [DataRow(DatabaseProvider.PostgreSql)]
    [DataRow(DatabaseProvider.Oracle)]
    [DataRow(DatabaseProvider.MySql)]
    [DataRow(DatabaseProvider.SqlServer)]
    public async Task Package_receipts_bind_actor_payload_and_physical_commit(DatabaseProvider provider)
    {
        using var deadline = new CancellationTokenSource(TimeSpan.FromMinutes(6));
        var token = deadline.Token;
        await using var database = provider switch
        {
            DatabaseProvider.SqlServer => new AdditionalDatabaseFixture(null, await SharedDatabaseFixture.CreateSqlServerDatabaseAsync()),
            DatabaseProvider.MySql => new AdditionalDatabaseFixture(null, await SharedDatabaseFixture.CreateMySqlDatabaseAsync()),
            _ => await AdditionalDatabaseFixture.StartAsync(provider, token)
        };
        var options = new DatabaseOptions
        {
            Provider = provider, ConnectionString = database.ConnectionString,
            MySqlGuidStorageMode = MySqlGuidStorageMode.Binary16, CommandTimeoutSeconds = 300
        };
        var runner = new DbUpMigrationRunner(Options.Create(options), NullLoggerFactory.Instance,
            MigrationContractOptionFactory.UuidOptions(), MigrationContractOptionFactory.NamingOptions());
        await runner.MigrateAsync(token);
        await runner.MigrateAsync(token);
        await using var services = BuildServices(provider, database.ConnectionString);
        await using var first = services.CreateAsyncScope();
        await using var second = services.CreateAsyncScope();
        var packages = first.ServiceProvider.GetRequiredService<HostTenantPackageManagementService>();
        var other = second.ServiceProvider.GetRequiredService<HostTenantPackageManagementService>();
        var actor = Guid.CreateVersion7();
        var create = new CreateHostTenantPackageRequest("receipt-check", "初始套餐", null, Guid.CreateVersion7());
        Assert.IsFalse((await packages.CreateAsync(actor, create with { RequestId = Guid.Empty }, token)).IsSuccess);
        var initial = (await packages.CreateAsync(actor, create, token)).Value;
        Assert.IsNotNull(initial);
        Assert.AreEqual(TenancyErrorCodes.PackageCodeExists,
            (await other.CreateAsync(Guid.CreateVersion7(), create, token)).Error?.Code);
        Assert.AreEqual(TenancyErrorCodes.PackageRequestConflict,
            (await other.CreateAsync(actor, create with { Name = "different" }, token)).Error?.Code);
        var update = new UpdateHostTenantPackageRequest("同值更新", "一次提交", initial.Version, Guid.CreateVersion7());
        Assert.AreEqual(TenancyErrorCodes.PackageRequestConflict, (await packages.UpdateAsync(actor, initial.Id,
            update with { RequestId = create.RequestId }, token)).Error?.Code);

        // 原事务完成业务写与回执插入后回滚。另一连接随后用相同用户、请求标识、内容和版本成功提交。
        // 原调用必须保持失败，后续独立请求才可按逻辑请求标识读取获胜者的回执。
        var rollback = new IOException("simulated disconnect before commit");
        TenantPackageSummary? winner = null;
        var boundary = new CommitBoundary(first.ServiceProvider.GetRequiredService<ICommandTransaction>(),
            _ => throw rollback, async () =>
            {
                winner = (await other.UpdateAsync(actor, initial.Id, update, token)).Value;
                Assert.IsNotNull(winner);
            });
        var loser = ActivatorUtilities.CreateInstance<HostTenantPackageManagementService>(first.ServiceProvider, boundary);
        Assert.AreSame(rollback, await Assert.ThrowsAsync<IOException>(() => loser.UpdateAsync(actor, initial.Id, update, token)));
        Assert.IsNotNull(winner);
        Assert.AreEqual(2, winner.Version);
        var latest = (await other.UpdateAsync(actor, initial.Id, new("最新版本", null, 2), token)).Value;
        Assert.IsNotNull(latest);
        Assert.AreEqual(3, latest.Version);
        Assert.AreEqual(initial, (await other.CreateAsync(actor, create, token)).Value);
        Assert.AreEqual(winner, (await packages.UpdateAsync(actor, initial.Id, update, token)).Value);
        Assert.AreEqual(TenancyErrorCodes.PackageRequestConflict,
            (await packages.UpdateAsync(actor, initial.Id, update with { Version = 3 }, token)).Error?.Code);
        Assert.AreEqual(TenancyErrorCodes.PackageRequestConflict,
            (await packages.UpdateAsync(actor, Guid.CreateVersion7(), update, token)).Error?.Code);
        Assert.AreEqual(latest, (await first.ServiceProvider.GetRequiredService<HostTenantPackageQueryService>()
            .GetByIdAsync(initial.Id, token)).Value);
    }

    /// <summary>只在事务委托成功结束后注入故障，保留真实驱动的提交、回滚与连接释放。</summary>
    private sealed class CommitBoundary(ICommandTransaction inner, Func<object?, Task> beforeCommit,
        Func<Task>? afterRollback = null) : ICommandTransaction
    {
        public async Task<T> ExecuteAsync<T>(Func<CancellationToken, Task<T>> action, CancellationToken cancellationToken)
        {
            try
            {
                return await inner.ExecuteAsync(async ct =>
                {
                    var value = await action(ct);
                    await beforeCommit(value);
                    return value;
                }, cancellationToken);
            }
            catch (IOException) when (afterRollback is not null)
            {
                await afterRollback();
                throw;
            }
        }
    }

    private static ServiceProvider BuildServices(DatabaseProvider provider, string connection)
    {
        var configuration = new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string, string?>
        {
            ["Database:Provider"] = provider.ToString(),
            ["Database:MySqlGuidStorageMode"] = MySqlGuidStorageMode.Binary16.ToString(),
            ["Database:ConnectionString"] = connection
        }).Build();
        var tenant = new CurrentTenantAccessor();
        ((ICurrentTenantContextWriter)tenant).SetHost();
        return new ServiceCollection().AddLogging()
            .AddSingleton<ICurrentTenant>(tenant)
            .AddSingleton<IClock, SystemClock>()
            .AddSingleton<IIdGenerator, GuidV7IdGenerator>()
            .AddFullNetDapper(configuration, "Testing")
            .AddScoped<HostTenantPackageQueryService>()
            .AddScoped<HostTenantPackageManagementService>()
            .BuildServiceProvider(validateScopes: true);
    }

    private static MessagingDatabaseFaultProxy CreateProxy(DatabaseProvider provider, string source,
        MessagingDatabaseFaultProxy.ResponseGate gate, out string connection)
    {
        // 连接串只来自隔离库夹具。代理只监听环回地址，关闭写连接池避免误拦其他会话。
        if (provider == DatabaseProvider.PostgreSql)
        {
            var pg = new NpgsqlConnectionStringBuilder(source) { Host = "127.0.0.1", Pooling = false };
            var proxy = new MessagingDatabaseFaultProxy(pg.Port, responseGate: gate);
            pg.Port = proxy.Port;
            connection = pg.ConnectionString;
            return proxy;
        }
        var oracle = new OracleConnectionStringBuilder(source) { Pooling = false };
        var endpoint = new Uri($"tcp://{oracle.DataSource}");
        var listener = new MessagingDatabaseFaultProxy(endpoint.Port, responseGate: gate);
        oracle.DataSource = $"127.0.0.1:{listener.Port}{endpoint.AbsolutePath}";
        connection = oracle.ConnectionString;
        return listener;
    }
}
