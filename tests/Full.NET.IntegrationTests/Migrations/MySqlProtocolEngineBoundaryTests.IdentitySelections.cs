using Dapper;
using Full.NET.Abstractions.Tenancy;
using Full.NET.Data.Abstractions;
using Full.NET.Modules.Identity.HostUsers;
using Full.NET.Modules.Identity.Roles;
using Full.NET.Modules.Identity.Workflow;
using Microsoft.Extensions.DependencyInjection;
using MySqlConnector;

namespace Full.NET.IntegrationTests.Migrations;

public sealed partial class MySqlProtocolEngineBoundaryTests
{
    [TestMethod]
    [DataRow(false, DisplayName = "TiDB 平台用户、租户用户、成员与活动角色选择")]
    [DataRow(true, DisplayName = "OceanBase 平台用户、租户用户、成员与活动角色选择")]
    public Task Distributed_identity_selections(bool oceanBase) =>
        WithIdentityDatabaseAsync(oceanBase, VerifyIdentitySelectionsAsync);

    private static async Task VerifyIdentitySelectionsAsync(MySqlConnection admin, MySqlConnectionStringBuilder settings,
        bool oceanBase, string contentRoot, CancellationToken token)
    {
        settings.UserID = oceanBase ? "directory_reader@test" : "directory_reader";
        settings.Password = Guid.NewGuid().ToString("N");
        await admin.ExecuteAsync(new CommandDefinition($"""
            CREATE USER 'directory_reader'@'%' IDENTIFIED BY '{settings.Password}';
            GRANT SELECT ON fullnet_identity.SchemaVersions TO 'directory_reader'@'%';
            GRANT SELECT ON fullnet_identity.fn_uuid_contract_state TO 'directory_reader'@'%';
            GRANT SELECT ON fullnet_identity.fn_identity_user TO 'directory_reader'@'%';
            GRANT SELECT ON fullnet_identity.fn_identity_role TO 'directory_reader'@'%';
            GRANT SELECT ON fullnet_identity.fn_identity_user_role TO 'directory_reader'@'%';
            GRANT SELECT ON fullnet_identity.fn_identity_tenant_member TO 'directory_reader'@'%';
            """, cancellationToken: token));
        if (oceanBase) await admin.ExecuteAsync(new CommandDefinition(
            "GRANT SELECT ON oceanbase.DBA_OB_TENANTS TO 'directory_reader'@'%'", cancellationToken: token));

        await using var provider = IdentityDatabaseServices(settings, oceanBase, contentRoot)
            .AddScoped<HostUserSelectionDirectory>()
            .AddScoped<HostTenantUserSelectionDirectory>()
            .AddScoped<TenantUserSelectionDirectory>()
            .AddScoped<TenantMemberSelectionDirectory>()
            .AddScoped<ActiveRoleDirectory>()
            .AddScoped<WorkflowRoleMemberDirectory>()
            .BuildServiceProvider();
        await using var scope = provider.CreateAsyncScope();
        var services = scope.ServiceProvider;
        var context = (ICurrentTenantContextWriter)services.GetRequiredService<ICurrentTenant>();
        context.SetHost();
        var hosts = services.GetRequiredService<HostUserSelectionDirectory>();
        var targets = services.GetRequiredService<HostTenantUserSelectionDirectory>();
        var users = services.GetRequiredService<TenantUserSelectionDirectory>();
        var members = services.GetRequiredService<TenantMemberSelectionDirectory>();
        var roles = services.GetRequiredService<ActiveRoleDirectory>();
        var workflow = services.GetRequiredService<WorkflowRoleMemberDirectory>();
        var preset = Guid.CreateVersion7();
        var tenant = Guid.CreateVersion7();
        var other = Guid.CreateVersion7();
        var alpha = Guid.CreateVersion7();
        var beta = Guid.CreateVersion7();
        var gamma = Guid.CreateVersion7();
        var dormant = Guid.CreateVersion7();
        var local = Guid.CreateVersion7();
        var foreignUser = Guid.CreateVersion7();
        var hostRole = Guid.CreateVersion7();
        var reader = Guid.CreateVersion7();
        var writer = Guid.CreateVersion7();
        var disabled = Guid.CreateVersion7();
        var foreignRole = Guid.CreateVersion7();
        var membership = Guid.CreateVersion7();

        // 两租户有同名用户和角色。beta 只有停用角色但成员有效，gamma 只在另一租户有效。
        await admin.ExecuteAsync(new CommandDefinition("""
            INSERT INTO fn_identity_user
              (Id,ScopeKey,TenantId,Username,NormalizedUsername,DisplayName,PasswordHash,IsActive,SecurityStamp,CreatedAtUtc,AccountType)
            VALUES (@alpha,'host',NULL,'alpha','ALPHA','甲','unused',1,'a',UTC_TIMESTAMP(),'sys_admin'),
                   (@beta,'host',NULL,'beta','BETA','乙','unused',1,'b',UTC_TIMESTAMP(),'normal_user'),
                   (@gamma,'host',NULL,'gamma','GAMMA','丙','unused',1,'c',UTC_TIMESTAMP(),'normal_user'),
                   (@dormant,'host',NULL,'dormant','DORMANT','停用','unused',0,'d',UTC_TIMESTAMP(),'normal_user'),
                   (@local,@tenantScope,@tenant,'zeta','ZETA','本地','unused',1,'e',UTC_TIMESTAMP(),'normal_user'),
                   (@foreignUser,@otherScope,@other,'zeta','ZETA','外部','unused',1,'f',UTC_TIMESTAMP(),'normal_user');
            INSERT INTO fn_identity_role (Id,ScopeKey,TenantId,Code,Name,IsSystem,IsActive,IsSuperAdministrator,CreatedAtUtc)
            VALUES (@hostRole,'host',NULL,'host-reader','平台',0,1,0,UTC_TIMESTAMP()),
                   (@superRole,'host',NULL,'super','超管',1,1,1,UTC_TIMESTAMP()),
                   (@reader,@tenantScope,@tenant,'reader','读取',0,1,0,UTC_TIMESTAMP()),
                   (@writer,@tenantScope,@tenant,'writer','写入',0,1,0,UTC_TIMESTAMP()),
                   (@preset,@tenantScope,@tenant,'preset','预设',1,1,0,UTC_TIMESTAMP()),
                   (@disabled,@tenantScope,@tenant,'disabled','停用',0,0,0,UTC_TIMESTAMP()),
                   (@foreignRole,@otherScope,@other,'reader','外部',0,1,0,UTC_TIMESTAMP());
            INSERT INTO fn_identity_user_role (UserId,RoleId)
            VALUES (@alpha,@reader),(@alpha,@writer),(@alpha,@hostRole),(@alpha,@superRole),
                   (@beta,@disabled),(@gamma,@foreignRole),(@dormant,@reader);
            INSERT INTO fn_identity_tenant_member (Id,TenantId,UserId,MemberRole,Status,CreatedAtUtc,UpdatedAtUtc)
            VALUES (@membership,@tenant,@alpha,'Member','Active',UTC_TIMESTAMP(),UTC_TIMESTAMP()),
                   (@m2,@tenant,@beta,'Member','Active',UTC_TIMESTAMP(),UTC_TIMESTAMP()),
                   (@m3,@tenant,@gamma,'Member','Suspended',UTC_TIMESTAMP(),UTC_TIMESTAMP()),
                   (@m4,@other,@gamma,'Member','Active',UTC_TIMESTAMP(),UTC_TIMESTAMP()),
                   (@m5,@tenant,@dormant,'Member','Active',UTC_TIMESTAMP(),UTC_TIMESTAMP());
            """, new
        {
            tenant, other, tenantScope = $"tenant:{tenant:N}", otherScope = $"tenant:{other:N}",
            alpha, beta, gamma, dormant, local, foreignUser, hostRole, reader, writer, disabled, foreignRole,
            superRole = Guid.CreateVersion7(), preset, membership,
            m2 = Guid.CreateVersion7(), m3 = Guid.CreateVersion7(), m4 = Guid.CreateVersion7(), m5 = Guid.CreateVersion7(),
        }, cancellationToken: token));

        var hostPage = await hosts.ListActiveHostUsersAsync(2, 1, token);
        Assert.AreEqual(3L, hostPage.Total);
        Assert.AreEqual(beta, hostPage.Items.Single().Id);
        Assert.AreEqual(hostRole, (await roles.ListActiveRolesAsync(1, 10, token)).Items.Single().Id);
        Assert.AreEqual(hostRole, (await roles.ListActiveRoleIdsForUserAsync(alpha, token)).Single());
        Assert.AreEqual(hostRole, (await workflow.ListActiveRolesAsync(1, 10, token)).Items.Single().Id);
        Assert.AreEqual(alpha, (await workflow.ListActiveMembersOfRolesAsync([hostRole, reader], 1, 10, token)).Items.Single().Id);
        var hostMembers = await workflow.FindActiveMemberUserIdsByRoleIdsAsync([hostRole, reader], 1, token);
        Assert.AreEqual(alpha, hostMembers[hostRole].Single());
        Assert.IsFalse(hostMembers.ContainsKey(reader));
        var targetPage = await targets.ListActiveTenantUsersAsync(tenant, 2, 1, token);
        Assert.AreEqual(2L, targetPage.Total);
        Assert.AreEqual(local, targetPage.Items.Single().Id);
        Assert.AreEqual(alpha, (await targets.ListActiveTenantAdministratorsAsync(tenant, 1, 10, token)).Items.Single().Id);
        Assert.IsEmpty((await targets.ListActiveTenantAdministratorsAsync(other, 1, 10, token)).Items);
        Assert.IsEmpty((await hosts.ListActiveHostUsersAsync(int.MaxValue, 100, token)).Items);
        Assert.IsEmpty((await targets.ListActiveTenantUsersAsync(tenant, int.MaxValue, 100, token)).Items);
        await Assert.ThrowsExactlyAsync<TenantContextMissingException>(() => users.ListActiveTenantUsersAsync(1, 1, token));
        await Assert.ThrowsExactlyAsync<TenantContextMissingException>(() => members.ListActiveTenantMembersAsync(1, 1, token));

        context.SetTenant(new TenantContext(tenant, "a", "租户甲"));
        await Assert.ThrowsExactlyAsync<HostContextRequiredException>(() => targets.ListActiveTenantUsersAsync(other, 1, 1, token));
        await Assert.ThrowsExactlyAsync<HostContextRequiredException>(() => targets.ListActiveTenantAdministratorsAsync(tenant, 1, 1, token));
        var userPage = await users.ListActiveTenantUsersAsync(1, 1, token);
        Assert.AreEqual(2L, userPage.Total);
        Assert.AreEqual(alpha, userPage.Items.Single().Id);
        var memberPage = await members.ListActiveTenantMembersAsync(2, 1, token);
        Assert.AreEqual(2L, memberPage.Total);
        Assert.AreEqual(beta, memberPage.Items.Single().Id);
        Assert.IsEmpty((await users.ListActiveTenantUsersAsync(int.MaxValue, 100, token)).Items);
        Assert.IsEmpty((await members.ListActiveTenantMembersAsync(int.MaxValue, 100, token)).Items);
        Guid[] ids = [alpha, beta, gamma, dormant, local, foreignUser];
        CollectionAssert.AreEquivalent(new[] { alpha, local }, (await users.FindActiveTenantUsersAsync(ids, token)).Keys.ToArray());
        CollectionAssert.AreEquivalent(new[] { alpha, beta }, (await members.FindActiveTenantMembersAsync(ids, token)).Keys.ToArray());
        Assert.IsNull(await members.FindActiveTenantMemberAsync(gamma, token));
        Assert.IsTrue(await members.IsCurrentActivationAsync(membership, alpha, 1, token));
        Assert.IsFalse(await members.IsCurrentActivationAsync(membership, alpha, 2, token));
        var rolePage = await roles.ListActiveRolesAsync(2, 1, token);
        Assert.AreEqual(2L, rolePage.Total);
        Assert.AreEqual(writer, rolePage.Items.Single().Id);
        Assert.AreEqual(reader, (await roles.FindActiveRolesAsync([reader, foreignRole, disabled, hostRole], token)).Keys.Single());
        CollectionAssert.AreEquivalent(new[] { reader, writer }, (await roles.ListActiveRoleIdsForUserAsync(alpha, token)).ToArray());
        await Assert.ThrowsExactlyAsync<ArgumentOutOfRangeException>(() => roles.ListActiveRolesAsync(int.MaxValue, 100, token));

        // 模拟残留的系统预设角色关联，所有工作流选择入口都应排除该来源。
        await admin.ExecuteAsync(new CommandDefinition(
            "INSERT INTO fn_identity_user_role (UserId,RoleId) VALUES (@beta,@preset)",
            new { beta, preset }, cancellationToken: token));
        var workflowPage = await workflow.ListActiveRolesAsync(2, 1, token);
        Assert.AreEqual(2L, workflowPage.Total);
        Assert.AreEqual(writer, workflowPage.Items.Single().Id);
        Assert.IsEmpty((await workflow.ListActiveRolesAsync(int.MaxValue, 100, token)).Items);
        Guid[] sources = [reader, writer, preset, disabled, foreignRole];
        var union = await workflow.ListActiveMembersOfRolesAsync(sources, 1, 10, token);
        Assert.AreEqual(1L, union.Total);
        Assert.AreEqual(alpha, union.Items.Single().Id);
        var assignees = await workflow.FindActiveMemberUserIdsByRoleIdsAsync(sources, 1, token);
        CollectionAssert.AreEquivalent(new[] { reader, writer }, assignees.Keys.ToArray());
        Assert.AreEqual(alpha, assignees[reader].Single());
        Assert.IsFalse(await workflow.IsActiveMemberOfAnyRoleAsync(beta, sources, token));
        Assert.IsEmpty(await workflow.FindSelectedActiveMembersByRoleIdsAsync(sources, [beta, gamma], token));

        // 角色关联仍在时，成员失效必须立即撤销可用角色。
        await admin.ExecuteAsync(new CommandDefinition("""
            UPDATE fn_identity_tenant_member SET Status='Suspended',Version=Version+1 WHERE Id=@membership
            """, new { membership }, cancellationToken: token));
        Assert.IsFalse(await members.IsCurrentActivationAsync(membership, alpha, 1, token));
        Assert.IsNull(await members.FindActiveTenantMemberAsync(alpha, token));
        Assert.IsEmpty(await roles.ListActiveRoleIdsForUserAsync(alpha, token));

        Assert.IsEmpty((await workflow.FindActiveMemberUserIdsByRoleIdsAsync([reader], 1, token))[reader]);
        Assert.IsEmpty((await workflow.ListActiveMembersOfRolesAsync(sources, 1, 10, token)).Items);
        Assert.IsFalse(await workflow.IsActiveMemberOfAnyRoleAsync(alpha, sources, token));
        Assert.IsEmpty(await workflow.FindSelectedActiveMembersByRoleIdsAsync(sources, [alpha], token));

        context.SetTenant(new TenantContext(other, "b", "租户乙"));
        Assert.AreEqual(gamma, (await members.ListActiveTenantMembersAsync(1, 10, token)).Items.Single().Id);
        Assert.AreEqual(foreignRole, (await roles.ListActiveRolesAsync(1, 10, token)).Items.Single().Id);
        CollectionAssert.AreEqual(new[] { gamma, foreignUser },
            (await users.ListActiveTenantUsersAsync(1, 10, token)).Items.Select(x => x.Id).ToArray());
    }
}
