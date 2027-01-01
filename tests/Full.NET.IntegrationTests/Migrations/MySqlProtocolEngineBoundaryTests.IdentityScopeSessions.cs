using Dapper;
using Full.NET.Abstractions.Tenancy;
using Full.NET.Data.Abstractions;
using Full.NET.Modules.Identity.Contracts;
using Full.NET.Modules.Identity.Features.ManageHostOnlineSessions;
using Full.NET.Modules.Identity.Features.ManageHostRoles;
using Full.NET.Modules.Identity.Features.OrganizationUnitProjection;
using Microsoft.Extensions.DependencyInjection;
using MySqlConnector;

namespace Full.NET.IntegrationTests.Migrations;

public sealed partial class MySqlProtocolEngineBoundaryTests
{
    [TestMethod]
    [DataRow(false, DisplayName = "TiDB 角色数据范围和在线会话分页")]
    [DataRow(true, DisplayName = "OceanBase 角色数据范围和在线会话分页")]
    public Task Distributed_identity_scope_and_sessions(bool oceanBase) =>
        WithIdentityDatabaseAsync(oceanBase, VerifyIdentityScopeAndSessionsAsync);

    private static async Task VerifyIdentityScopeAndSessionsAsync(MySqlConnection admin,
        MySqlConnectionStringBuilder settings, bool oceanBase, string contentRoot, CancellationToken token)
    {
        settings.UserID = oceanBase ? "scope_app@test" : "scope_app";
        settings.Password = Guid.NewGuid().ToString("N");
        await admin.ExecuteAsync(new CommandDefinition($"""
            CREATE USER 'scope_app'@'%' IDENTIFIED BY '{settings.Password}';
            GRANT SELECT ON fullnet_identity.SchemaVersions TO 'scope_app'@'%';
            GRANT SELECT ON fullnet_identity.fn_uuid_contract_state TO 'scope_app'@'%';
            GRANT SELECT,UPDATE ON fullnet_identity.fn_identity_role TO 'scope_app'@'%';
            GRANT SELECT,INSERT,DELETE ON fullnet_identity.fn_identity_role_data_scope_unit TO 'scope_app'@'%';
            GRANT SELECT ON fullnet_identity.fn_identity_organization_unit_projection TO 'scope_app'@'%';
            GRANT SELECT ON fullnet_identity.fn_identity_user TO 'scope_app'@'%';
            GRANT SELECT ON fullnet_identity.fn_identity_refresh_session TO 'scope_app'@'%';
            GRANT SELECT ON fullnet_identity.fn_identity_oidc_center_session TO 'scope_app'@'%';
            GRANT SELECT ON fullnet_identity.fn_identity_oidc_application_session TO 'scope_app'@'%';
            """, cancellationToken: token));
        if (oceanBase) await admin.ExecuteAsync(new CommandDefinition(
            "GRANT SELECT ON oceanbase.DBA_OB_TENANTS TO 'scope_app'@'%'", cancellationToken: token));

        await using var provider = IdentityDatabaseServices(settings, oceanBase, contentRoot)
            .AddScoped<IOrganizationUnitProjectionDirectory, OrganizationUnitProjectionDirectory>()
            .AddScoped<HostRoleDataScopeService>()
            .AddScoped<HostOnlineSessionQueryService>()
            .BuildServiceProvider();
        await using var scope = provider.CreateAsyncScope();
        var services = scope.ServiceProvider;
        var context = (ICurrentTenantContextWriter)services.GetRequiredService<ICurrentTenant>();
        context.SetHost();
        var tenant = Guid.CreateVersion7();
        var role = Guid.CreateVersion7();
        await VerifyRoleScopeAsync(admin, services, tenant, role, token);
        var sessions = services.GetRequiredService<HostOnlineSessionQueryService>();
        await VerifySessionPagesAsync(admin, sessions, tenant, token);

        context.SetTenant(new TenantContext(tenant, "tenant", "测试租户"));
        var scopes = services.GetRequiredService<HostRoleDataScopeService>();
        await Assert.ThrowsExactlyAsync<HostContextRequiredException>(() => scopes.GetAsync(role, token));
        await Assert.ThrowsExactlyAsync<HostContextRequiredException>(() =>
            scopes.UpdateAsync(role, new(RoleDataScopeKinds.All, [], 4), token));
        await Assert.ThrowsExactlyAsync<HostContextRequiredException>(() =>
            sessions.ListAsync(1, 10, null, null, null, null, token));
    }

    private static async Task VerifyRoleScopeAsync(MySqlConnection admin, IServiceProvider services,
        Guid tenant, Guid role, CancellationToken token)
    {
        var other = Guid.CreateVersion7();
        var systemRole = Guid.CreateVersion7();
        var ids = Enumerable.Range(0, 100).Select(_ => Guid.CreateVersion7()).ToArray();
        await admin.ExecuteAsync(new CommandDefinition("""
            INSERT INTO fn_identity_role (Id,ScopeKey,Code,Name,IsSystem,IsActive,CreatedAtUtc)
            VALUES (@role,'host','reader','查看',0,1,UTC_TIMESTAMP()),(@systemRole,'host','system','系统',1,1,UTC_TIMESTAMP())
            """, new { role, systemRole }, cancellationToken: token));
        await admin.ExecuteAsync(new CommandDefinition("""
            INSERT INTO fn_identity_organization_unit_projection
                (TenantId,UnitId,Name,IsActive,SourceVersion,SourceUpdatedAtUtc,ProjectedAtUtc)
            VALUES (@TenantId,@UnitId,'部门',1,1,UTC_TIMESTAMP(),UTC_TIMESTAMP())
            """, ids.Select(id => new { TenantId = tenant, UnitId = id })
                .Append(new { TenantId = other, UnitId = ids[^1] }).ToArray(), cancellationToken: token));
        var service = services.GetRequiredService<HostRoleDataScopeService>();
        var initial = new UpdateHostRoleDataScopeRequest(RoleDataScopeKinds.Custom, [ids[0], ids[0]], 1, tenant);
        Assert.AreEqual(IdentityErrorCodes.RoleSystemLocked,
            (await service.UpdateAsync(systemRole, initial, token)).Error?.Code);
        Assert.AreEqual(IdentityErrorCodes.DataScopeUnitNotFound,
            (await service.UpdateAsync(role, initial with { TenantId = other }, token)).Error?.Code);
        Assert.IsFalse((await service.UpdateAsync(role, initial with { UnitIds = [.. ids, ids[0]] }, token)).IsSuccess);
        Assert.AreEqual(ids[0], (await service.UpdateAsync(role, initial, token)).Value!.UnitIds.Single());
        var allUnits = initial with { UnitIds = ids, Version = 2 };
        Assert.AreEqual(IdentityErrorCodes.ProfileVersionConflict, (await service.UpdateAsync(role, initial, token)).Error?.Code);
        var updated = (await service.UpdateAsync(role, allUnits, token)).Value!;
        CollectionAssert.AreEquivalent(ids, updated.UnitIds.ToArray());
        Assert.AreEqual(3, updated.Version);

        // 预校验完成后独立连接停用一项。另一租户的同标识投影不能补足缺失项。
        var race = ActivatorUtilities.CreateInstance<HostRoleDataScopeService>(services,
            new DeactivatingDirectory(services.GetRequiredService<IOrganizationUnitProjectionDirectory>(), admin, ids[^1]));
        var change = initial with { UnitIds = [ids[1], ids[^1]], Version = 3 };
        Assert.AreEqual(IdentityErrorCodes.DataScopeUnitNotFound, (await race.UpdateAsync(role, change, token)).Error?.Code);
        var after = (await service.GetAsync(role, token)).Value!;
        Assert.AreEqual(3, after.Version);
        CollectionAssert.AreEquivalent(ids, after.UnitIds.ToArray());
        var cleared = (await service.UpdateAsync(role, new(RoleDataScopeKinds.All, [], 3), token)).Value!;
        Assert.AreEqual(4, cleared.Version);
        Assert.AreEqual(RoleDataScopeKinds.All, cleared.DataScopeKind);
        Assert.HasCount(0, cleared.UnitIds);
    }

    private sealed class DeactivatingDirectory(IOrganizationUnitProjectionDirectory inner,
        MySqlConnection admin, Guid unit) : IOrganizationUnitProjectionDirectory
    {
        public async Task<IReadOnlyDictionary<Guid, OrganizationUnitProjectionEntry>> FindActiveUnitsAsync(
            Guid tenantId, IReadOnlyCollection<Guid> unitIds, CancellationToken cancellationToken = default)
        {
            var result = await inner.FindActiveUnitsAsync(tenantId, unitIds, cancellationToken);
            Assert.AreEqual(unitIds.Count, result.Count);
            Assert.AreEqual(1, await admin.ExecuteAsync(new CommandDefinition("""
                UPDATE fn_identity_organization_unit_projection SET IsActive=0,SourceVersion=SourceVersion+1
                WHERE TenantId=@tenantId AND UnitId=@unit
                """, new { tenantId, unit }, cancellationToken: cancellationToken)));
            return result;
        }

        public Task<OrganizationUnitProjectionEntry?> FindActiveUnitAsync(Guid tenantId, Guid unitId,
            CancellationToken cancellationToken = default) => inner.FindActiveUnitAsync(tenantId, unitId, cancellationToken);
    }

    private static async Task VerifySessionPagesAsync(MySqlConnection admin, HostOnlineSessionQueryService service,
        Guid tenant, CancellationToken token)
    {
        var user = Guid.CreateVersion7();
        var foreignUser = Guid.CreateVersion7();
        var refresh = Guid.CreateVersion7();
        var app = Guid.CreateVersion7();
        var center = Guid.CreateVersion7();
        var application = Guid.CreateVersion7();
        var now = DateTimeOffset.UtcNow;
        await admin.ExecuteAsync(new CommandDefinition("""
            INSERT INTO fn_identity_user
                (Id,ScopeKey,TenantId,Username,NormalizedUsername,DisplayName,PasswordHash,IsActive,SecurityStamp,CreatedAtUtc)
            VALUES (@user,'host',NULL,'reader','READER','平台','unused',1,'host',@start),
                   (@foreignUser,@scope,@tenant,'reader','READER','租户','unused',1,'other',@start);
            INSERT INTO fn_identity_refresh_session
                (Id,UserId,FamilyId,ClientId,TokenHash,CreatedAtUtc,ExpiresAtUtc,ConsumedAtUtc,RevokedAtUtc)
            VALUES (@refresh,@user,@family,'browser','a',@start,@end,NULL,NULL),
                   (@consumed,@user,@family,'browser','b',@start,@end,@start,NULL),
                   (@revoked,@user,@family,'browser','c',@start,@end,NULL,@start),
                   (@expired,@user,@family,'browser','d',@start,@start,NULL,NULL),
                   (@foreignSession,@foreignUser,@otherFamily,'browser','e',@start,@end,NULL,NULL);
            INSERT INTO fn_identity_oidc_application (Id,ClientId,CreatedAtUtc,UpdatedAtUtc)
            VALUES (@application,'portal',@start,@start);
            INSERT INTO fn_identity_oidc_center_session (Id,UserId,SecurityStamp,CreatedAtUtc,ExpiresAtUtc,UpdatedAtUtc)
            VALUES (@center,@user,'host',@start,@end,@start);
            INSERT INTO fn_identity_oidc_application_session
                (Id,CenterSessionId,OidcApplicationId,ClientId,UserId,ActorScope,EffectiveScope,ActiveTenantId,
                 CreatedAtUtc,ExpiresAtUtc,UpdatedAtUtc)
            VALUES (@app,@center,@application,'portal',@user,'host',@scope,@tenant,@recent,@end,@recent);
            """, new
        {
            user, foreignUser, tenant, scope = $"tenant:{tenant:N}", refresh, app, center, application,
            family = Guid.CreateVersion7(), otherFamily = Guid.CreateVersion7(), consumed = Guid.CreateVersion7(),
            revoked = Guid.CreateVersion7(), expired = Guid.CreateVersion7(), foreignSession = Guid.CreateVersion7(),
            start = now.UtcDateTime.AddHours(-3), recent = now.UtcDateTime.AddMinutes(-10), end = now.UtcDateTime.AddDays(1),
        }, cancellationToken: token));
        var first = (await service.ListAsync(1, 1, " ead ", null, null, null, token)).Value!;
        Assert.AreEqual(2L, first.Total);
        Assert.AreEqual(app, first.Items.Single().Id);
        Assert.AreEqual(tenant, first.Items.Single().ActiveTenantId);
        Assert.AreEqual(refresh, (await service.ListAsync(2, 1, null, user, null, null, token)).Value!.Items.Single().Id);
        var recent = (await service.ListAsync(1, 10, null, null, now.AddHours(-1), now, token)).Value!;
        Assert.AreEqual(1L, recent.Total);
        Assert.AreEqual(app, recent.Items.Single().Id);
        Assert.AreEqual(0L, (await service.ListAsync(1, 10, null, foreignUser, null, null, token)).Value!.Total);
        var empty = (await service.ListAsync(int.MaxValue, 100, null, null, null, null, token)).Value!;
        Assert.AreEqual(2L, empty.Total);
        Assert.HasCount(0, empty.Items);
        Assert.AreEqual(IdentityErrorCodes.OnlineSessionContainsTimeRangeExceeded,
            (await service.ListAsync(1, 10, "reader", null, now.AddDays(-91), now, token)).Error?.Code);
        await admin.ExecuteAsync(new CommandDefinition(
            "UPDATE fn_identity_oidc_center_session SET RevokedAtUtc=UTC_TIMESTAMP() WHERE Id=@center",
            new { center }, cancellationToken: token));
        var remaining = (await service.ListAsync(1, 10, null, null, null, null, token)).Value!;
        Assert.AreEqual(1L, remaining.Total);
        Assert.AreEqual(refresh, remaining.Items.Single().Id);
    }
}
