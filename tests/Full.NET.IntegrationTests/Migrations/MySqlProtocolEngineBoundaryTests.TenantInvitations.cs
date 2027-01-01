using Dapper;
using Full.NET.Abstractions.Tenancy;
using Full.NET.IntegrationTests.Identity;
using Full.NET.Modules.Identity.Features.ManageTenantMembers;
using Full.NET.Modules.Tenancy.Persistence;
using Microsoft.Extensions.DependencyInjection;
using MySqlConnector;

namespace Full.NET.IntegrationTests.Migrations;

public sealed partial class MySqlProtocolEngineBoundaryTests
{
    [TestMethod]
    [DataRow(false, DisplayName = "TiDB 租户成员、邀请管理和本人邀请分页")]
    [DataRow(true, DisplayName = "OceanBase 租户成员、邀请管理和本人邀请分页")]
    public Task Distributed_tenant_invitations(bool oceanBase) =>
        WithIdentityDatabaseAsync(oceanBase, VerifyTenantInvitationsAsync, includeTenantDirectory: true);

    private static async Task VerifyTenantInvitationsAsync(MySqlConnection admin, MySqlConnectionStringBuilder settings,
        bool oceanBase, string contentRoot, CancellationToken token)
    {
        var scenario = new TenantInvitationQueryScenario();
        await using (var writer = IdentityDatabaseServices(settings, oceanBase, contentRoot).BuildServiceProvider())
        await using (var seed = writer.CreateAsyncScope())
        {
            await scenario.SeedAsync(seed.ServiceProvider, token);
        }

        settings.UserID = oceanBase ? "invitation_reader@test" : "invitation_reader";
        settings.Password = Guid.NewGuid().ToString("N");
        await admin.ExecuteAsync(new CommandDefinition($"""
            CREATE USER 'invitation_reader'@'%' IDENTIFIED BY '{settings.Password}';
            GRANT SELECT ON fullnet_identity.SchemaVersions TO 'invitation_reader'@'%';
            GRANT SELECT ON fullnet_identity.fn_uuid_contract_state TO 'invitation_reader'@'%';
            GRANT SELECT ON fullnet_identity.fn_identity_user TO 'invitation_reader'@'%';
            GRANT SELECT ON fullnet_identity.fn_identity_tenant_member TO 'invitation_reader'@'%';
            GRANT SELECT ON fullnet_identity.fn_identity_tenant_invitation TO 'invitation_reader'@'%';
            GRANT SELECT ON fullnet_identity.fn_tenancy_tenant TO 'invitation_reader'@'%';
            """, cancellationToken: token));
        if (oceanBase) await admin.ExecuteAsync(new CommandDefinition(
            "GRANT SELECT ON oceanbase.DBA_OB_TENANTS TO 'invitation_reader'@'%'", cancellationToken: token));

        await using var reader = IdentityDatabaseServices(settings, oceanBase, contentRoot)
            .AddScoped<IActiveTenantContextResolver, TenantResolver>()
            .AddScoped<TenantMembershipQueryService>()
            .BuildServiceProvider();
        await using var scope = reader.CreateAsyncScope();
        await scenario.VerifyAsync(scope.ServiceProvider, token);
    }
}
