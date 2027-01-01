using Dapper;
using Full.NET.IntegrationTests.Identity;
using Full.NET.Modules.Identity.Features.ManageHostApiKeys;
using Full.NET.Modules.Identity.Features.ManageLdapConnections;
using Full.NET.Modules.Identity.Features.ManageOAuthProviders;
using Microsoft.Extensions.DependencyInjection;
using MySqlConnector;

namespace Full.NET.IntegrationTests.Migrations;

public sealed partial class MySqlProtocolEngineBoundaryTests
{
    [TestMethod]
    [DataRow(false, DisplayName = "TiDB 平台 API 密钥、LDAP 和 OAuth 管理查询")]
    [DataRow(true, DisplayName = "OceanBase 平台 API 密钥、LDAP 和 OAuth 管理查询")]
    public Task Distributed_access_settings(bool oceanBase) =>
        WithIdentityDatabaseAsync(oceanBase, VerifyAccessSettingsAsync, includeAccessSettings: true);

    private static async Task VerifyAccessSettingsAsync(MySqlConnection admin, MySqlConnectionStringBuilder settings,
        bool oceanBase, string contentRoot, CancellationToken token)
    {
        var scenario = new AccessSettingsQueryScenario();
        await using (var writer = IdentityDatabaseServices(settings, oceanBase, contentRoot).BuildServiceProvider())
        await using (var seed = writer.CreateAsyncScope())
        {
            await scenario.SeedAsync(seed.ServiceProvider, token);
        }

        settings.UserID = oceanBase ? "settings_reader@test" : "settings_reader";
        settings.Password = Guid.NewGuid().ToString("N");
        await admin.ExecuteAsync(new CommandDefinition($"""
            CREATE USER 'settings_reader'@'%' IDENTIFIED BY '{settings.Password}';
            GRANT SELECT ON fullnet_identity.SchemaVersions TO 'settings_reader'@'%';
            GRANT SELECT ON fullnet_identity.fn_uuid_contract_state TO 'settings_reader'@'%';
            GRANT SELECT ON fullnet_identity.fn_identity_user TO 'settings_reader'@'%';
            GRANT SELECT ON fullnet_identity.fn_identity_api_key TO 'settings_reader'@'%';
            GRANT SELECT ON fullnet_identity.fn_identity_ldap_connection TO 'settings_reader'@'%';
            GRANT SELECT ON fullnet_identity.fn_identity_oauth_provider TO 'settings_reader'@'%';
            """, cancellationToken: token));
        if (oceanBase) await admin.ExecuteAsync(new CommandDefinition(
            "GRANT SELECT ON oceanbase.DBA_OB_TENANTS TO 'settings_reader'@'%'", cancellationToken: token));

        await using var reader = IdentityDatabaseServices(settings, oceanBase, contentRoot)
            .AddScoped<HostApiKeyQueryService>()
            .AddScoped<LdapConnectionQueryService>()
            .AddScoped<OAuthProviderQueryService>()
            .BuildServiceProvider();
        await using var scope = reader.CreateAsyncScope();
        await scenario.VerifyAsync(scope.ServiceProvider, token);
    }
}
