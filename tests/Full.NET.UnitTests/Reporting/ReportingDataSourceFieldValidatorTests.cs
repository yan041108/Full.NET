using Full.NET.Modules.Reporting.Domain;
using Full.NET.Data.Abstractions;
using Full.NET.Data.Providers;

namespace Full.NET.UnitTests.Reporting;

/// <summary>单元测试（报表）：Reporting Data Source Field Validator。</summary>
[TestClass]
public sealed class ReportingDataSourceFieldValidatorTests
{
    [TestMethod]
    [DataRow(DatabaseProvider.PostgreSql, "first,other", "sales")]
    [DataRow(DatabaseProvider.Oracle, "first", "sales)(HOST=other")]
    [DataRow(DatabaseProvider.Oracle, "first/other", "sales")]
    public void External_database_cannot_add_another_destination(DatabaseProvider provider, string host, string service)
    {
        var request = new ExternalDatabaseConnectionRequest(provider, host, 1234, service,
            "reader", "password", false, 5, "Full.NET.Test");
        Assert.Throws<ArgumentException>(() => RelationalProvider.CreateExternal(request));
    }

    [TestMethod]
    [DataRow("postgresql", 5432, "LIMIT @PageSize OFFSET @Offset")]
    [DataRow("oracle", 1521, "OFFSET :Offset ROWS FETCH NEXT :PageSize ROWS ONLY")]
    public void Additional_providers_use_native_bound_paging(string provider, int port, string paging)
    {
        Assert.IsTrue(ReportingDataSourceFieldValidator.IsSupportedProvider(provider));
        Assert.AreEqual(port, ReportingDataSourceFieldValidator.ResolveDefaultPort(provider));
        var result = ReportingExecutionSqlBuilder.Build("reporting.schema_inventory", provider,
            new Dictionary<string, object?> { ["TopN"] = 10 }, 2, 4);
        StringAssert.Contains(result.Sql, paging);
        Assert.AreEqual(4L, result.Parameters["Offset"]);
        Assert.IsNotNull(ReportingQueryPortCatalog.ResolveSql("reporting.database_engine_version", provider));
    }

    [TestMethod]
    public void ValidateMetadata_Rejects_ConnectionStringDelimiter_InHost()
    {
        var message = ReportingDataSourceFieldValidator.ValidateMetadata(
            "Sales",
            "sql_server",
            "db;Drop",
            1433,
            "warehouse",
            "reader");

        Assert.IsNotNull(message);
        StringAssert.Contains(message, "Server host");
    }

    [TestMethod]
    public void ValidateMetadata_Accepts_SupportedProvider()
    {
        var message = ReportingDataSourceFieldValidator.ValidateMetadata(
            "Sales",
            "mysql",
            "db.example.com",
            3306,
            "warehouse",
            "reader");

        Assert.IsNull(message);
    }
}
