using Dapper;
using Full.NET.Abstractions.Tenancy;
using Full.NET.IntegrationTests.Identity;
using Full.NET.Serialization.MemoryPack;
using Microsoft.Extensions.DependencyInjection;
using MySqlConnector;

namespace Full.NET.IntegrationTests.Migrations;

public sealed partial class MySqlProtocolEngineBoundaryTests
{
    [TestMethod]
    [DataRow(false, DisplayName = "TiDB 账号挑战对账、用户单元投影和临时状态清理")]
    [DataRow(true, DisplayName = "OceanBase 账号挑战对账、用户单元投影和临时状态清理")]
    public Task Distributed_identity_background_jobs(bool oceanBase) =>
        WithIdentityDatabaseAsync(oceanBase, VerifyIdentityBackgroundAsync, includeBackgroundJobs: true);

    private static async Task VerifyIdentityBackgroundAsync(MySqlConnection admin, MySqlConnectionStringBuilder settings,
        bool oceanBase, string contentRoot, CancellationToken token)
    {
        settings.UserID = oceanBase ? "identity_background@test" : "identity_background";
        settings.Password = Guid.NewGuid().ToString("N");
        await admin.ExecuteAsync(new CommandDefinition($"""
            CREATE USER 'identity_background'@'%' IDENTIFIED BY '{settings.Password}';
            GRANT SELECT ON fullnet_identity.SchemaVersions TO 'identity_background'@'%';
            GRANT SELECT ON fullnet_identity.fn_uuid_contract_state TO 'identity_background'@'%';
            GRANT SELECT, INSERT, UPDATE ON fullnet_identity.fn_identity_account_challenge TO 'identity_background'@'%';
            GRANT SELECT, INSERT, UPDATE ON fullnet_identity.fn_identity_organization_user_unit_projection TO 'identity_background'@'%';
            GRANT SELECT, INSERT, DELETE ON fullnet_identity.fn_identity_signature_nonce TO 'identity_background'@'%';
            GRANT SELECT, INSERT, DELETE ON fullnet_identity.fn_identity_oauth_authorization_state TO 'identity_background'@'%';
            """, cancellationToken: token));
        if (oceanBase) await admin.ExecuteAsync(new CommandDefinition(
            "GRANT SELECT ON oceanbase.DBA_OB_TENANTS TO 'identity_background'@'%'", cancellationToken: token));

        await using var reader = IdentityDatabaseServices(settings, oceanBase, contentRoot)
            .AddFullNetMemoryPack()
            .AddScoped<ICurrentTenantContextWriter>(sp => (ICurrentTenantContextWriter)sp.GetRequiredService<ICurrentTenant>())
            .BuildServiceProvider();
        await using var scope = reader.CreateAsyncScope();
        await new IdentityBackgroundJobsScenario(scope.ServiceProvider).VerifyAsync(token);
    }
}
