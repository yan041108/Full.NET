using Full.NET.Data.Abstractions;

namespace Full.NET.Modules.Mall.Persistence;

internal sealed record WarehouseRow(Guid Id, string Code, string RegionCode, Guid OperatorId);
internal sealed record PhysicalSkuRow(Guid Id, Guid WarehouseId, string Title, long Price, int Capacity, int Reserved,
    int Sold, int Damaged, int MaxQuantity, int IsListed, int Version);
internal sealed record PhysicalOrderRow(Guid Id, Guid UserId, Guid SkuId, Guid WarehouseId, Guid ProgramId,
    int AdmissionVersion, int Version, int Quantity, long UnitPrice, Guid EvidenceId, string Status, DateTimeOffset CreatedAtUtc);
internal sealed record PhysicalUnitRow(int UnitNo, string Status);
internal sealed record PhysicalShipmentRow(Guid Id, Guid OrderId, string Carrier, string TrackingNumber, string Status,
    DateTimeOffset ShippedAtUtc);
internal sealed class PhysicalStockAudit
{
    public Guid SkuId { get; init; }
    public int Capacity { get; init; }
    public int Reserved { get; init; }
    public int Sold { get; init; }
    public int Damaged { get; init; }
    public long ReservedFromOrders { get; init; }
    public long SoldFromOrders { get; init; }
    public long DamagedFromOrders { get; init; }
    public bool Balanced => Reserved == ReservedFromOrders && Sold == SoldFromOrders && Damaged == DamagedFromOrders;
}

/// <summary>实物与数字库存独立。在同租户产品内以版本及库存条件争用预占。</summary>
internal static class PhysicalSql
{
    private const string Scope = "TenantId = @TenantId AND ProductCode = @ProductCode";
    private const string SkuColumns = "Id, WarehouseId, Title, Price, Capacity, Reserved, Sold, Damaged, MaxQuantity, IsListed, Version";
    private const string OrderColumns = "Id, UserId, SkuId, WarehouseId, ProgramId, AdmissionVersion, Version, Quantity, UnitPrice, EvidenceId, Status, CreatedAtUtc";


    internal static readonly SqlStatement AddWarehouse = new("mall.physical_add_warehouse", """
        INSERT INTO fn_mall_warehouse (Id, TenantId, ProductCode, Code, RegionCode, OperatorId)
        VALUES (@Id, @TenantId, @ProductCode, @Code, @RegionCode, @OperatorId)
        """, SqlDataScope.TenantRequired, SqlTenantBinding.CurrentTenantId);
    internal static readonly SqlStatement WarehouseByCode = new("mall.physical_warehouse_code",
        $"SELECT Id, Code, RegionCode, OperatorId FROM fn_mall_warehouse WHERE {Scope} AND Code = @Code", SqlDataScope.TenantRequired, SqlTenantBinding.CurrentTenantId);
    internal static readonly SqlStatement Warehouse = new("mall.physical_warehouse",
        $"SELECT Id, Code, RegionCode, OperatorId FROM fn_mall_warehouse WHERE {Scope} AND Id = @Id", SqlDataScope.TenantRequired, SqlTenantBinding.CurrentTenantId);
    private const string WarehouseList = $"SELECT Id, Code, RegionCode, OperatorId FROM fn_mall_warehouse WHERE {Scope} AND (OperatorId = @OperatorId OR @Manage = 1) ORDER BY Code, Id";
    internal static readonly SqlStatement WarehousesFetch = new("mall.physical_warehouses_fetch", WarehouseList + " OFFSET @Skip ROWS FETCH NEXT 20 ROWS ONLY", SqlDataScope.TenantRequired, SqlTenantBinding.CurrentTenantId);
    internal static readonly SqlStatement WarehousesLimit = new("mall.physical_warehouses_limit", WarehouseList + " LIMIT 20 OFFSET @Skip", SqlDataScope.TenantRequired, SqlTenantBinding.CurrentTenantId);

    internal static readonly SqlStatement AddSku = new("mall.physical_add_sku", """
        INSERT INTO fn_mall_physical_sku
            (Id, TenantId, ProductCode, RequestId, WarehouseId, Title, Price, Capacity, Reserved, Sold, Damaged, MaxQuantity, IsListed, Version)
        VALUES (@Id, @TenantId, @ProductCode, @RequestId, @WarehouseId, @Title, @Price, @Capacity, 0, 0, 0, @MaxQuantity, 1, 1)
        """, SqlDataScope.TenantRequired, SqlTenantBinding.CurrentTenantId);
    internal static readonly SqlStatement Sku = new("mall.physical_sku",
        $"SELECT {SkuColumns} FROM fn_mall_physical_sku WHERE {Scope} AND Id = @Id", SqlDataScope.TenantRequired, SqlTenantBinding.CurrentTenantId);
    internal static readonly SqlStatement SkuByRequest = new("mall.physical_sku_request",
        $"SELECT {SkuColumns} FROM fn_mall_physical_sku WHERE {Scope} AND RequestId = @RequestId", SqlDataScope.TenantRequired, SqlTenantBinding.CurrentTenantId);
    internal static readonly SqlStatement CatalogFetch = new("mall.physical_catalog_fetch",
        $"SELECT {SkuColumns} FROM fn_mall_physical_sku WHERE {Scope} AND (IsListed = 1 OR @Manage = 1) ORDER BY Id OFFSET @Skip ROWS FETCH NEXT 20 ROWS ONLY", SqlDataScope.TenantRequired, SqlTenantBinding.CurrentTenantId);
    internal static readonly SqlStatement CatalogLimit = new("mall.physical_catalog_limit",
        $"SELECT {SkuColumns} FROM fn_mall_physical_sku WHERE {Scope} AND (IsListed = 1 OR @Manage = 1) ORDER BY Id LIMIT 20 OFFSET @Skip", SqlDataScope.TenantRequired, SqlTenantBinding.CurrentTenantId);
    internal static readonly SqlStatement Revise = new("mall.physical_revise", $"""
        UPDATE fn_mall_physical_sku SET Price = @Price, Capacity = @Capacity, IsListed = @IsListed, Version = Version + 1
        WHERE {Scope} AND Id = @Id AND Version = @Version AND Reserved + Sold + Damaged <= @Capacity
        """, SqlDataScope.TenantRequired, SqlTenantBinding.CurrentTenantId);
    internal static readonly SqlStatement Reserve = new("mall.physical_reserve", $"""
        UPDATE fn_mall_physical_sku SET Reserved = Reserved + @Quantity
        WHERE {Scope} AND Id = @Id AND Version = @Version AND Price = @Price
          AND IsListed = 1 AND @Quantity <= MaxQuantity AND @Quantity <= Capacity - Reserved - Sold - Damaged
        """, SqlDataScope.TenantRequired, SqlTenantBinding.CurrentTenantId);
    internal static readonly SqlStatement Release = new("mall.physical_release", $"""
        UPDATE fn_mall_physical_sku SET Reserved = Reserved - @Quantity
        WHERE {Scope} AND Id = @Id AND Reserved >= @Quantity
        """, SqlDataScope.TenantRequired, SqlTenantBinding.CurrentTenantId);
    internal static readonly SqlStatement ShipStock = new("mall.physical_ship_stock", $"""
        UPDATE fn_mall_physical_sku SET Reserved = Reserved - @Quantity, Sold = Sold + @Quantity
        WHERE {Scope} AND Id = @Id AND Reserved >= @Quantity
        """, SqlDataScope.TenantRequired, SqlTenantBinding.CurrentTenantId);
    // 一条租户仓库内查询从成组件与已确认的售后还原库存，不用各页面的交易统计回填库存。
    internal static readonly SqlStatement AuditStock = new("mall.physical_audit_stock", """
        SELECT s.Id AS SkuId, s.Capacity, s.Reserved, s.Sold, s.Damaged,
          SUM(CAST(CASE WHEN u.Status = 'Reserved' OR (u.Status = 'Refunding' AND u.ShipmentId IS NULL) THEN 1 ELSE 0 END AS decimal(19,0))) AS ReservedFromOrders,
          SUM(CAST(CASE WHEN u.Status IN ('Shipped','Delivered') OR (u.Status = 'Refunding' AND u.ShipmentId IS NOT NULL) THEN 1 ELSE 0 END AS decimal(19,0))) AS SoldFromOrders,
          SUM(CAST(CASE WHEN u.Status = 'Refunded' AND a.Disposition = 'Damaged' THEN 1 ELSE 0 END AS decimal(19,0))) AS DamagedFromOrders
        FROM fn_mall_physical_sku s
        LEFT JOIN fn_mall_physical_order r ON r.TenantId = s.TenantId AND r.ProductCode = s.ProductCode AND r.SkuId = s.Id
        LEFT JOIN fn_mall_physical_unit u ON u.TenantId = r.TenantId AND u.ProductCode = r.ProductCode AND u.OrderId = r.Id
        LEFT JOIN fn_mall_after_sale a ON a.TenantId = u.TenantId AND a.ProductCode = u.ProductCode
          AND a.OrderId = u.OrderId AND a.UnitNo = u.UnitNo AND a.Status = 'Settled'
        WHERE s.TenantId = @TenantId AND s.ProductCode = @ProductCode AND s.WarehouseId = @WarehouseId AND s.Id = @Id
        GROUP BY s.Id, s.Capacity, s.Reserved, s.Sold, s.Damaged
        """, SqlDataScope.TenantRequired, SqlTenantBinding.CurrentTenantId);

    internal static readonly SqlStatement AddOrder = new("mall.physical_add_order", """
        INSERT INTO fn_mall_physical_order
            (Id, TenantId, ProductCode, UserId, RequestId, SkuId, WarehouseId, ProgramId, AdmissionVersion,
             Version, Quantity, UnitPrice, EvidenceId, Status, SlotId, CreatedAtUtc, FulfillmentVersion)
        VALUES
            (@Id, @TenantId, @ProductCode, @UserId, @RequestId, @SkuId, @WarehouseId, @ProgramId, @AdmissionVersion,
             @Version, @Quantity, @UnitPrice, @EvidenceId, 'Pending', @UserId, @CreatedAtUtc, 1)
        """, SqlDataScope.TenantRequired, SqlTenantBinding.CurrentTenantId);
    internal static readonly SqlStatement Order = new("mall.physical_order",
        $"SELECT {OrderColumns} FROM fn_mall_physical_order WHERE {Scope} AND Id = @Id", SqlDataScope.TenantRequired, SqlTenantBinding.CurrentTenantId);
    internal static readonly SqlStatement OrderByRequest = new("mall.physical_order_request",
        $"SELECT {OrderColumns} FROM fn_mall_physical_order WHERE {Scope} AND RequestId = @RequestId", SqlDataScope.TenantRequired, SqlTenantBinding.CurrentTenantId);
    internal static readonly SqlStatement HasSlot = new("mall.physical_slot",
        $"SELECT COUNT(*) FROM fn_mall_physical_order WHERE {Scope} AND SkuId = @SkuId AND SlotId = @UserId", SqlDataScope.TenantRequired, SqlTenantBinding.CurrentTenantId);
    private const string OrderList = $"SELECT {OrderColumns} FROM fn_mall_physical_order WHERE {Scope}";
    private const string MyOrderList = OrderList + " AND UserId = @UserId ORDER BY CreatedAtUtc DESC, Id";
    private const string WarehouseOrderList = OrderList + " AND WarehouseId = @WarehouseId AND Status IN ('Ready','Completed') ORDER BY CreatedAtUtc DESC, Id";
    internal static readonly SqlStatement MyOrdersFetch = new("mall.physical_my_orders_fetch", MyOrderList + " OFFSET @Skip ROWS FETCH NEXT 20 ROWS ONLY", SqlDataScope.TenantRequired, SqlTenantBinding.CurrentTenantId);
    internal static readonly SqlStatement MyOrdersLimit = new("mall.physical_my_orders_limit", MyOrderList + " LIMIT 20 OFFSET @Skip", SqlDataScope.TenantRequired, SqlTenantBinding.CurrentTenantId);
    internal static readonly SqlStatement WarehouseOrdersFetch = new("mall.physical_warehouse_orders_fetch", WarehouseOrderList + " OFFSET @Skip ROWS FETCH NEXT 20 ROWS ONLY", SqlDataScope.TenantRequired, SqlTenantBinding.CurrentTenantId);
    internal static readonly SqlStatement WarehouseOrdersLimit = new("mall.physical_warehouse_orders_limit", WarehouseOrderList + " LIMIT 20 OFFSET @Skip", SqlDataScope.TenantRequired, SqlTenantBinding.CurrentTenantId);
    internal static readonly SqlStatement Advance = new("mall.physical_advance", $"""
        UPDATE fn_mall_physical_order SET Status = @NextStatus, SlotId = @SlotId
        WHERE {Scope} AND Id = @Id AND Status = @Status
        """, SqlDataScope.TenantRequired, SqlTenantBinding.CurrentTenantId);

    internal static readonly SqlStatement AddUnit = new("mall.physical_add_unit", """
        INSERT INTO fn_mall_physical_unit (Id, TenantId, ProductCode, OrderId, UnitNo, Status)
        VALUES (@Id, @TenantId, @ProductCode, @OrderId, @UnitNo, 'Reserved')
        """, SqlDataScope.TenantRequired, SqlTenantBinding.CurrentTenantId);
    internal static readonly SqlStatement CloseUnit = new("mall.physical_close_unit", $"""
        UPDATE fn_mall_physical_unit SET Status = 'Closed'
        WHERE {Scope} AND OrderId = @OrderId AND UnitNo = @UnitNo AND Status = 'Reserved'
        """, SqlDataScope.TenantRequired, SqlTenantBinding.CurrentTenantId);
    internal static readonly SqlStatement ShipUnit = new("mall.physical_ship_unit", $"""
        UPDATE fn_mall_physical_unit SET Status = 'Shipped', ShipmentId = @ShipmentId
        WHERE {Scope} AND OrderId = @OrderId AND UnitNo = @UnitNo AND Status = 'Reserved' AND ShipmentId IS NULL
        """, SqlDataScope.TenantRequired, SqlTenantBinding.CurrentTenantId);
    internal static readonly SqlStatement DeliverUnit = new("mall.physical_deliver_unit", $"""
        UPDATE fn_mall_physical_unit SET Status = 'Delivered'
        WHERE {Scope} AND OrderId = @OrderId AND UnitNo = @UnitNo AND Status = 'Shipped' AND ShipmentId = @ShipmentId
        """, SqlDataScope.TenantRequired, SqlTenantBinding.CurrentTenantId);
    internal static readonly SqlStatement ShipmentUnits = new("mall.physical_shipment_units", $"""
        SELECT UnitNo, Status FROM fn_mall_physical_unit
        WHERE {Scope} AND OrderId = @OrderId AND ShipmentId = @ShipmentId ORDER BY UnitNo
        """, SqlDataScope.TenantRequired, SqlTenantBinding.CurrentTenantId);
    internal static readonly SqlStatement OpenUnits = new("mall.physical_open_units", $"""
        SELECT COUNT(*) FROM fn_mall_physical_unit
        WHERE {Scope} AND OrderId = @OrderId AND Status NOT IN ('Delivered', 'Refunded')
        """, SqlDataScope.TenantRequired, SqlTenantBinding.CurrentTenantId);
    internal static readonly SqlStatement NonRefundedUnits = new("mall.physical_non_refunded_units", $"""
        SELECT COUNT(*) FROM fn_mall_physical_unit WHERE {Scope} AND OrderId = @OrderId AND Status <> 'Refunded'
        """, SqlDataScope.TenantRequired, SqlTenantBinding.CurrentTenantId);

    private const string ShipmentColumns = "Id, OrderId, Carrier, TrackingNumber, Status, ShippedAtUtc";
    internal static readonly SqlStatement AddShipment = new("mall.physical_add_shipment", """
        INSERT INTO fn_mall_shipment (Id, TenantId, ProductCode, OrderId, RequestId, Carrier, TrackingNumber, CreatedById, Status, ShippedAtUtc)
        VALUES (@Id, @TenantId, @ProductCode, @OrderId, @RequestId, @Carrier, @TrackingNumber, @OperatorId, 'Shipped', @ShippedAtUtc)
        """, SqlDataScope.TenantRequired, SqlTenantBinding.CurrentTenantId);
    internal static readonly SqlStatement ShipmentByRequest = new("mall.physical_shipment_request",
        $"SELECT {ShipmentColumns} FROM fn_mall_shipment WHERE {Scope} AND RequestId = @RequestId", SqlDataScope.TenantRequired, SqlTenantBinding.CurrentTenantId);
    internal static readonly SqlStatement Shipment = new("mall.physical_shipment",
        $"SELECT {ShipmentColumns} FROM fn_mall_shipment WHERE {Scope} AND OrderId = @OrderId AND Id = @Id", SqlDataScope.TenantRequired, SqlTenantBinding.CurrentTenantId);
    internal static readonly SqlStatement Shipments = new("mall.physical_shipments",
        $"SELECT {ShipmentColumns} FROM fn_mall_shipment WHERE {Scope} AND OrderId = @OrderId ORDER BY ShippedAtUtc, Id", SqlDataScope.TenantRequired, SqlTenantBinding.CurrentTenantId);
    internal static readonly SqlStatement Sign = new("mall.physical_sign", $"""
        UPDATE fn_mall_shipment SET Status = 'Delivered', SignedAtUtc = @SignedAtUtc, SignedById = @UserId
        WHERE {Scope} AND OrderId = @OrderId AND Id = @Id AND Status = 'Shipped'
        """, SqlDataScope.TenantRequired, SqlTenantBinding.CurrentTenantId);
    internal static readonly SqlStatement TouchReady = new("mall.physical_ready_lock", $"""
        UPDATE fn_mall_physical_order SET FulfillmentVersion = FulfillmentVersion + 1
        WHERE {Scope} AND Id = @Id AND Status = 'Ready'
        """, SqlDataScope.TenantRequired, SqlTenantBinding.CurrentTenantId);
    internal static readonly SqlStatement TouchFulfillment = new("mall.physical_fulfillment_lock", $"""
        UPDATE fn_mall_physical_order SET FulfillmentVersion = FulfillmentVersion + 1
        WHERE {Scope} AND Id = @Id AND Status IN ('Ready', 'Completed')
        """, SqlDataScope.TenantRequired, SqlTenantBinding.CurrentTenantId);
    internal static readonly SqlStatement Complete = new("mall.physical_complete", $"""
        UPDATE fn_mall_physical_order SET Status = 'Completed', SlotId = @SlotId, FulfillmentVersion = FulfillmentVersion + 1
        WHERE {Scope} AND Id = @Id AND Status IN ('Ready', 'Completed')
        """, SqlDataScope.TenantRequired, SqlTenantBinding.CurrentTenantId);

    internal static readonly SqlStatement AddAddress = new("mall.physical_add_address", """
        INSERT INTO fn_mall_address (Id, TenantId, ProductCode, Ciphertext, RetainUntilUtc)
        VALUES (@Id, @TenantId, @ProductCode, @Ciphertext, @RetainUntilUtc)
        """, SqlDataScope.TenantRequired, SqlTenantBinding.CurrentTenantId);
    internal static readonly SqlStatement Address = new("mall.physical_address",
        $"SELECT Ciphertext FROM fn_mall_address WHERE {Scope} AND Id = @Id AND RetainUntilUtc > @NowUtc", SqlDataScope.TenantRequired, SqlTenantBinding.CurrentTenantId);
    internal static readonly SqlStatement AddressAccess = new("mall.physical_address_access", """
        INSERT INTO fn_mall_address_access (Id, TenantId, ProductCode, OrderId, WarehouseId, OperatorId, CreatedAtUtc)
        VALUES (@Id, @TenantId, @ProductCode, @OrderId, @WarehouseId, @OperatorId, @CreatedAtUtc)
        """, SqlDataScope.TenantRequired, SqlTenantBinding.CurrentTenantId);
    private const string Due = """
        SELECT a.Id FROM fn_mall_address a
        JOIN fn_mall_physical_order r ON r.TenantId = a.TenantId AND r.ProductCode = a.ProductCode AND r.Id = a.Id
        WHERE a.TenantId = @TenantId AND a.ProductCode = @ProductCode AND a.RetainUntilUtc <= @NowUtc
            AND r.Status IN ('Cancelled', 'Declined', 'Completed')
        ORDER BY a.RetainUntilUtc, a.Id
        """;
    internal static readonly SqlStatement DueFetch = new("mall.physical_address_due_fetch", Due + " OFFSET 0 ROWS FETCH NEXT 100 ROWS ONLY", SqlDataScope.TenantRequired, SqlTenantBinding.CurrentTenantId);
    internal static readonly SqlStatement DueLimit = new("mall.physical_address_due_limit", Due + " LIMIT 100", SqlDataScope.TenantRequired, SqlTenantBinding.CurrentTenantId);
    internal static readonly SqlStatement RemoveAddress = new("mall.physical_remove_address", $"""
        DELETE FROM fn_mall_address WHERE {Scope} AND Id = @Id AND RetainUntilUtc <= @NowUtc
          AND EXISTS (
              SELECT 1 FROM fn_mall_physical_order r WHERE r.TenantId = @TenantId AND r.ProductCode = @ProductCode
                  AND r.Id = @Id AND r.Status IN ('Cancelled', 'Declined', 'Completed')
          )
        """, SqlDataScope.TenantRequired, SqlTenantBinding.CurrentTenantId);
}
