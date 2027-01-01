using System.Diagnostics;
using System.Text;
using System.Text.Json;
using Full.NET.Abstractions.Tenancy;
using Full.NET.Data.Abstractions;
using Full.NET.Data.Dapper;
using Full.NET.IntegrationTests.Api;
using Full.NET.IntegrationTests.Migrations;
using Full.NET.Migrations.DbUp;
using Full.NET.Modules.Notifications.Contracts;
using Full.NET.Modules.Notifications.Features;
using Full.NET.Modules.Notifications.Features.ManageMyInboxMessages;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;

namespace Full.NET.IntegrationTests.Notifications;

/// <summary>仅向测试套件创建的空库写入合成站内信，验证真实执行器的深页和同时间排序。</summary>
[TestClass]
[DoNotParallelize]
public sealed class InboxCursorScaleTests
{
    private const int BatchSize = 100;
    private static readonly SqlStatement Seed = new("fixture.inbox.seed",
        """
        INSERT INTO fn_notifications_inbox_message
            (Id, TenantId, RecipientUserId, Title, Content, Status, ReadAtUtc, CreatedAtUtc,
             CreatedByUserId, ScopeKey, TenantScopeKey, IntentId)
        VALUES
        """ + " " + string.Join(", ", Enumerable.Range(0, BatchSize).Select(i =>
            $"(@i{i}, @t{i}, @u{i}, @h{i}, @c{i}, @s{i}, @r{i}, @a{i}, NULL, 'tenant', @k{i}, NULL)")),
        SqlDataScope.HostOnly);

    [TestMethod]
    [DataRow(DatabaseProvider.SqlServer, "hot")]
    [DataRow(DatabaseProvider.MySql, "hot")]
    [DataRow(DatabaseProvider.SqlServer, "uniform")]
    [DataRow(DatabaseProvider.MySql, "uniform")]
    public async Task Recipient_cursor_matches_every_row_and_last_offset_page(DatabaseProvider provider, string distribution)
    {
        // 只清理本用例成功创建的隔离库，计时包括故障退出时的清理。
        var owner = new OwnedTestDatabases();
        try
        {
            await VerifyAsync(owner, provider, distribution);
        }
        finally
        {
            var start = Stopwatch.GetTimestamp();
            await owner.CleanupAsync();
            Console.WriteLine($"INBOX {provider} {distribution} cleanupMs={Stopwatch.GetElapsedTime(start).TotalMilliseconds:F1}");
        }
    }

    private static async Task VerifyAsync(OwnedTestDatabases owner, DatabaseProvider provider, string distribution)
    {
        // 日常回归只处理首千行。S 档必须显式选择，不能将日常运行计入大表回执。
        var level = Environment.GetEnvironmentVariable("FULLNET_INBOX_SCALE") ?? "smoke";
        var count = level switch { "smoke" => 1000, "S" => 100_000, _ => throw new InvalidOperationException() };
        using var deadline = new CancellationTokenSource(TimeSpan.FromMinutes(8));
        var token = deadline.Token;
        var connection = provider == DatabaseProvider.SqlServer
            ? await SharedDatabaseFixture.CreateSqlServerDatabaseAsync(owner)
            : await SharedDatabaseFixture.CreateMySqlDatabaseAsync(owner);
        var options = new DatabaseOptions
        {
            Provider = provider, ConnectionString = connection, MySqlGuidStorageMode = MySqlGuidStorageMode.Binary16,
            CommandTimeoutSeconds = 180
        };
        var runner = new DbUpMigrationRunner(Options.Create(options), NullLoggerFactory.Instance,
            MigrationContractOptionFactory.UuidOptions(), MigrationContractOptionFactory.NamingOptions());
        await runner.MigrateAsync(token);
        await InboxCursorIndexRecovery.VerifyAsync(provider, connection, token);
        var config = new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string, string?>
        {
            ["Database:Provider"] = provider.ToString(), ["Database:ConnectionString"] = connection,
            ["Database:MySqlGuidStorageMode"] = "Binary16"
        }).Build();
        await using var root = new ServiceCollection().AddLogging().AddSingleton<IConfiguration>(config)
            .AddScoped<CurrentTenantAccessor>().AddScoped<ICurrentTenant>(sp => sp.GetRequiredService<CurrentTenantAccessor>())
            .AddScoped<MyInboxQueryService>().AddFullNetDapper(config, "Testing").BuildServiceProvider();
        await using var scope = root.CreateAsyncScope();
        var context = scope.ServiceProvider.GetRequiredService<CurrentTenantAccessor>();
        context.SetHost();
        var started = Stopwatch.GetTimestamp();
        var (tenant, user) = await LoadAsync(scope.ServiceProvider.GetRequiredService<ICommandExecutor>(),
            level, distribution, count, token);
        var loadMs = Stopwatch.GetElapsedTime(started).TotalMilliseconds;
        context.SetTenant(new(tenant, "fixture", "Fixture"));
        var inbox = scope.ServiceProvider.GetRequiredService<MyInboxQueryService>();
        var pageSize = distribution == "hot" ? BatchSize : 8;
        var total = distribution == "hot" ? count * 4 / 5 : (count + 3199) / 3200;
        var pageCount = (total + pageSize - 1) / pageSize;
        started = Stopwatch.GetTimestamp();
        var last = await inbox.ListAsync(user, pageCount, pageSize, cancellationToken: token);
        var offsetMs = Stopwatch.GetElapsedTime(started).TotalMilliseconds;
        Assert.IsTrue(last.IsSuccess);
        Assert.AreEqual((long)total, last.Value!.Total);
        Assert.AreEqual(total - (pageCount - 1) * pageSize, last.Value.Items.Count);

        string? cursor = null;
        string? firstCursor = null;
        InboxMessageResponse? boundary = null;
        using var expected = ExpectedIds(count, distribution).GetEnumerator();
        var elapsed = new List<double>(pageCount);
        for (var pageNumber = 1; pageNumber <= pageCount; pageNumber++)
        {
            started = Stopwatch.GetTimestamp();
            var page = await inbox.ListCursorAsync(user, pageSize, cursor, new InboxMessageListFilter(), token);
            elapsed.Add(Stopwatch.GetElapsedTime(started).TotalMilliseconds);
            Assert.IsTrue(page.IsSuccess);
            var items = page.Value!.Items;
            Assert.AreEqual(Math.Min(pageSize, total - (pageNumber - 1) * pageSize), items.Count);
            foreach (var item in items)
            {
                Assert.IsTrue(expected.MoveNext());
                Assert.AreEqual(expected.Current, item.Id);
            }
            if (pageNumber == pageCount - 1) boundary = items[^1];
            if (pageNumber == pageCount)
                CollectionAssert.AreEqual(last.Value.Items.Select(x => x.Id).ToArray(), items.Select(x => x.Id).ToArray());
            cursor = page.Value.NextCursor;
            firstCursor ??= cursor;
            Assert.AreEqual(pageNumber < pageCount, page.Value.HasMore);
            Assert.AreEqual(page.Value.HasMore, cursor is not null);
        }
        Assert.IsFalse(expected.MoveNext());
        context.SetTenant(new(Guid.CreateVersion7(), "other", "Other"));
        if (pageCount > 1)
        {
            Assert.IsNotNull(firstCursor);
            var other = await inbox.ListCursorAsync(user, pageSize, firstCursor, new InboxMessageListFilter(), token);
            Assert.IsFalse(other.IsSuccess);
        }
        var empty = await inbox.ListAsync(user, 1, pageSize, cancellationToken: token);
        Assert.IsTrue(empty.IsSuccess);
        Assert.AreEqual(0L, empty.Value!.Total);
        var sorted = elapsed.Order().ToArray();
        double Percentile(double q) => sorted[(int)Math.Ceiling(q * pageCount) - 1];
        Console.WriteLine($"INBOX {provider} {distribution} {level} rows={count} recipient={total} pages={pageCount} " +
            $"loadMs={loadMs:F1} offsetWithCountMs={offsetMs:F2} firstMs={elapsed[0]:F2} lastMs={elapsed[^1]:F2} " +
            $"cursorMs={elapsed.Sum():F2} p95Ms={Percentile(.95):F2} p99Ms={Percentile(.99):F2}");
        if (level == "S")
        {
            Assert.IsNotNull(boundary);
            await InboxScaleQueryEvidence.MeasureAsync(provider, connection, distribution, tenant, user,
                pageSize, total, boundary, token);
        }
    }

    // 独立按时间块倒序、块内序号升序推导预期，不从写入结果回读或保存整表 ID。
    // 均匀分布的第一个收件人每 100 个租户、32 个收件人重复一次。
    private static IEnumerable<Guid> ExpectedIds(int count, string distribution)
    {
        var epoch = new DateTimeOffset(2026, 1, 1, 0, 0, 0, TimeSpan.Zero).ToUnixTimeMilliseconds();
        for (var block = (count - 1) / 256; block >= 0; block--)
        {
            for (var i = block * 256; i < Math.Min(count, (block + 1) * 256); i++)
            {
                if (distribution == "hot" ? i % 10 >= 8 : i % 3200 != 0) continue;
                yield return Guid.ParseExact($"{epoch + block * 1000L:x12}70008000{i + 1:x12}", "N");
            }
        }
    }

    // 夹具进程只接收档位与分布，按管道背压生成数据，不接收连接配置或真实账号。
    private static async Task<(Guid Tenant, Guid User)> LoadAsync(
        ICommandExecutor writer, string level, string distribution, int count, CancellationToken token)
    {
        var start = new ProcessStartInfo("node")
        {
            ArgumentList = { Path.Combine(FullNetApiFactory.FindRepositoryRoot(), "eng", "load", "stream-inbox-fixture.mjs"), level, distribution },
            CreateNoWindow = true, RedirectStandardOutput = true, StandardOutputEncoding = Encoding.UTF8,
            UseShellExecute = false
        };
        using var source = Process.Start(start) ?? throw new InvalidOperationException();
        Guid tenant = default, user = default;
        var inserted = 0;
        using var output = source.StandardOutput;
        while (await output.ReadLineAsync(token) is { } line)
        {
            using var json = JsonDocument.Parse(line);
            Assert.AreEqual(BatchSize, json.RootElement.GetArrayLength());
            var values = new Dictionary<string, object?>();
            var i = 0;
            foreach (var row in json.RootElement.EnumerateArray())
            {
                var id = row.GetProperty("id").GetGuid();
                var owner = row.GetProperty("tenantId").GetGuid();
                var actor = row.GetProperty("recipientUserId").GetGuid();
                var time = row.GetProperty("createdAtUtc").GetDateTime();
                var status = row.GetProperty("status").GetString();
                if (inserted == 0 && i == 0) (tenant, user) = (owner, actor);
                values[$"i{i}"] = id;
                values[$"t{i}"] = owner;
                values[$"u{i}"] = actor;
                values[$"h{i}"] = row.GetProperty("title").GetString();
                values[$"c{i}"] = row.GetProperty("content").GetString();
                values[$"s{i}"] = status;
                values[$"r{i}"] = status == InboxMessageStatuses.Read ? time : null;
                values[$"a{i}"] = time;
                values[$"k{i}"] = NotificationInboxScope.FromTrustedTenantId(owner).TenantScopeKey;
                i++;
            }
            Assert.AreEqual(BatchSize, await writer.ExecuteAsync(Seed, values, token));
            inserted += BatchSize;
        }
        await source.WaitForExitAsync(token);
        Assert.AreEqual(0, source.ExitCode);
        Assert.AreEqual(count, inserted);
        return (tenant, user);
    }
}
