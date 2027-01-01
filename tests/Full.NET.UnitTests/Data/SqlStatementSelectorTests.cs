using Full.NET.Data.Abstractions;

namespace Full.NET.UnitTests.Data;

[TestClass]
public sealed class SqlStatementSelectorTests
{
    private static readonly SqlStatement SqlServer = new(
        "test.tenant.paging.sql_server", "SELECT TOP (1) Id FROM fn_test_sample WHERE TenantId=@TenantId",
        SqlDataScope.TenantRequired, SqlTenantBinding.CurrentTenantId);

    private static readonly SqlStatement MySqlReference = SqlServer with
    {
        Name = "test.tenant.paging.my_sql",
        Text = "SELECT Id FROM fn_test_sample WHERE TenantId=@TenantId LIMIT 1",
    };

    [TestMethod]
    [DataRow(DatabaseProvider.SqlServer, true)]
    [DataRow(DatabaseProvider.MySql, false)]
    [DataRow(DatabaseProvider.PostgreSql, false)]
    [DataRow(DatabaseProvider.Oracle, false)]
    public void Registered_provider_selects_original_statement_with_scope(DatabaseProvider provider, bool sqlServer)
    {
        Assert.AreSame(sqlServer ? SqlServer : MySqlReference,
            SqlStatementSelector.SelectReference(provider, SqlServer, MySqlReference));
    }

    [TestMethod]
    public void Unregistered_provider_does_not_fall_back_to_a_reference_dialect()
    {
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() =>
            SqlStatementSelector.SelectReference((DatabaseProvider)int.MaxValue, SqlServer, MySqlReference));
    }

    [TestMethod]
    [DataRow(DatabaseProvider.TiDb)]
    [DataRow(DatabaseProvider.OceanBase)]
    public void Distributed_provider_requires_an_explicit_statement(DatabaseProvider provider)
    {
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() =>
            SqlStatementSelector.SelectReference(provider, SqlServer, MySqlReference));

        var distributedReference = MySqlReference with { Name = "test.tenant.paging.distributed" };
        Assert.AreSame(distributedReference,
            SqlStatementSelector.SelectReference(provider, SqlServer, MySqlReference, distributedReference));
    }
}
