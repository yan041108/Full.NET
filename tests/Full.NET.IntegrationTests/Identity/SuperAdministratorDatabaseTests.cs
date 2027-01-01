using Full.NET.Abstractions.Messaging;
using Full.NET.Abstractions.Results;
using Full.NET.Abstractions.Tenancy;
using Full.NET.Data.Abstractions;
using Full.NET.IntegrationTests.Api;
using Full.NET.IntegrationTests.Data;
using Full.NET.Modules.Identity.Contracts;
using Full.NET.Modules.Identity.Features.ManageHostUsers;
using Full.NET.Modules.Identity.Features.ManageSuperAdministrators;
using Full.NET.Modules.Identity.Persistence;
using Microsoft.Extensions.DependencyInjection;

namespace Full.NET.IntegrationTests.Identity;

[TestClass]
[DoNotParallelize]
public sealed class SuperAdministratorDatabaseTests
{
    [TestMethod]
    [DataRow(DatabaseProvider.SqlServer)]
    [DataRow(DatabaseProvider.MySql)]
    [DataRow(DatabaseProvider.PostgreSql)]
    [DataRow(DatabaseProvider.Oracle)]
    public async Task Super_administrator_changes_serialize_and_preserve_audit(DatabaseProvider provider)
    {
        using var timeout = new CancellationTokenSource(TimeSpan.FromMinutes(6));
        var token = timeout.Token;
        await using var extra = provider is DatabaseProvider.PostgreSql or DatabaseProvider.Oracle
            ? await AdditionalDatabaseFixture.StartAsync(provider, token)
            : null;
        var connection = provider switch
        {
            DatabaseProvider.SqlServer => await SharedDatabaseFixture.CreateSqlServerDatabaseAsync(),
            DatabaseProvider.MySql => await SharedDatabaseFixture.CreateMySqlDatabaseAsync(),
            _ => extra!.ConnectionString,
        };
        await using var factory = new FullNetApiFactory(provider, connection);
        await factory.InitializeAsync(token, useSchemaTemplate: false);
        await using var setup = factory.Services.CreateAsyncScope();
        var scenario = new SuperAdministratorDatabaseScenario();
        await scenario.SeedAsync(setup.ServiceProvider, token);
        await scenario.VerifyAsync(factory.Services, token);
    }
}

/// <summary>使用独立连接交叉撤销，验证角色、目标账号安全状态和审计一起提交。</summary>
internal sealed class SuperAdministratorDatabaseScenario
{
    private static readonly DateTimeOffset Now = new(2030, 1, 1, 0, 0, 0, TimeSpan.Zero);
    private static readonly SqlStatement CountRevokedSession = new("test.super_administrator.revoked_session",
        "SELECT COUNT(*) FROM fn_identity_refresh_session WHERE Id = @Id AND RevokedAtUtc IS NOT NULL", SqlDataScope.HostOnly);

    private readonly Guid _first = Guid.CreateVersion7();
    private readonly Guid _second = Guid.CreateVersion7();
    private readonly Guid _grantSession = Guid.CreateVersion7();
    private readonly Guid _revokeSession = Guid.CreateVersion7();
    private const string StoredStamp = "fixture-stamp";

    internal async Task SeedAsync(IServiceProvider setup, CancellationToken token)
    {
        var context = (ICurrentTenantContextWriter)setup.GetRequiredService<ICurrentTenant>();
        context.SetHost();
        var commands = setup.GetRequiredService<ICommandExecutor>();
        var query = setup.GetRequiredService<IQueryExecutor>();
        var existing = await query.QuerySingleOrDefaultAsync<IdentityRoleRecord>(IdentitySql.FindRoleByScopeAndCode,
            new { ScopeKey = "host", Code = "host-administrator" }, token);
        var role = existing?.Id ?? Guid.CreateVersion7();
        if (existing is null)
        {
            await commands.ExecuteAsync(IdentitySql.InsertRole, new InsertIdentityRole(
                role, null, "host", "host-administrator", "超级管理员", true, true, true,
                RoleDataScopeKinds.All, Now, null, 1), token);
        }

        await AddUserAsync(_first, "admin-first");
        await commands.ExecuteAsync(IdentitySql.EnsureUserRole, new { UserId = _first, RoleId = role }, token);

        // 隔离库的引导管理员可能已加入租户。用无成员关系的测试账号验证退役的最后一名保护。
        var administrators = setup.GetRequiredService<SuperAdministratorQueryService>();
        foreach (var account in await administrators.ListAsync(token))
            if (account.UserId != _first)
                await commands.ExecuteAsync(IdentitySql.DeleteSuperAdministratorAssignment, new { account.UserId, RoleId = role }, token);

        await AddUserAsync(_second, "admin-second");
        await AddSessionAsync(commands, _grantSession, _second, token);
        Assert.AreEqual(1L, await query.QuerySingleOrDefaultAsync<long>(
            IdentitySql.CountActiveSuperAdministrators, cancellationToken: token));

        Task<int> AddUserAsync(Guid id, string name) => commands.ExecuteAsync(IdentitySql.InsertUser,
            new IdentityUserRecord(id, null, "host", name, name.ToUpperInvariant(), name, "unused", true, 0, null,
                StoredStamp, Now, null, 1), token);
    }

    internal async Task VerifyAsync(IServiceProvider services, CancellationToken token)
    {
        await using var issuer = services.CreateAsyncScope();
        await using var contender = services.CreateAsyncScope();
        var writer = issuer.ServiceProvider;
        var reader = contender.ServiceProvider;
        var context = (ICurrentTenantContextWriter)writer.GetRequiredService<ICurrentTenant>();
        context.SetHost();
        ((ICurrentTenantContextWriter)reader.GetRequiredService<ICurrentTenant>()).SetHost();
        var changes = writer.GetRequiredService<ISuperAdministratorService>();
        var competitor = reader.GetRequiredService<ISuperAdministratorService>();
        var list = writer.GetRequiredService<SuperAdministratorQueryService>();
        var queries = writer.GetRequiredService<IQueryExecutor>();
        var commands = writer.GetRequiredService<ICommandExecutor>();

        var grant = await changes.GrantAsync(_first, _second, token);
        Assert.IsTrue(grant.IsSuccess && grant.Value!.Changed, grant.Error?.Code);
        var grantStamp = await ReadStampAsync();
        Assert.AreNotEqual(StoredStamp, grantStamp);
        Assert.AreEqual(1L, await queries.QuerySingleOrDefaultAsync<long>(CountRevokedSession, new { Id = _grantSession }, token));
        var repeated = await changes.GrantAsync(_first, _second, token);
        Assert.IsTrue(repeated.IsSuccess && !repeated.Value!.Changed, repeated.Error?.Code);
        Assert.AreEqual(grantStamp, await ReadStampAsync());
        var grantAudit = (await list.ListAuditsAsync(200, token)).Single();
        Assert.AreEqual("identity.super_administrator.granted", grantAudit.EventType);
        Assert.AreEqual(_first, grantAudit.ActorUserId);
        Assert.AreEqual(_second, grantAudit.TargetUserId);
        await AddSessionAsync(commands, _revokeSession, _second, token);

        await VerifyConcurrentChangeAsync(ct => competitor.RevokeAsync(_second, _first, ct),
            IdentityErrorCodes.SuperAdministratorOperatorRequired);
        var final = await changes.RevokeAsync(_first, _first, token);
        Assert.AreEqual(IdentityErrorCodes.SuperAdministratorLastRemaining, final.Error?.Code);
        Assert.AreEqual(_first, (await list.ListAsync(token)).Single().UserId);
        Assert.AreNotEqual(grantStamp, await ReadStampAsync());
        Assert.AreEqual(1L, await queries.QuerySingleOrDefaultAsync<long>(CountRevokedSession, new { Id = _revokeSession }, token));

        var audit = await list.ListAuditsAsync(200, token);
        Assert.HasCount(2, audit);
        var last = (await list.ListAuditsAsync(0, token)).Single();
        Assert.AreEqual("identity.super_administrator.revoked", last.EventType);
        Assert.AreEqual(_first, last.ActorUserId);
        Assert.AreEqual(_second, last.TargetUserId);
        Assert.IsTrue(last.Succeeded);

        var users = reader.GetRequiredService<HostUserManagementService>();
        await VerifyConcurrentChangeAsync(ct => users.DisableAsync(_first, ct),
            IdentityErrorCodes.SuperAdministratorLastRemaining, regrant: true);
        await VerifyConcurrentChangeAsync(ct => users.RetireAsync(_first, ct),
            IdentityErrorCodes.SuperAdministratorLastRemaining, regrant: true);
        var remaining = (await list.ListAsync(token)).Single();
        Assert.AreEqual(_first, remaining.UserId);
        Assert.IsTrue(remaining.IsActive);

        context.SetTenant(new TenantContext(Guid.CreateVersion7(), "admin-tenant", "隔离租户"));
        await Assert.ThrowsExactlyAsync<HostContextRequiredException>(() => list.ListAsync(token));
        await Assert.ThrowsExactlyAsync<HostContextRequiredException>(() => list.ListAuditsAsync(10, token));

        async Task VerifyConcurrentChangeAsync<T>(Func<CancellationToken, Task<Result<T>>> compete,
            string expectedCode, bool regrant = false)
        {
            if (regrant)
            {
                var restored = await changes.GrantAsync(_first, _second, token);
                Assert.IsTrue(restored.IsSuccess && restored.Value!.Changed, restored.Error?.Code);
            }

            // 暂缓提交撤销，让独立连接在角色锁释放后重新核对超级管理员状态。
            var started = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
            var pending = await writer.GetRequiredService<ICommandTransaction>().ExecuteAsync(async ct =>
            {
                var revoked = await changes.RevokeAsync(_first, _second, ct);
                Assert.IsTrue(revoked.IsSuccess && revoked.Value!.Changed, revoked.Error?.Code);
                var competing = reader.GetRequiredService<ICommandTransaction>().ExecuteAsync(async readToken =>
                {
                    started.SetResult();
                    return await compete(readToken);
                }, token);
                await Task.WhenAny(started.Task, competing).WaitAsync(TimeSpan.FromSeconds(15), ct);
                await Task.WhenAny(competing, Task.Delay(200, ct));
                return (Competing: competing, CompletedBeforeCommit: competing.IsCompleted);
            }, token);
            var blocked = await pending.Competing.WaitAsync(TimeSpan.FromSeconds(20), token);
            Assert.IsFalse(pending.CompletedBeforeCommit, "竞争事务应等待保护角色锁。");
            Assert.AreEqual(expectedCode, blocked.Error?.Code);
        }

        async Task<string?> ReadStampAsync() => (await queries.QuerySingleOrDefaultAsync<IdentityUserRecord>(
            IdentitySql.FindHostUserById, new { UserId = _second }, token))?.SecurityStamp;
    }

    private static Task<int> AddSessionAsync(ICommandExecutor commands, Guid id, Guid userId, CancellationToken token) =>
        commands.ExecuteAsync(IdentitySql.InsertRefreshSession, new
        {
            Id = id, UserId = userId, FamilyId = id, ClientId = "admin-fixture", TokenHash = id.ToString("N"),
            ExpiresAtUtc = Now.AddDays(1), ConsumedAtUtc = (DateTimeOffset?)null, RevokedAtUtc = (DateTimeOffset?)null,
            ReplacedById = (Guid?)null, ActiveTenantId = (Guid?)null, CreatedAtUtc = Now, Version = 1,
            InteractiveLoginId = (Guid?)null,
        }, token);
}
