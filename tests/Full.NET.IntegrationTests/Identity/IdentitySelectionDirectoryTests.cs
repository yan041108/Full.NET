using Full.NET.Abstractions.Tenancy;
using Full.NET.Data.Abstractions;
using Full.NET.IntegrationTests.Api;
using Full.NET.IntegrationTests.Data;
using Full.NET.Modules.Identity.Contracts;
using Microsoft.Extensions.DependencyInjection;

namespace Full.NET.IntegrationTests.Identity;

/// <summary>在既有提供程序上验证用户目录的长整型偏移和角色目录的有界分页。</summary>
[TestClass]
[DoNotParallelize]
public sealed class IdentitySelectionDirectoryTests
{
    [TestMethod]
    [DataRow(DatabaseProvider.SqlServer)]
    [DataRow(DatabaseProvider.MySql)]
    [DataRow(DatabaseProvider.PostgreSql)]
    [DataRow(DatabaseProvider.Oracle)]
    public async Task Directory_paging_preserves_scope(DatabaseProvider provider)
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
        using var client = factory.CreateClientForHost("acme.localhost");
        var tenant = await IntegrationTestTenantContextHelper.GetCurrentTenantAsync(client, token);
        var userId = Guid.CreateVersion7();
        await factory.CreateHostIdentityAsync("directory-user", [], token, identityId: userId);
        await using var scope = factory.Services.CreateAsyncScope();
        var services = scope.ServiceProvider;
        var context = services.GetRequiredService<ICurrentTenantContextWriter>();
        context.SetHost();
        var hosts = services.GetRequiredService<IHostUserSelectionDirectory>();
        var targets = services.GetRequiredService<IHostTenantUserSelectionDirectory>();
        var roles = services.GetRequiredService<IActiveRoleDirectory>();
        var workflow = services.GetRequiredService<IIdentityRoleMemberDirectory>();
        var first = await hosts.ListActiveHostUsersAsync(1, 1, token);
        Assert.IsNotEmpty(first.Items);
        var last = await hosts.ListActiveHostUsersAsync(int.MaxValue, 100, token);
        Assert.AreEqual(first.Total, last.Total);
        Assert.IsEmpty(last.Items);
        var expected = await targets.ListActiveTenantUsersAsync(tenant.Id, 1, 100, token);
        Assert.IsEmpty((await targets.ListActiveTenantUsersAsync(tenant.Id, int.MaxValue, 100, token)).Items);
        var admins = await targets.ListActiveTenantAdministratorsAsync(tenant.Id, 1, 100, token);
        Assert.IsTrue(admins.Total <= expected.Total);
        await roles.ListActiveRolesAsync(1, 1, token);

        Assert.IsEmpty((await workflow.ListActiveRolesAsync(int.MaxValue, 100, token)).Items);
        context.SetTenant(new TenantContext(tenant.Id, "acme", "Acme"));
        var users = services.GetRequiredService<ITenantUserSelectionDirectory>();
        var members = services.GetRequiredService<ITenantMemberSelectionDirectory>();
        var actual = await users.ListActiveTenantUsersAsync(1, 100, token);
        Assert.AreEqual(expected.Total, actual.Total);
        CollectionAssert.AreEqual(expected.Items.Select(x => x.Id).ToArray(), actual.Items.Select(x => x.Id).ToArray());
        Assert.IsEmpty((await users.ListActiveTenantUsersAsync(int.MaxValue, 100, token)).Items);
        Assert.IsEmpty((await members.ListActiveTenantMembersAsync(int.MaxValue, 100, token)).Items);
        await roles.ListActiveRolesAsync(1, 1, token);
        await VerifyWorkflowMembershipAsync(services, workflow, tenant.Id, userId, token);
        await Assert.ThrowsExactlyAsync<HostContextRequiredException>(() => targets.ListActiveTenantUsersAsync(tenant.Id, 1, 1, token));
    }

    private static async Task VerifyWorkflowMembershipAsync(IServiceProvider services, IIdentityRoleMemberDirectory workflow,
        Guid tenantId, Guid userId, CancellationToken token)
    {
        var commands = services.GetRequiredService<ICommandExecutor>();
        var roleId = Guid.CreateVersion7();
        var now = DateTimeOffset.UtcNow;
        await commands.ExecuteAsync(new SqlStatement("test.directory.role", """
            INSERT INTO fn_identity_role (Id,TenantId,ScopeKey,Code,Name,IsSystem,IsActive,IsSuperAdministrator,CreatedAtUtc)
            VALUES (@RoleId,@TenantId,@ScopeKey,'directory-reader','reader',0,1,0,@CreatedAtUtc)
            """, SqlDataScope.TenantRequired, SqlTenantBinding.CurrentTenantId),
            new { RoleId = roleId, ScopeKey = $"tenant:{tenantId:N}", CreatedAtUtc = now }, token);
        await commands.ExecuteAsync(new SqlStatement("test.directory.assignment", """
            INSERT INTO fn_identity_user_role (UserId,RoleId)
            SELECT @UserId, Id FROM fn_identity_role WHERE Id=@RoleId AND TenantId=@TenantId
            """, SqlDataScope.TenantRequired, SqlTenantBinding.CurrentTenantId),
            new { UserId = userId, RoleId = roleId }, token);

        // 用户已关联角色，只有成员关系生效后才能成为办理人。
        Assert.IsEmpty((await workflow.FindActiveMemberUserIdsByRoleIdsAsync([roleId], 1, token))[roleId]);
        await commands.ExecuteAsync(new SqlStatement("test.directory.membership", """
            INSERT INTO fn_identity_tenant_member (Id,TenantId,UserId,MemberRole,Status,CreatedAtUtc,UpdatedAtUtc)
            VALUES (@Id,@TenantId,@UserId,'Member','Active',@CreatedAtUtc,@UpdatedAtUtc)
            """, SqlDataScope.TenantRequired, SqlTenantBinding.CurrentTenantId),
            new { Id = Guid.CreateVersion7(), UserId = userId, CreatedAtUtc = now, UpdatedAtUtc = now }, token);
        Assert.AreEqual(userId, (await workflow.FindActiveMemberUserIdsByRoleIdsAsync([roleId], 1, token))[roleId].Single());
        Assert.AreEqual(userId, (await workflow.ListActiveMembersOfRolesAsync([roleId], 1, 1, token)).Items.Single().Id);
        Assert.IsTrue(await workflow.IsActiveMemberOfAnyRoleAsync(userId, [roleId], token));
        Assert.AreEqual(userId, (await workflow.FindSelectedActiveMembersByRoleIdsAsync([roleId], [userId], token))[roleId].Single());
        Assert.IsEmpty((await workflow.ListActiveRolesAsync(int.MaxValue, 100, token)).Items);
    }
}
