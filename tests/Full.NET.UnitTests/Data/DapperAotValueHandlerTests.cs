using System.Data;
using Dapper;
using Full.NET.Data.Dapper;
using Microsoft.Data.SqlClient;

namespace Full.NET.UnitTests.Data;

/// <summary>通过 Dapper.AOT 新处理器接口验证参数与读取语义，而非仅检查注册属性。</summary>
[TestClass]
public sealed class DapperAotValueHandlerTests
{
    [TestMethod]
    public void Assigned_guid_handler_preserves_guid_string_and_big_endian_bytes()
    {
        IDbValueHandler<Guid> handler = new AssignedGuidAotTypeHandler();
        var value = Guid.Parse("019822d3-0700-7000-8000-000000000203");
        foreach (var source in new object[] { value, value.ToString(), value.ToByteArray(bigEndian: true) })
            Assert.AreEqual(value, handler.Parse(new SqlParameter { Value = source }));
        var parameter = new SqlParameter();
        handler.SetValue(parameter, value);
        Assert.AreEqual(DbType.Guid, parameter.DbType);
        Assert.AreEqual(value, parameter.Value);
        Assert.ThrowsExactly<ArgumentException>(() => handler.SetValue(parameter, Guid.Empty));
    }

    [TestMethod]
    public void Utc_handler_normalizes_parameter_and_both_provider_value_shapes()
    {
        IDbValueHandler<DateTimeOffset> handler = new UtcDateTimeOffsetAotTypeHandler();
        var value = new DateTimeOffset(2026, 11, 24, 8, 0, 0, TimeSpan.FromHours(8));
        var parameter = new SqlParameter();
        handler.SetValue(parameter, value);
        Assert.AreEqual(value.UtcDateTime, parameter.Value);
        foreach (var source in new object[] { value, value.UtcDateTime })
            Assert.AreEqual(value.ToUniversalTime(), handler.Parse(new SqlParameter { Value = source }));
    }

    [TestMethod]
    public void Unsupported_values_fail_instead_of_inventing_identity_or_timestamp()
    {
        IDbValueHandler<Guid> guid = new AssignedGuidAotTypeHandler();
        IDbValueHandler<DateTimeOffset> timestamp = new UtcDateTimeOffsetAotTypeHandler();
        Assert.ThrowsExactly<DataException>(() => guid.Parse(new SqlParameter { Value = new byte[15] }));
        Assert.ThrowsExactly<DataException>(() => timestamp.Parse(new SqlParameter { Value = "invalid" }));
    }
}
