using Dapper;
using Full.NET.Abstractions.Tenancy;
using Full.NET.Data.Abstractions;
using Full.NET.Modules.Identity.Contracts;
using Full.NET.Modules.Identity.Features.ManageHostRoles;
using Full.NET.Modules.Identity.Features.ManageHostUsers;
using Full.NET.Modules.Identity.Persistence;
using Microsoft.Extensions.DependencyInjection;
using MySqlConnector;

namespace Full.NET.IntegrationTests.Migrations;

public sealed partial class MySqlProtocolEngineBoundaryTests
{
    [TestMethod]
    [DataRow(false, DisplayName = "TiDB 角色成员替换、授权竞争和会话撤销")]
    [DataRow(true, DisplayName = "OceanBase 角色成员替换、授权竞争和会话撤销")]
    public Task Distributed_identity_role_members(bool oceanBase) =>
        WithIdentityDatabaseAsync(oceanBase, VerifyIdentityRoleMembersAsync);

    private static async Task VerifyIdentityRoleMembersAsync(MySqlConnection admin, MySqlConnectionStringBuilder settings,
        bool oceanBase, string contentRoot, CancellationToken token)
    {
        settings.UserID = oceanBase ? "role_editor@test" : "role_editor";
        settings.Password = Guid.NewGuid().ToString("N");
        await admin.ExecuteAsync(new CommandDefinition($"""
            CREATE USER 'role_editor'@'%' IDENTIFIED BY '{settings.Password}';
            GRANT SELECT ON fullnet_identity.SchemaVersions TO 'role_editor'@'%';
            GRANT SELECT ON fullnet_identity.fn_uuid_contract_state TO 'role_editor'@'%';
            GRANT SELECT,UPDATE ON fullnet_identity.fn_identity_role TO 'role_editor'@'%';
            GRANT SELECT,UPDATE ON fullnet_identity.fn_identity_user TO 'role_editor'@'%';
            GRANT SELECT,INSERT,DELETE ON fullnet_identity.fn_identity_user_role TO 'role_editor'@'%';
            GRANT SELECT,UPDATE ON fullnet_identity.fn_identity_refresh_session TO 'role_editor'@'%';
            """, cancellationToken: token));
        if (oceanBase) await admin.ExecuteAsync(new CommandDefinition(
            "GRANT SELECT ON oceanbase.DBA_OB_TENANTS TO 'role_editor'@'%'", cancellationToken: token));

        await using var provider = IdentityDatabaseServices(settings, oceanBase, contentRoot)
            .AddScoped<HostRoleMembersService>()
            .AddScoped<HostUserRolesService>()
            .BuildServiceProvider();
        await using var scope = provider.CreateAsyncScope();
        var services = scope.ServiceProvider;
        var context = (ICurrentTenantContextWriter)services.GetRequiredService<ICurrentTenant>();
        context.SetHost();
        var members = services.GetRequiredService<HostRoleMembersService>();
        var grants = services.GetRequiredService<HostUserRolesService>();
        var role = Guid.CreateVersion7();
        var tenant = Guid.CreateVersion7();
        var foreignUser = Guid.CreateVersion7();
        var users = Enumerable.Range(0, 1001).Select(i => new
        {
            Id = Guid.CreateVersion7(), Name = $"member{i:D4}", SessionId = Guid.CreateVersion7(),
            FamilyId = Guid.CreateVersion7(), TokenHash = i.ToString("D64", System.Globalization.CultureInfo.InvariantCulture),
        }).ToArray();
        var ids = users.Select(u => u.Id).ToArray();
        await admin.ExecuteAsync(new CommandDefinition("""
            INSERT INTO fn_identity_role (Id,ScopeKey,Code,Name,IsSystem,IsActive,CreatedAtUtc)
            VALUES (@role,'host','editor','编辑',0,1,UTC_TIMESTAMP());
            INSERT INTO fn_identity_user
                (Id,ScopeKey,TenantId,Username,NormalizedUsername,DisplayName,PasswordHash,IsActive,SecurityStamp,CreatedAtUtc)
            VALUES (@foreignUser,@scope,@tenant,'member0000','MEMBER0000','租户成员','unused',1,'tenant',UTC_TIMESTAMP());
            """, new { role, foreignUser, tenant, scope = $"tenant:{tenant:N}" }, cancellationToken: token));
        await admin.ExecuteAsync(new CommandDefinition("""
            INSERT INTO fn_identity_user
                (Id,ScopeKey,Username,NormalizedUsername,DisplayName,PasswordHash,IsActive,SecurityStamp,CreatedAtUtc)
            VALUES (@Id,'host',@Name,UPPER(@Name),@Name,'unused',1,'original',UTC_TIMESTAMP());
            INSERT INTO fn_identity_refresh_session
                (Id,UserId,FamilyId,ClientId,TokenHash,ExpiresAtUtc,CreatedAtUtc)
            VALUES (@SessionId,@Id,@FamilyId,'test',@TokenHash,DATE_ADD(UTC_TIMESTAMP(), INTERVAL 1 DAY),UTC_TIMESTAMP());
            """, users, cancellationToken: token));
        Task<long> CountAsync(string sql) => admin.ExecuteScalarAsync<long>(new CommandDefinition(sql, cancellationToken: token));
        Task<long> RoleVersionAsync() => CountAsync("SELECT Version FROM fn_identity_role WHERE Code='editor'");

        Assert.AreEqual(IdentityErrorCodes.UserNotFound,
            (await members.ReplaceAsync(role, new([ids[0], foreignUser], 1), token)).Error?.Code);
        Assert.AreEqual(1L, await RoleVersionAsync());
        // 在第二批撤销已经落库后注入异常，核对同一事务中较早的角色和用户更新也已回滚。
        var failing = ActivatorUtilities.CreateInstance<HostRoleMembersService>(services,
            new FailSecondSessionBatch(services.GetRequiredService<ICommandExecutor>()));
        await Assert.ThrowsExactlyAsync<SessionBatchFailure>(() => failing.ReplaceAsync(role, new(ids, 1), token));
        Assert.AreEqual(1L, await RoleVersionAsync());
        Assert.AreEqual(0L, await CountAsync("SELECT COUNT(*) FROM fn_identity_user_role"));
        Assert.AreEqual(1001L, await CountAsync("SELECT COUNT(*) FROM fn_identity_user WHERE SecurityStamp='original' AND Version=1"));
        Assert.AreEqual(1001L, await CountAsync("SELECT COUNT(*) FROM fn_identity_refresh_session WHERE RevokedAtUtc IS NULL AND Version=1"));

        Assert.AreEqual(2, (await members.ReplaceAsync(role, new(ids, 1), token)).Value!.Version);
        Assert.AreEqual(1001L, await CountAsync("SELECT COUNT(DISTINCT SecurityStamp) FROM fn_identity_user WHERE Version=2 AND CHAR_LENGTH(SecurityStamp)=32"));
        Assert.AreEqual(1001L, await CountAsync("SELECT COUNT(*) FROM fn_identity_refresh_session WHERE RevokedAtUtc IS NOT NULL AND Version=2"));
        Assert.AreEqual(1001L, (await members.ListAsync(role, 11, 100, token)).Value!.Total);
        var filtered = (await members.ListAsync(role, 1, 10, token, [foreignUser, ids[^1]])).Value!;
        Assert.AreEqual(ids[^1], filtered.Items.Single().UserId);

        // 用户侧撤销也要推进角色版本。旧候选页以及旧的用户版本都不得覆盖新结果。
        Assert.AreEqual(3, (await grants.ReplaceAsync(ids[0], new([], 2), token)).Value!.Version);
        Assert.AreEqual(IdentityErrorCodes.ProfileVersionConflict,
            (await members.ReplaceAsync(role, new([], 2), token)).Error?.Code);
        Assert.AreEqual(IdentityErrorCodes.ProfileVersionConflict,
            (await grants.ReplaceAsync(ids[0], new([role], 2), token)).Error?.Code);
        Assert.AreEqual(3L, await RoleVersionAsync());
        Assert.AreEqual(1000L, await CountAsync("SELECT COUNT(*) FROM fn_identity_user_role"));
        Assert.AreEqual(role, (await grants.ReplaceAsync(ids[0], new([role], 3), token)).Value!.RoleIds.Single());

        // 两个作用域独立持有连接。同一版本只允许一次候选保存，未加载的其他成员必须保留。
        async Task<bool> SaveAsync(Guid id)
        {
            await using var attempt = provider.CreateAsyncScope();
            var sp = attempt.ServiceProvider;
            ((ICurrentTenantContextWriter)sp.GetRequiredService<ICurrentTenant>()).SetHost();
            var result = await sp.GetRequiredService<HostRoleMembersService>().ReplaceAsync(role,
                new([], 4) { CandidateUserIds = [id] }, token);
            if (!result.IsSuccess) Assert.AreEqual(IdentityErrorCodes.ProfileVersionConflict, result.Error?.Code);
            return result.IsSuccess;
        }
        var results = await Task.WhenAll(SaveAsync(ids[0]), SaveAsync(ids[1]));
        Assert.AreEqual(1, results.Count(success => success));
        Assert.AreEqual(5L, await RoleVersionAsync());
        Assert.AreEqual(1000L, await CountAsync("SELECT COUNT(*) FROM fn_identity_user_role"));
        Assert.AreEqual(1001L, await CountAsync("SELECT COUNT(*) FROM fn_identity_refresh_session WHERE Version=2"));
        Assert.AreEqual(1L, await CountAsync("SELECT COUNT(*) FROM fn_identity_user WHERE SecurityStamp='tenant' AND Version=1"));
        Assert.IsTrue((await members.ReplaceAsync(role, new([], 5), token)).IsSuccess);
        Assert.AreEqual(0L, await CountAsync("SELECT COUNT(*) FROM fn_identity_user_role"));
        context.SetTenant(new(tenant, "other", "租户"));
        await Assert.ThrowsExactlyAsync<HostContextRequiredException>(() => members.ReplaceAsync(role, new([ids[0]], 6), token));
        Assert.AreEqual(6L, await RoleVersionAsync());
    }

    private sealed class SessionBatchFailure : Exception;

    private sealed class FailSecondSessionBatch(ICommandExecutor inner) : ICommandExecutor
    {
        private int batches;
        public async Task<int> ExecuteAsync(SqlStatement statement, object? parameters = null,
            CancellationToken cancellationToken = default)
        {
            var count = await inner.ExecuteAsync(statement, parameters, cancellationToken);
            if (statement == HostRoleMembersSql.RevokeSessionsDistributed && ++batches == 2)
                throw new SessionBatchFailure();
            return count;
        }
    }
}
