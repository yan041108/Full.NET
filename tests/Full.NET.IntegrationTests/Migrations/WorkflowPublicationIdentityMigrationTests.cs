using System.Data.Common;
using Dapper;
using DbUp;
using DbUp.Helpers;
using Full.NET.Data.Abstractions;
using Full.NET.Data.MySql;
using Full.NET.Migrations.DbUp;
using Microsoft.Data.SqlClient;
using MySqlConnector;

namespace Full.NET.IntegrationTests.Migrations;

/// <summary>固定流程图，分别改变标题和表单，验证已发布快照在双库中的判重边界。</summary>
[TestClass]
public sealed class WorkflowPublicationIdentityMigrationTests
{
    [TestMethod]
    public async Task SqlServer_distinguishes_immutable_publication_inputs() =>
        await VerifyAsync(true, await SharedDatabaseFixture.CreateSqlServerDatabaseAsync());

    [TestMethod]
    public async Task MySql_distinguishes_immutable_publication_inputs() =>
        await VerifyAsync(false, await SharedDatabaseFixture.CreateMySqlDatabaseAsync());

    private static async Task VerifyAsync(bool sqlServer, string connectionString)
    {
        if (!sqlServer)
            connectionString = MySqlConnectionStringPolicy.Create(connectionString, MySqlGuidStorageMode.Binary16, allowUserVariables: true);
        await using DbConnection db = sqlServer ? new SqlConnection(connectionString) : new MySqlConnection(connectionString);
        await db.OpenAsync();
        var idType = sqlServer ? "uniqueidentifier" : "binary(16)";
        var titleType = sqlServer ? "nvarchar(256)" : "varchar(256)";
        await db.ExecuteAsync($"""
            CREATE TABLE fn_workflow_definition_version (
                DefinitionId {idType} NOT NULL, VersionNumber int NOT NULL, ContentHash char(64) NOT NULL,
                FormVersionId {idType} NOT NULL, BusinessTitleTemplate {titleType} NULL,
                CONSTRAINT UX_fn_workflow_definition_version_Definition_Number UNIQUE (DefinitionId, VersionNumber));
            CREATE UNIQUE INDEX UX_fn_workflow_definition_version_Definition_Hash
                ON fn_workflow_definition_version(DefinitionId, ContentHash);
            """);
        var definition = Guid.CreateVersion7();
        var firstForm = Guid.CreateVersion7();
        Task<int> Insert(int number, Guid form, string? title) => db.ExecuteAsync("""
            INSERT INTO fn_workflow_definition_version (DefinitionId, VersionNumber, ContentHash, FormVersionId, BusinessTitleTemplate)
            VALUES (@definition, @number, @hash, @form, @title)
            """, new { definition, number, hash = new string('a', 64), form, title });
        await Insert(1, firstForm, null);

        var builder = sqlServer ? DeployChanges.To.SqlDatabase(connectionString) : DeployChanges.To.MySqlDatabase(connectionString);
        var provider = sqlServer ? "SqlServer" : "MySql";
        var upgrader = builder.WithScriptsEmbeddedInAssembly(typeof(DbUpMigrationRunner).Assembly,
                name => name.EndsWith($".{provider}.380_WorkflowDefinitionPublicationIdentity.sql", StringComparison.Ordinal))
            .JournalTo(new NullJournal()).Build();
        // 模拟 DDL 已执行但尚未写入迁移账本，再次运行不能改变已有快照或丢失约束。
        Assert.AreEqual(1, upgrader.GetScriptsToExecute().Count);
        for (var attempt = 0; attempt < 2; attempt++)
        {
            var result = upgrader.PerformUpgrade();
            Assert.IsTrue(result.Successful, result.Error?.Message);
        }
        await Insert(2, firstForm, "审批");
        await Insert(3, Guid.CreateVersion7(), "审批");
        var duplicateEmpty = await Assert.ThrowsAsync<DbException>(() => Insert(4, firstForm, ""));
        var duplicateTitle = await Assert.ThrowsAsync<DbException>(() => Insert(4, firstForm, "审批"));
        foreach (var error in new[] { duplicateEmpty, duplicateTitle })
            Assert.IsTrue(error is SqlException { Number: 2601 or 2627 } or MySqlException { Number: 1062 }, error.Message);
        Assert.AreEqual(3, await db.ExecuteScalarAsync<int>("SELECT COUNT(*) FROM fn_workflow_definition_version"));
    }
}
