using System.Text;
using Dapper;
using Full.NET.Abstractions.Tenancy;
using Full.NET.Abstractions.Time;
using Full.NET.Data.Abstractions;
using Full.NET.Modules.Identity.Features.QueryAuthenticationEvents;
using Full.NET.Modules.Identity.Persistence;
using Full.NET.Modules.Identity.Retention;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;
using MySqlConnector;

namespace Full.NET.IntegrationTests.Migrations;

public sealed partial class MySqlProtocolEngineBoundaryTests
{
    [TestMethod]
    [DataRow(false, DisplayName = "TiDB 认证事件游标、导出和保留期清理")]
    [DataRow(true, DisplayName = "OceanBase 认证事件游标、导出和保留期清理")]
    public Task Distributed_authentication_events(bool oceanBase) =>
        WithIdentityDatabaseAsync(oceanBase, VerifyAuthenticationEventsAsync);

    private sealed class AuditClock : IClock
    {
        public DateTimeOffset UtcNow { get; } = new(2026, 12, 30, 0, 0, 0, TimeSpan.Zero);
    }

    private static async Task VerifyAuthenticationEventsAsync(MySqlConnection admin,
        MySqlConnectionStringBuilder settings, bool oceanBase, string contentRoot, CancellationToken token)
    {
        var clock = new AuditClock();
        async Task<ServiceProvider> CreateAsync(bool worker)
        {
            var name = worker ? "audit_worker" : "audit_api";
            var permission = worker ? "DELETE" : "INSERT";
            settings.UserID = oceanBase ? name + "@test" : name;
            settings.Password = Guid.NewGuid().ToString("N");
            await admin.ExecuteAsync(new CommandDefinition($"""
                CREATE USER '{name}'@'%' IDENTIFIED BY '{settings.Password}';
                GRANT SELECT ON fullnet_identity.SchemaVersions TO '{name}'@'%';
                GRANT SELECT ON fullnet_identity.fn_uuid_contract_state TO '{name}'@'%';
                GRANT SELECT,{permission} ON fullnet_identity.fn_identity_auth_audit TO '{name}'@'%';
                """, cancellationToken: token));
            if (oceanBase) await admin.ExecuteAsync(new CommandDefinition(
                $"GRANT SELECT ON oceanbase.DBA_OB_TENANTS TO '{name}'@'%'", cancellationToken: token));
            return IdentityDatabaseServices(settings, oceanBase, contentRoot)
                .AddSingleton<IClock>(clock)
                .Configure<AuthenticationEventRetentionOptions>(options =>
                {
                    options.Enabled = true;
                    options.BatchSize = 2;
                    options.MaxBatchesPerRun = 1;
                })
                .AddScoped<AuthenticationEventQueryService>()
                .AddScoped<AuthenticationEventExportService>()
                .AddScoped<AuthenticationEventRetentionRunner>()
                .BuildServiceProvider();
        }

        await using var api = await CreateAsync(false);
        await using var worker = await CreateAsync(true);
        await VerifyAuthEventExportAsync(admin, api, clock.UtcNow, token);
        await VerifyAuthEventRetentionAsync(admin, worker, clock.UtcNow, token);
    }

    private static async Task VerifyAuthEventExportAsync(MySqlConnection admin, IServiceProvider provider,
        DateTimeOffset now, CancellationToken token)
    {
        await using var scope = provider.CreateAsyncScope();
        var services = scope.ServiceProvider;
        var context = (ICurrentTenantContextWriter)services.GetRequiredService<ICurrentTenant>();
        context.SetHost();
        var query = services.GetRequiredService<AuthenticationEventQueryService>();
        var export = services.GetRequiredService<AuthenticationEventExportService>();
        var user = Guid.CreateVersion7();
        var actor = Guid.CreateVersion7();
        var tenant = Guid.CreateVersion7();
        var start = now.AddDays(-1);
        var ids = Enumerable.Range(0, 3).Select(_ => Guid.CreateVersion7()).OrderDescending().ToArray();
        // 前三条发生在左端点的同一微秒，另外三条分别被右端点、用户和成功标记排除。
        await admin.ExecuteAsync(new CommandDefinition("""
            INSERT INTO fn_identity_auth_audit
                (Id,UserId,ContextTenantId,UsernameFingerprint,EventType,ResultCode,Succeeded,
                 OccurredAtUtc,IpAddress,UserAgent,ClientId,CorrelationJson)
            VALUES (@Id,@UserId,@tenant,'secret-fingerprint','login','denied',@Success,
                    @Occurred,'192.0.2.3','private-agent','=client,"test"','{"note":"private-detail"}')
            """, Enumerable.Range(0, 6).Select(i => new
        {
            Id = i < 3 ? ids[i] : Guid.CreateVersion7(), UserId = i == 4 ? actor : user, tenant,
            Success = i == 5, Occurred = (i == 3 ? now : start).UtcDateTime,
        }).ToArray(), cancellationToken: token));
        var first = (await query.ListAsync(1, 2, user, " login ", false, start, now, null, token)).Value!;
        Assert.IsNotNull(first.NextCursor);
        var second = (await query.ListAsync(1, 2, user, "login", false, null, null, first.NextCursor, token)).Value!;
        Assert.IsNull(second.NextCursor);
        CollectionAssert.AreEqual(ids, first.Items.Concat(second.Items).Select(row => row.Id).ToArray());
        Assert.AreEqual(tenant, (await query.GetAsync(ids[0], token))!.ContextTenantId);
        Assert.IsFalse((await query.ListAsync(1, 2, user, "login", true, start, now, first.NextCursor, token)).IsSuccess);
        Assert.IsFalse((await query.ListAsync(1, 2, user, "login", false, start, now.AddSeconds(1), first.NextCursor, token)).IsSuccess);
        var result = await export.ExportAsync(actor, start, now, user, "login", false, token);
        var csv = Encoding.UTF8.GetString(result.Value!);
        var lines = csv.Split("\r\n", StringSplitOptions.RemoveEmptyEntries);
        Assert.HasCount(4, lines);
        for (var i = 0; i < ids.Length; i++)
            StringAssert.StartsWith(lines[i + 1], $"\"{ids[i]:D}\"");
        StringAssert.Contains(csv, "\"'=client,\"\"test\"\"\"");
        foreach (var secret in new[] { "secret-fingerprint", "192.0.2.3", "private-agent", "private-detail" })
            Assert.IsFalse(csv.Contains(secret, StringComparison.Ordinal));

        // 主键由应用生成，分段参数化写入，分别验证恰好达到上限与超出一行。
        async Task InsertRowsAsync(int count)
        {
            foreach (var batch in Enumerable.Range(0, count).Chunk(500))
            {
                var args = new DynamicParameters();
                args.Add("Occurred", start.UtcDateTime);
                var values = new string[batch.Length];
                for (var i = 0; i < batch.Length; i++)
                {
                    args.Add($"Id{i}", Guid.CreateVersion7());
                    values[i] = $"(@Id{i},'','bulk','ok',1,@Occurred)";
                }
                await admin.ExecuteAsync(new CommandDefinition("""
                    INSERT INTO fn_identity_auth_audit (Id,UsernameFingerprint,EventType,ResultCode,Succeeded,OccurredAtUtc)
                    VALUES
                    """ + " " + string.Join(',', values), args, cancellationToken: token));
            }
        }
        await InsertRowsAsync(10_000);
        var full = await export.ExportAsync(actor, start, now, null, "bulk", true, token);
        Assert.AreEqual(10_001, Encoding.UTF8.GetString(full.Value!).Count(c => c == '\n'));
        await InsertRowsAsync(1);
        var oversized = await export.ExportAsync(actor, start, now, null, "bulk", true, token);
        Assert.AreEqual("identity.authentication_events.export_too_large", oversized.Error?.Code);
        Assert.AreEqual(2L, await admin.ExecuteScalarAsync<long>(new CommandDefinition("""
            SELECT COUNT(*) FROM fn_identity_auth_audit
            WHERE EventType='authentication_events.export' AND ActorUserId=@actor AND Succeeded=1
            """, new { actor }, cancellationToken: token)));

        context.SetTenant(new TenantContext(tenant, "tenant", "租户"));
        await Assert.ThrowsExactlyAsync<HostContextRequiredException>(() => query.GetAsync(ids[0], token));
        await Assert.ThrowsExactlyAsync<HostContextRequiredException>(() =>
            query.ListAsync(1, 2, user, null, null, null, null, null, token));
        await Assert.ThrowsExactlyAsync<HostContextRequiredException>(() =>
            export.ExportAsync(actor, start, now, user, null, null, token));
    }

    private static async Task VerifyAuthEventRetentionAsync(MySqlConnection admin, IServiceProvider provider,
        DateTimeOffset now, CancellationToken token)
    {
        var cutoff = now.AddDays(-365).UtcDateTime;
        var rows = Enumerable.Range(0, 9).Select(i => new
        {
            Id = Guid.CreateVersion7(), Occurred = cutoff.AddTicks((i - 7) * 10L),
        }).ToArray();
        await admin.ExecuteAsync(new CommandDefinition("""
            INSERT INTO fn_identity_auth_audit (Id,UsernameFingerprint,EventType,ResultCode,Succeeded,OccurredAtUtc)
            VALUES (@Id,'','retention','ok',1,@Occurred)
            """, rows, cancellationToken: token));

        async Task<Guid[]> RemainingAsync() => (await admin.QueryAsync<Guid>(new CommandDefinition("""
            SELECT Id FROM fn_identity_auth_audit WHERE EventType='retention' ORDER BY OccurredAtUtc, Id
            """, cancellationToken: token))).ToArray();
        async Task<AuthenticationEventRetentionResult> RunAsync(bool fail = false, bool tenant = false)
        {
            await using var scope = provider.CreateAsyncScope();
            var services = scope.ServiceProvider;
            var context = (ICurrentTenantContextWriter)services.GetRequiredService<ICurrentTenant>();
            if (tenant) context.SetTenant(new TenantContext(Guid.CreateVersion7(), "other", "其他租户"));
            else context.SetHost();
            var options = services.GetRequiredService<IOptionsMonitor<AuthenticationEventRetentionOptions>>().CurrentValue;
            var runner = fail
                ? ActivatorUtilities.CreateInstance<AuthenticationEventRetentionRunner>(services,
                    new WrongAuditDeleteCount(services.GetRequiredService<ICommandExecutor>()))
                : services.GetRequiredService<AuthenticationEventRetentionRunner>();
            return await runner.RunOnceAsync(options, token);
        }

        await Assert.ThrowsExactlyAsync<HostContextRequiredException>(() => RunAsync(tenant: true));
        await Assert.ThrowsExactlyAsync<InvalidOperationException>(() => RunAsync(fail: true));
        CollectionAssert.AreEqual(rows.Select(row => row.Id).ToArray(), await RemainingAsync());

        // 另一连接持续持有最旧一行的锁，首批必须绕过它并只删除后续两条。
        await using (var held = await admin.BeginTransactionAsync(token))
        {
            Assert.AreEqual(rows[0].Id, await admin.QuerySingleAsync<Guid>(new CommandDefinition(
                "SELECT Id FROM fn_identity_auth_audit WHERE Id=@Id FOR UPDATE",
                new { rows[0].Id }, held, cancellationToken: token)));
            Assert.AreEqual(new AuthenticationEventRetentionResult(2, 1), await RunAsync());
            await held.RollbackAsync(token);
        }
        CollectionAssert.AreEqual(rows.Where((_, i) => i != 1 && i != 2).Select(row => row.Id).ToArray(), await RemainingAsync());
        var concurrent = await Task.WhenAll(RunAsync(), RunAsync());
        Assert.IsTrue(concurrent.All(item => item == new AuthenticationEventRetentionResult(2, 1)));
        CollectionAssert.AreEqual(rows.Skip(6).Select(row => row.Id).ToArray(), await RemainingAsync());
        Assert.AreEqual(new AuthenticationEventRetentionResult(1, 1), await RunAsync());
        Assert.AreEqual(new AuthenticationEventRetentionResult(0, 1), await RunAsync());
        CollectionAssert.AreEqual(rows.Skip(7).Select(row => row.Id).ToArray(), await RemainingAsync());
    }

    private sealed class WrongAuditDeleteCount(ICommandExecutor inner) : ICommandExecutor
    {
        public async Task<int> ExecuteAsync(SqlStatement statement, object? parameters = null,
            CancellationToken cancellationToken = default)
        {
            Assert.AreSame(AuthenticationEventRetentionSql.DeleteIdsDistributed, statement);
            var count = await inner.ExecuteAsync(statement, parameters, cancellationToken);
            Assert.AreEqual(2, count);
            return count - 1;
        }
    }
}
