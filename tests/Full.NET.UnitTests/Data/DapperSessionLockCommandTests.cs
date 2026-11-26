using System.Data;
using System.Data.Common;
using Full.NET.Data.Abstractions;
using Full.NET.Data.Dapper;
using Microsoft.Data.SqlClient;
using MySqlConnector;
using NSubstitute;

namespace Full.NET.UnitTests.Data;

/// <summary>会话锁必须保留原连接、显式参数、超时和取消，不能回退到反射式 Dapper 调用。</summary>
[TestClass]
public sealed class DapperSessionLockCommandTests
{
    [TestMethod]
    public async Task Suspended_scalar_conversion_preserves_activity_and_ambient_context()
    {
        using var command = Substitute.For<DbCommand>();
        var completion = new TaskCompletionSource<object?>(TaskCreationOptions.RunContinuationsAsynchronously);
        command.ExecuteScalarAsync(CancellationToken.None).Returns(completion.Task);
        var ambient = new AsyncLocal<string?> { Value = "before-await" };
        using var activity = new System.Diagnostics.Activity("dapper-runtime-async").Start();
        var value = Substitute.For<IConvertible>();
        value.ToInt32(Arg.Any<IFormatProvider>()).Returns(_ =>
        {
            Assert.AreEqual("before-await", ambient.Value);
            Assert.AreSame(activity, System.Diagnostics.Activity.Current);
            return 42;
        });
        var pending = DapperDatabaseSessionLock.ReadLockResultAsync(command, CancellationToken.None);
        ambient.Value = "caller-after-suspension";
        completion.SetResult(value);
        Assert.AreEqual(42, await pending);
        Assert.AreEqual("caller-after-suspension", ambient.Value);
    }

    [TestMethod]
    [DataRow(DatabaseProvider.SqlServer)]
    [DataRow(DatabaseProvider.MySql)]
    public void Resource_command_keeps_connection_and_binds_resource(DatabaseProvider provider)
    {
        using DbConnection connection = provider == DatabaseProvider.SqlServer ? new SqlConnection() : new MySqlConnection();
        const string resource = "fixture'; SELECT 1;--";
        using var command = DapperDatabaseSessionLock.CreateResourceCommand(connection, "SELECT @Resource;", resource, timeoutSeconds: 5);
        Assert.AreSame(connection, command.Connection);
        Assert.AreEqual("SELECT @Resource;", command.CommandText);
        Assert.AreEqual(CommandType.Text, command.CommandType);
        Assert.AreEqual(5, command.CommandTimeout);
        Assert.HasCount(1, command.Parameters);
        Assert.AreEqual("Resource", command.Parameters[0].ParameterName);
        Assert.AreEqual(DbType.String, command.Parameters[0].DbType);
        Assert.AreEqual(resource, command.Parameters[0].Value);
    }

    [TestMethod]
    public async Task Scalar_results_preserve_provider_null_and_numeric_semantics()
    {
        using var command = Substitute.For<DbCommand>();
        foreach (var value in new object?[] { 1, 1L, -999, null, DBNull.Value })
        {
            command.ExecuteScalarAsync(CancellationToken.None).Returns(Task.FromResult(value));
            Assert.AreEqual(value is null or DBNull ? null : (int?)Convert.ToInt32(value),
                await DapperDatabaseSessionLock.ReadLockResultAsync(command, CancellationToken.None));
        }
    }

    [TestMethod]
    public async Task Caller_cancellation_reaches_the_original_command()
    {
        using var command = Substitute.For<DbCommand>();
        using var cancellation = new CancellationTokenSource();
        cancellation.Cancel();
        command.ExecuteScalarAsync(cancellation.Token).Returns(Task.FromCanceled<object?>(cancellation.Token));
        await Assert.ThrowsExactlyAsync<TaskCanceledException>(() =>
            DapperDatabaseSessionLock.ReadLockResultAsync(command, cancellation.Token));
    }
}
