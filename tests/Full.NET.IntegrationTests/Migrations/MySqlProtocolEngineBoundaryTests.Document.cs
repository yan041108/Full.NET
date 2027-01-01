using Dapper;
using Full.NET.Abstractions.Tenancy;
using Full.NET.Abstractions.Time;
using Full.NET.IntegrationTests.Document;
using Full.NET.Serialization.MemoryPack;
using Microsoft.Extensions.DependencyInjection;
using MySqlConnector;

namespace Full.NET.IntegrationTests.Migrations;

public sealed partial class MySqlProtocolEngineBoundaryTests
{
    [TestMethod]
    [DataRow(false, DisplayName = "TiDB 文档查询、ACL、预览领取和保留清理")]
    [DataRow(true, DisplayName = "OceanBase 文档查询、ACL、预览领取和保留清理")]
    public Task Distributed_document_dialects(bool oceanBase) =>
        WithIdentityDatabaseAsync(oceanBase, VerifyDocumentDatabaseAsync, includeDocument: true);

    private static async Task VerifyDocumentDatabaseAsync(MySqlConnection admin, MySqlConnectionStringBuilder settings,
        bool oceanBase, string contentRoot, CancellationToken token)
    {
        settings.UserID = oceanBase ? "document_runtime@test" : "document_runtime";
        settings.Password = Guid.NewGuid().ToString("N");
        await admin.ExecuteAsync(new CommandDefinition($"""
            CREATE USER 'document_runtime'@'%' IDENTIFIED BY '{settings.Password}';
            GRANT SELECT ON fullnet_identity.SchemaVersions TO 'document_runtime'@'%';
            GRANT SELECT ON fullnet_identity.fn_uuid_contract_state TO 'document_runtime'@'%';
            GRANT SELECT, INSERT ON fullnet_identity.fn_outbox_message TO 'document_runtime'@'%';
            """, cancellationToken: token));
        // 业务连接仅访问此场景使用的文档表，迁移仍由独立的管理连接完成。
        string[] tables =
        [
            "access_log", "category", "category_guard", "deletion_fact", "item",
            "item_write_guard", "permission", "permission_audit", "preview_attempt", "preview_reference",
            "preview_task", "share", "share_session", "tag", "tag_assignment",
            "taxonomy_write_guard", "version", "version_deletion_audit", "version_operation", "version_retention_setting",
        ];
        foreach (var table in tables)
            await admin.ExecuteAsync(new CommandDefinition(
                $"GRANT SELECT, INSERT, UPDATE, DELETE ON fullnet_identity.fn_document_{table} TO 'document_runtime'@'%'",
                cancellationToken: token));
        var ownership = oceanBase
            ? """
              GRANT SELECT ON oceanbase.DBA_OB_TENANTS TO 'document_runtime'@'%';
              GRANT EXECUTE ON PROCEDURE fullnet_identity.fn_messaging_lock_producer TO 'document_runtime'@'%';
              """
            : "GRANT SELECT ON fullnet_identity.fn_messaging_stream_ownership TO 'document_runtime'@'%'";
        await admin.ExecuteAsync(new CommandDefinition(ownership, cancellationToken: token));

        var scenario = new DocumentProviderDatabaseScenario();
        await using var provider = IdentityDatabaseServices(settings, oceanBase, contentRoot)
            .AddFullNetMemoryPack()
            .AddScoped<ICurrentTenantContextWriter>(sp => (ICurrentTenantContextWriter)sp.GetRequiredService<ICurrentTenant>())
            .AddSingleton<IClock>(scenario)
            .BuildServiceProvider();
        await using var scope = provider.CreateAsyncScope();
        await scenario.VerifyAsync(scope.ServiceProvider, token);
    }
}
