using System.Data.Common;
using System.Text.Json;
using Dapper;
using Full.NET.Data.Abstractions;
using Full.NET.Data.MySql;
using Microsoft.Data.SqlClient;
using MySqlConnector;

namespace Full.NET.IntegrationTests.NativeAot;

public sealed partial class NativeWorkflowMultiInstanceE2ETests
{
    private const string WritebackGate = "fullnet.wf.writeback.test";

    private static async Task InterruptWritebackAsync(
        DatabaseProvider provider, string connection, Guid root, long originalRevision,
        Func<Task> approveLast, NativeWorkerProcessHost worker, CancellationToken token)
    {
        var sqlServer = provider == DatabaseProvider.SqlServer;
        await using var gate = OpenUnpooledWorkflowConnection();
        await using var probe = OpenUnpooledWorkflowConnection();
        await gate.OpenAsync(token);
        await probe.OpenAsync(token);

        // 只在随机测试库拦截目标父流程的成功回填审计。该写入发生在父表单更新之后、事务提交之前。
        var triggerSql = sqlServer
            ? $"""
                CREATE TRIGGER dbo.fn_workflow_test_writeback_gate ON dbo.fn_workflow_domain_audit AFTER INSERT AS
                BEGIN
                    IF EXISTS (SELECT 1 FROM inserted WHERE InstanceId = '{root:D}'
                        AND OperationKey = 'activity.execute' AND OutcomeKey = 'succeeded'
                        AND JSON_VALUE(DetailJson, '$.nodeTypeKey') = 'process.subprocess'
                        AND JSON_VALUE(DetailJson, '$.phaseKey') = 'applied')
                    BEGIN
                        DECLARE @result int;
                        EXEC @result = sys.sp_getapplock @Resource = '{WritebackGate}', @LockMode = 'Exclusive',
                            @LockOwner = 'Transaction', @LockTimeout = 45000;
                        IF @result < 0 THROW 51000, 'Workflow writeback gate timed out', 1;
                    END
                END
                """
            : $"""
                CREATE TRIGGER fn_workflow_test_writeback_gate AFTER INSERT ON fn_workflow_domain_audit FOR EACH ROW
                BEGIN
                    DECLARE acquired int;
                    IF NEW.InstanceId = UNHEX(REPLACE('{root:D}', '-', ''))
                        AND NEW.OperationKey = 'activity.execute' AND NEW.OutcomeKey = 'succeeded'
                        AND JSON_VALUE(NEW.DetailJson, '$.nodeTypeKey') = 'process.subprocess'
                        AND JSON_VALUE(NEW.DetailJson, '$.phaseKey') = 'applied' THEN
                        SET acquired = GET_LOCK('{WritebackGate}', 45);
                        IF acquired <> 1 OR acquired IS NULL THEN
                            SIGNAL SQLSTATE '45000' SET MESSAGE_TEXT = 'Workflow writeback gate timed out';
                        END IF;
                        DO RELEASE_LOCK('{WritebackGate}');
                    END IF;
                END
                """;
        var acquireSql = sqlServer
            ? """
                DECLARE @result int;
                EXEC @result = sys.sp_getapplock @Resource = @resource, @LockMode = 'Exclusive', @LockOwner = 'Session', @LockTimeout = 0;
                SELECT CASE WHEN @result >= 0 THEN 1 ELSE 0 END;
                """
            : "SELECT GET_LOCK(@resource, 0)";
        Assert.AreEqual(1, await gate.ExecuteScalarAsync<int>(new CommandDefinition(
            acquireSql, new { resource = WritebackGate }, cancellationToken: token)));
        await gate.ExecuteAsync(new CommandDefinition(triggerSql, cancellationToken: token));

        try
        {
            var blocker = sqlServer
                ? await gate.ExecuteScalarAsync<long>(new CommandDefinition("SELECT @@SPID", cancellationToken: token))
                : await gate.ExecuteScalarAsync<long>(new CommandDefinition("SELECT CONNECTION_ID()", cancellationToken: token));
            var waitSql = sqlServer
                ? "SELECT COUNT(*) FROM sys.dm_exec_requests WHERE database_id = DB_ID() AND blocking_session_id = @blocker"
                : """
                    SELECT COUNT(*) FROM information_schema.PROCESSLIST
                    WHERE DB = DATABASE() AND ID <> @blocker AND STATE = 'User lock'
                    """;
            // 旁路只读探针用脏读确认实际写入，业务断言仍使用原连接的隔离级别。
            await probe.ExecuteAsync(new CommandDefinition(
                sqlServer ? "SET TRANSACTION ISOLATION LEVEL READ UNCOMMITTED"
                    : "SET SESSION TRANSACTION ISOLATION LEVEL READ UNCOMMITTED", cancellationToken: token));
            await approveLast();
            using (var wait = CancellationTokenSource.CreateLinkedTokenSource(token))
            {
                wait.CancelAfter(TimeSpan.FromSeconds(25));
                try
                {
                    while (await probe.ExecuteScalarAsync<long>(new CommandDefinition(
                        waitSql, new { blocker }, cancellationToken: wait.Token)) == 0)
                        await Task.Delay(TimeSpan.FromMilliseconds(100), wait.Token);
                }
                catch (OperationCanceledException) when (!token.IsCancellationRequested)
                {
                    Assert.Fail($"未观测到原生 Worker 停在回填事务提交前。Worker 日志 {worker.LogFilePath}。");
                }
            }

            var written = await probe.QuerySingleAsync<(long Revision, string SubmissionJson)>(new CommandDefinition(
                "SELECT Revision, SubmissionJson FROM fn_workflow_form_submission WHERE InstanceId = @root",
                new { root }, cancellationToken: token));
            using var values = JsonDocument.Parse(written.SubmissionJson);
            Assert.AreEqual(originalRevision + 1, written.Revision, "强制终止前必须观测到未提交的表单版本。");
            Assert.AreEqual(12, values.RootElement.GetProperty("total").GetInt32(), "强制终止前必须观测到实际回填值。");
            Assert.IsTrue(values.RootElement.GetProperty("accepted").GetBoolean());
            await worker.CrashAsync(token);
        }
        finally
        {
            var releaseSql = sqlServer
                ? "EXEC sys.sp_releaseapplock @Resource = @resource, @LockOwner = 'Session'"
                : "DO RELEASE_LOCK(@resource)";
            await gate.ExecuteAsync(releaseSql, new { resource = WritebackGate });
            // 删除触发器要等待旧事务交还元数据锁，避免读到回滚尚未完成的状态。
            await gate.ExecuteAsync(sqlServer
                ? "DROP TRIGGER dbo.fn_workflow_test_writeback_gate"
                : "DROP TRIGGER fn_workflow_test_writeback_gate");
        }

        DbConnection OpenUnpooledWorkflowConnection() => sqlServer
            ? new SqlConnection(new SqlConnectionStringBuilder(connection) { Pooling = false }.ConnectionString)
            : new MySqlConnection(new MySqlConnectionStringBuilder(MySqlConnectionStringPolicy.Create(
                connection, MySqlGuidStorageMode.Binary16, allowUserVariables: false)) { Pooling = false }.ConnectionString);
    }

    private static Task<long> ReadFormRevisionAsync(DbConnection db, Guid root, CancellationToken token) =>
        db.QuerySingleAsync<long>(new CommandDefinition(
            "SELECT Revision FROM fn_workflow_form_submission WHERE InstanceId = @root", new { root }, cancellationToken: token));

    private static Task<int> CountWritebackAuditsAsync(DbConnection db, Guid root, CancellationToken token) =>
        db.QuerySingleAsync<int>(new CommandDefinition("""
            SELECT COUNT(*) FROM fn_workflow_domain_audit
            WHERE InstanceId = @root AND OperationKey = 'activity.execute' AND OutcomeKey = 'succeeded'
                AND JSON_VALUE(DetailJson, '$.nodeTypeKey') = 'process.subprocess'
                AND JSON_VALUE(DetailJson, '$.phaseKey') = 'applied'
            """, new { root }, cancellationToken: token));
}
