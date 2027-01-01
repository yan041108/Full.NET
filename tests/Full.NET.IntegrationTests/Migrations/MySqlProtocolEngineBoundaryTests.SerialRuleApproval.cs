using Full.NET.Data.Abstractions;
using Full.NET.Migrations.DbUp;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using MySqlConnector;

namespace Full.NET.IntegrationTests.Migrations;

public sealed partial class MySqlProtocolEngineBoundaryTests
{
    [TestMethod]
    [DataRow(false, DisplayName = "TiDB 流水号启用审批增量")]
    [DataRow(true, DisplayName = "OceanBase 流水号启用审批增量")]
    public Task Distributed_serial_rule_enable_approval_upgrades_and_preserves_checks(bool oceanBase) =>
        WithDatabaseAsync(oceanBase, VerifySerialRuleEnableApprovalAsync);

    private static async Task VerifySerialRuleEnableApprovalAsync(
        MySqlConnectionStringBuilder settings, bool oceanBase, CancellationToken token)
    {
        await using var admin = new MySqlConnection(settings.ConnectionString);
        await admin.OpenAsync(token);
        await using var command = admin.CreateCommand();
        if (!oceanBase)
        {
            command.CommandText = "SET GLOBAL tidb_enable_check_constraint=ON";
            await command.ExecuteNonQueryAsync(token);
        }

        var root = Directory.CreateTempSubdirectory("fullnet-serial-approval-");
        try
        {
            var manifest = new FrameworkManifestMigrationOptions { ContentRoot = root.FullName };
            var path = Path.Combine(root.FullName, manifest.RelativePath);
            const string baselinePreset = """
                {"migrationInventory":{"selectionStatus":"preset-test","scripts":[
                  {"name":"009_UuidBinaryContract.sql"},{"name":"039_SerialNumbers.sql"},
                  {"name":"316_SerialRuleApprovalCommands.sql"}]}}
                """;
            const string updatedPreset = """
                {"migrationInventory":{"selectionStatus":"preset-test","scripts":[
                  {"name":"009_UuidBinaryContract.sql"},{"name":"039_SerialNumbers.sql"},{"name":"316_SerialRuleApprovalCommands.sql"},
                  {"name":"387_SerialRuleEnableApproval.sql"}]}}
                """;
            foreach (var existing in new[] { true, false })
            {
                var database = existing ? "fn_serial_approval_upgrade" : "fn_serial_approval_fresh";
                command.CommandText = $"CREATE DATABASE {database}";
                await command.ExecuteNonQueryAsync(token);
                await admin.ChangeDatabaseAsync(database, token);
                settings.Database = database;
                var options = new DatabaseOptions
                {
                    Provider = oceanBase ? DatabaseProvider.OceanBase : DatabaseProvider.TiDb,
                    OceanBaseTenant = oceanBase ? "test" : null,
                    ConnectionString = settings.ConnectionString,
                    MySqlGuidStorageMode = MySqlGuidStorageMode.Binary16,
                };
                var runner = new DbUpMigrationRunner(Options.Create(options), NullLoggerFactory.Instance,
                    Options.Create(new UuidBinaryContractOptions()), Options.Create(new PreV1NamingContractOptions()),
                    Options.Create(manifest));
                const string enable = "serial_numbers.host_rule.enable";
                await File.WriteAllTextAsync(path, existing ? baselinePreset : updatedPreset, token);
                Assert.AreEqual(existing ? 1 : 2, (await runner.MigrateAsync(token)).ExecutedScriptCount);
                command.CommandText = """
                    INSERT INTO fn_serialnumbers_rule
                        (Id,RuleKey,DisplayName,Scope,ResetInterval,Pattern,MinimumValue,MaximumValue,DisplayOrder,
                         IsEnabled,CreatedAtUtc,CreatedByUserId)
                    VALUES (UNHEX('01989abcdef070008000000000000010'),'approval-test','测试规则',0,0,'SN-{SEQ:4}',1,9999,0,
                            1,UTC_TIMESTAMP(6),UNHEX('01989abcdef070008000000000000011'))
                    """;
                await command.ExecuteNonQueryAsync(token);
                if (existing)
                {
                    await InsertSerialApprovalAsync(command, 1, "serial_numbers.host_rule.update", 1, token);
                    await Assert.ThrowsExactlyAsync<MySqlException>(() =>
                        InsertSerialApprovalAsync(command, 2, enable, 1, token));
                    await File.WriteAllTextAsync(path, updatedPreset, token);
                    Assert.AreEqual(1, (await runner.MigrateAsync(token)).ExecutedScriptCount);
                }

                Assert.AreEqual(0, (await runner.MigrateAsync(token)).ExecutedScriptCount);
                await InsertSerialApprovalAsync(command, 2, enable, 1, token);
                await Assert.ThrowsExactlyAsync<MySqlException>(() =>
                    InsertSerialApprovalAsync(command, 3, "serial_numbers.host_rule.unsupported", 1, token));
                await Assert.ThrowsExactlyAsync<MySqlException>(() =>
                    InsertSerialApprovalAsync(command, 4, enable, 0, token));
                command.CommandText = "SELECT COUNT(*) FROM fn_serialnumbers_approval_cmd";
                Assert.AreEqual(existing ? 2L : 1L, Convert.ToInt64(await command.ExecuteScalarAsync(token)));
            }
        }
        finally
        {
            root.Delete(true);
        }
    }

    private static async Task InsertSerialApprovalAsync(MySqlCommand command, int key, string scenario,
        int revision, CancellationToken token)
    {
        command.CommandText = """
            INSERT INTO fn_serialnumbers_approval_cmd
                (Id,ApprovalRequestId,RuleId,RequestedByUserId,ScenarioKey,InputHash,StatusKey,Revision,CreatedAtUtc,UpdatedAtUtc)
            VALUES (UNHEX(@Id),UNHEX(@Id),UNHEX('01989abcdef070008000000000000010'),UNHEX(@Id),@Scenario,REPEAT('a',64),'cancelled',@Revision,
                    UTC_TIMESTAMP(6),UTC_TIMESTAMP(6))
            """;
        command.Parameters.Clear();
        command.Parameters.AddWithValue("@Id", $"01989abcdef070008000{key:x12}");
        command.Parameters.AddWithValue("@Scenario", scenario);
        command.Parameters.AddWithValue("@Revision", revision);
        await command.ExecuteNonQueryAsync(token);
    }
}
