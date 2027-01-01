using Dapper;
using Full.NET.IntegrationTests.Identity;
using Full.NET.Modules.Identity.Contracts;
using Full.NET.Modules.Identity.DependencyInjection;
using Full.NET.Modules.Identity.Features.ManageHostUsers;
using Full.NET.Modules.Identity.Features.ManageSuperAdministrators;
using Full.NET.Modules.Identity.Features.ManageTenantOwnership;
using Full.NET.Modules.Identity.Oidc;
using Full.NET.Modules.Identity.Security;
using Microsoft.AspNetCore.Identity;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using MySqlConnector;
using IdentityUser = Full.NET.Modules.Identity.Domain.IdentityUser;

namespace Full.NET.IntegrationTests.Migrations;

public sealed partial class MySqlProtocolEngineBoundaryTests
{
    [TestMethod]
    [DataRow(false, DisplayName = "TiDB 超级管理员变更、最后一名保护和审计")]
    [DataRow(true, DisplayName = "OceanBase 超级管理员变更、最后一名保护和审计")]
    public Task Distributed_super_administrators(bool oceanBase) =>
        WithIdentityDatabaseAsync(oceanBase, VerifySuperAdministratorsAsync, includeSuperAdministrators: true);

    private static async Task VerifySuperAdministratorsAsync(MySqlConnection admin, MySqlConnectionStringBuilder settings,
        bool oceanBase, string contentRoot, CancellationToken token)
    {
        settings.UserID = oceanBase ? "admin_change@test" : "admin_change";
        settings.Password = Guid.NewGuid().ToString("N");
        await admin.ExecuteAsync(new CommandDefinition($"""
            CREATE USER 'admin_change'@'%' IDENTIFIED BY '{settings.Password}';
            GRANT SELECT ON fullnet_identity.SchemaVersions TO 'admin_change'@'%';
            GRANT SELECT ON fullnet_identity.fn_uuid_contract_state TO 'admin_change'@'%';
            GRANT SELECT, INSERT, UPDATE ON fullnet_identity.fn_identity_user TO 'admin_change'@'%';
            GRANT SELECT, INSERT, UPDATE ON fullnet_identity.fn_identity_role TO 'admin_change'@'%';
            GRANT SELECT, INSERT, DELETE ON fullnet_identity.fn_identity_user_role TO 'admin_change'@'%';
            GRANT SELECT, INSERT, UPDATE ON fullnet_identity.fn_identity_refresh_session TO 'admin_change'@'%';
            GRANT SELECT ON fullnet_identity.fn_identity_tenant_member TO 'admin_change'@'%';
            GRANT SELECT, INSERT ON fullnet_identity.fn_identity_auth_audit TO 'admin_change'@'%';
            """, cancellationToken: token));
        if (oceanBase) await admin.ExecuteAsync(new CommandDefinition(
            "GRANT SELECT ON oceanbase.DBA_OB_TENANTS TO 'admin_change'@'%'", cancellationToken: token));

        var services = IdentityDatabaseServices(settings, oceanBase, contentRoot);
        services.AddIdentityAuthorization(new ConfigurationBuilder().Build());
        await using var provider = services
            .AddScoped<IPasswordHasher<IdentityUser>, PasswordHasher<IdentityUser>>()
            .AddScoped<AuthenticationSecurityEventWriter>()
            .AddScoped<TenantOwnerAccountGuard>()
            .AddScoped<IIdentityOidcUserAuthorityRevoker, NullIdentityOidcUserAuthorityRevoker>()
            .AddScoped<HostUserManagementService>()
            .AddScoped<ISuperAdministratorService, SuperAdministratorService>()
            .AddScoped<SuperAdministratorQueryService>()
            .BuildServiceProvider();
        await using var setup = provider.CreateAsyncScope();
        var scenario = new SuperAdministratorDatabaseScenario();
        await scenario.SeedAsync(setup.ServiceProvider, token);
        await scenario.VerifyAsync(provider, token);
    }
}
