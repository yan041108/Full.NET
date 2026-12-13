using Full.NET.Messaging.Abstractions;

namespace Full.NET.UnitTests.Messaging;

/// <summary>单元测试（消息/Kafka）：Cdc Delivery Position。</summary>
[TestClass]
public sealed class CdcDeliveryPositionTests
{
    [TestMethod]
    public void Log_fences_require_strictly_later_positions_from_the_same_provider()
    {
        var pg = CdcDeliveryPosition.ForPostgreSql(null, 75);
        var ora = CdcDeliveryPosition.ForOracle(null, 76);
        Assert.IsFalse(CdcDeliveryPosition.ConnectorCoversProducerFence(pg, ora));
        Assert.IsFalse(CdcDeliveryPosition.ConnectorCoversProducerFence(pg, pg));
        Assert.IsFalse(CdcDeliveryPosition.ConnectorCoversProducerFence(ora, ora));
        Assert.IsTrue(CdcDeliveryPosition.ConnectorCoversProducerFence(pg, CdcDeliveryPosition.ForPostgreSql(null, 76)));
        Assert.IsTrue(CdcDeliveryPosition.ConnectorCoversProducerFence(ora, CdcDeliveryPosition.ForOracle(null, 77)));
    }

    [TestMethod]
    [DataRow("another-bin.000010", 100L)]
    [DataRow("mysql-bin.invalid", 100L)]
    [DataRow("mysql-bin.000010", -1L)]
    public void Invalid_or_unrelated_binlog_coordinates_do_not_cover_a_fence(string file, long offset)
    {
        Assert.IsFalse(CdcDeliveryPosition.ConnectorCoversProducerFence(
            CdcDeliveryPosition.ForMySql(null, "mysql-bin.000009", 20), CdcDeliveryPosition.ForMySql(null, file, offset)));
    }

    [TestMethod]
    [DataRow("00000027::00000123:0001")]
    [DataRow("00000027:00000123:ffffffff")]
    [DataRow("27:123:1")]
    public void Malformed_lsn_is_not_a_covering_position(string lsn)
    {
        Assert.IsFalse(CdcDeliveryPosition.ConnectorCoversProducerFence(
            CdcDeliveryPosition.ForSqlServer(null, "00000027:00000123:0001"), CdcDeliveryPosition.ForSqlServer(null, lsn)));
    }
    [TestMethod]
    public void MySql_connector_position_covers_same_file_and_higher_offset()
    {
        var fence = CdcDeliveryPosition.ForMySql(
            Guid.CreateVersion7(),
            "mysql-bin.000003",
            154);
        var connector = CdcDeliveryPosition.ForMySql(null, "mysql-bin.000003", 200);

        Assert.IsTrue(CdcDeliveryPosition.ConnectorCoversProducerFence(fence, connector));
    }

    [TestMethod]
    public void MySql_connector_position_rejects_lower_offset_on_same_file()
    {
        var fence = CdcDeliveryPosition.ForMySql(
            Guid.CreateVersion7(),
            "mysql-bin.000003",
            200);
        var connector = CdcDeliveryPosition.ForMySql(null, "mysql-bin.000003", 154);

        Assert.IsFalse(CdcDeliveryPosition.ConnectorCoversProducerFence(fence, connector));
    }

    [TestMethod]
    public void MySql_connector_position_accepts_newer_binlog_file()
    {
        var fence = CdcDeliveryPosition.ForMySql(
            Guid.CreateVersion7(),
            "mysql-bin.000003",
            9_999);
        var connector = CdcDeliveryPosition.ForMySql(null, "mysql-bin.000004", 1);

        Assert.IsTrue(CdcDeliveryPosition.ConnectorCoversProducerFence(fence, connector));
    }

    [TestMethod]
    public void SqlServer_connector_position_covers_higher_lsn()
    {
        var fence = CdcDeliveryPosition.ForSqlServer(
            Guid.CreateVersion7(),
            "00000027:00000123:0001");
        var connector = CdcDeliveryPosition.ForSqlServer(null, "00000027:00000123:00aa");

        Assert.IsTrue(CdcDeliveryPosition.ConnectorCoversProducerFence(fence, connector));
    }

    [TestMethod]
    public void SqlServer_connector_position_rejects_lower_lsn()
    {
        var fence = CdcDeliveryPosition.ForSqlServer(
            Guid.CreateVersion7(),
            "00000027:00000123:00aa");
        var connector = CdcDeliveryPosition.ForSqlServer(null, "00000027:00000123:0001");

        Assert.IsFalse(CdcDeliveryPosition.ConnectorCoversProducerFence(fence, connector));
    }

    [TestMethod]
    public void SqlServer_lsn_bytes_roundtrip_matches_colon_format()
    {
        var bytes = new byte[]
        {
            0x00, 0x00, 0x00, 0x27,
            0x00, 0x00, 0x01, 0x23,
            0x00, 0x01,
        };

        var position = CdcDeliveryPosition.ForSqlServerBytes(Guid.CreateVersion7(), bytes);

        Assert.AreEqual("00000027:00000123:0001", position.Lsn!.CommitLsn);
    }

    [TestMethod]
    public void Position_json_roundtrip_preserves_mysql_coordinates()
    {
        var original = CdcDeliveryPosition.ForMySql(
            Guid.CreateVersion7(),
            "mysql-bin.000010",
            42);

        Assert.IsTrue(CdcDeliveryPosition.TryParse(original.ToJson(), out var parsed));
        Assert.IsNotNull(parsed);
        Assert.AreEqual(CdcDeliveryPosition.MySqlProvider, parsed!.Provider);
        Assert.AreEqual("mysql-bin.000010", parsed.Binlog!.File);
        Assert.AreEqual(42, parsed.Binlog.Position);
    }

    [TestMethod]
    public void Position_json_parses_historical_sqlserver_fixture()
    {
        const string fixture =
            """{"provider":"sqlserver","lastEventId":"0194b2f0-7c4a-7000-8000-000000000001","lsn":{"commitLsn":"00000027:00000123:0001"}}""";

        Assert.IsTrue(CdcDeliveryPosition.TryParse(fixture, out var parsed));
        Assert.IsNotNull(parsed);
        Assert.AreEqual(CdcDeliveryPosition.SqlServerProvider, parsed!.Provider);
        Assert.AreEqual("00000027:00000123:0001", parsed.Lsn!.CommitLsn);
    }
}
