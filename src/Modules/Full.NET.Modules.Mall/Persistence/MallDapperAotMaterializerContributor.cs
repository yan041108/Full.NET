#if FULLNET_AOT_COMPILE
using Full.NET.Data.Dapper;

namespace Full.NET.Modules.Mall.Persistence;

/// <summary>显式匹配目录与订单的固定列顺序。</summary>
internal sealed class MallDapperAotMaterializerContributor : IDapperAotMaterializerContributor
{
    public void RegisterMaterializers(DapperAotMaterializerRegistrar registrar)
    {
        registrar.Register<WarehouseRow>(reader => new(reader.GetGuid(0), reader.GetString(1), reader.GetString(2), reader.GetGuid(3)));
        registrar.Register<PhysicalSkuRow>(reader => new(
            reader.GetGuid(0), reader.GetGuid(1), reader.GetString(2), AotDataReaderExtensions.ReadInt64(reader, 3),
            AotDataReaderExtensions.ReadInt32(reader, 4), AotDataReaderExtensions.ReadInt32(reader, 5),
            AotDataReaderExtensions.ReadInt32(reader, 6), AotDataReaderExtensions.ReadInt32(reader, 7),
            AotDataReaderExtensions.ReadInt32(reader, 8), AotDataReaderExtensions.ReadInt32(reader, 9),
            AotDataReaderExtensions.ReadInt32(reader, 10)));
        registrar.Register<PhysicalOrderRow>(reader => new(
            reader.GetGuid(0), reader.GetGuid(1), reader.GetGuid(2), reader.GetGuid(3), reader.GetGuid(4),
            AotDataReaderExtensions.ReadInt32(reader, 5), AotDataReaderExtensions.ReadInt32(reader, 6),
            AotDataReaderExtensions.ReadInt32(reader, 7), AotDataReaderExtensions.ReadInt64(reader, 8),
            reader.GetGuid(9), reader.GetString(10), AotDataReaderExtensions.ReadDateTimeOffset(reader, 11)));
        registrar.Register<PhysicalUnitRow>(reader => new(AotDataReaderExtensions.ReadInt32(reader, 0), reader.GetString(1)));
        registrar.Register<PhysicalShipmentRow>(reader => new(reader.GetGuid(0), reader.GetGuid(1), reader.GetString(2),
            reader.GetString(3), reader.GetString(4), AotDataReaderExtensions.ReadDateTimeOffset(reader, 5)));
        registrar.Register<PhysicalSaleRow>(reader => new(
            reader.GetGuid(0), reader.GetGuid(1), AotDataReaderExtensions.ReadInt32(reader, 2), reader.GetGuid(3), reader.GetString(4),
            reader.GetString(5), reader.IsDBNull(6) ? null : reader.GetString(6), reader.IsDBNull(7) ? null : reader.GetString(7),
            reader.IsDBNull(8) ? null : reader.GetGuid(8), AotDataReaderExtensions.ReadDateTimeOffset(reader, 9)));
        registrar.Register<PhysicalStockAudit>(reader => new()
        {
            SkuId = reader.GetGuid(0), Capacity = AotDataReaderExtensions.ReadInt32(reader, 1),
            Reserved = AotDataReaderExtensions.ReadInt32(reader, 2), Sold = AotDataReaderExtensions.ReadInt32(reader, 3),
            Damaged = AotDataReaderExtensions.ReadInt32(reader, 4), ReservedFromOrders = AotDataReaderExtensions.ReadInt64(reader, 5),
            SoldFromOrders = AotDataReaderExtensions.ReadInt64(reader, 6), DamagedFromOrders = AotDataReaderExtensions.ReadInt64(reader, 7)
        });
        registrar.Register<SkuRow>(reader => new(
            reader.GetGuid(0),
            reader.GetGuid(1),
            reader.GetString(2),
            reader.GetGuid(3),
            reader.GetGuid(4),
            reader.GetString(5),
            reader.GetString(6),
            AotDataReaderExtensions.ReadInt64(reader, 7),
            AotDataReaderExtensions.ReadInt64(reader, 8),
            AotDataReaderExtensions.ReadInt64(reader, 9),
            AotDataReaderExtensions.ReadInt64(reader, 10),
            AotDataReaderExtensions.ReadInt32(reader, 11),
            AotDataReaderExtensions.ReadInt32(reader, 12),
            AotDataReaderExtensions.ReadDateTimeOffset(reader, 13)));
        registrar.Register<AppealRow>(reader => new(
            reader.GetGuid(0), reader.GetGuid(1), reader.GetGuid(2), reader.GetString(3),
            AotDataReaderExtensions.ReadDateTimeOffset(reader, 4),
            reader.IsDBNull(5) ? null : reader.GetGuid(5),
            reader.IsDBNull(6) ? null : reader.GetString(6),
            reader.IsDBNull(7) ? null : reader.GetString(7),
            reader.GetString(8), AotDataReaderExtensions.ReadInt64(reader, 9),
            AotDataReaderExtensions.ReadInt32(reader, 10), reader.GetString(11)));
        registrar.Register<RetryRecord>(reader => new(
            AotDataReaderExtensions.ReadInt32(reader, 0), reader.GetGuid(1), reader.GetString(2),
            reader.GetString(3), reader.GetString(4), AotDataReaderExtensions.ReadDateTimeOffset(reader, 5)));
        registrar.Register<RevocationRow>(reader => new(reader.GetGuid(0)));
        registrar.Register<OrderRow>(reader => new(
            reader.GetGuid(0),
            reader.GetGuid(1),
            reader.GetString(2),
            reader.GetGuid(3),
            reader.GetGuid(4),
            reader.GetGuid(5),
            reader.GetGuid(6),
            reader.GetGuid(7),
            AotDataReaderExtensions.ReadInt32(reader, 8),
            AotDataReaderExtensions.ReadInt32(reader, 9),
            AotDataReaderExtensions.ReadInt64(reader, 10),
            reader.GetString(11),
            reader.GetGuid(12),
            AotDataReaderExtensions.ReadDateTimeOffset(reader, 13),
            reader.GetString(14)));
    }
}
#endif
