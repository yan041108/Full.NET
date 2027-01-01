using Full.NET.Data.Abstractions;

namespace Full.NET.Modules.Mall.Persistence;

internal sealed record PhysicalSaleRow(Guid Id, Guid OrderId, int UnitNo, Guid ApplicantId, string Kind, string Status,
    string? Disposition, string? ReceiptRef, Guid? OperatorId, DateTimeOffset CreatedAtUtc);

/// <summary>售后凭证只针对原件，重复申请和未取得有权结论的发货或退货互相隔离。</summary>
internal static class PhysicalSaleSql
{
    private const string Scope = "TenantId = @TenantId AND ProductCode = @ProductCode";
    private const string Columns = "Id, OrderId, UnitNo, ApplicantId, Kind, Status, Disposition, ReceiptRef, OperatorId, CreatedAtUtc";


    internal static readonly SqlStatement Add = new("mall.physical_sale_add", """
        INSERT INTO fn_mall_after_sale
            (Id, TenantId, ProductCode, OrderId, RequestId, UnitNo, ApplicantId, Kind, Status, SlotId, CreatedAtUtc)
        VALUES
            (@Id, @TenantId, @ProductCode, @OrderId, @RequestId, @UnitNo, @ApplicantId, @Kind, 'Pending', @OrderId, @CreatedAtUtc)
        """, SqlDataScope.TenantRequired, SqlTenantBinding.CurrentTenantId);
    internal static readonly SqlStatement ByRequest = new("mall.physical_sale_request",
        $"SELECT {Columns} FROM fn_mall_after_sale WHERE {Scope} AND RequestId = @RequestId", SqlDataScope.TenantRequired, SqlTenantBinding.CurrentTenantId);
    internal static readonly SqlStatement Find = new("mall.physical_sale_find",
        $"SELECT {Columns} FROM fn_mall_after_sale WHERE {Scope} AND Id = @Id", SqlDataScope.TenantRequired, SqlTenantBinding.CurrentTenantId);
    private const string History = $"SELECT {Columns} FROM fn_mall_after_sale WHERE {Scope} AND OrderId = @OrderId ORDER BY CreatedAtUtc DESC, Id";
    internal static readonly SqlStatement ListFetch = new("mall.physical_sale_list_fetch", History + " OFFSET @Skip ROWS FETCH NEXT 20 ROWS ONLY", SqlDataScope.TenantRequired, SqlTenantBinding.CurrentTenantId);
    internal static readonly SqlStatement ListLimit = new("mall.physical_sale_list_limit", History + " LIMIT 20 OFFSET @Skip", SqlDataScope.TenantRequired, SqlTenantBinding.CurrentTenantId);
    internal static readonly SqlStatement Review = new("mall.physical_sale_review", $"""
        UPDATE fn_mall_after_sale SET Status = @NextStatus, SlotId = @SlotId, Disposition = @Disposition,
            ReceiptRef = @ReceiptRef, OperatorId = @OperatorId, ReviewedAtUtc = @ReviewedAtUtc
        WHERE {Scope} AND OrderId = @OrderId AND Id = @Id AND Status = 'Pending' AND ApplicantId <> @OperatorId
        """, SqlDataScope.TenantRequired, SqlTenantBinding.CurrentTenantId);
    internal static readonly SqlStatement Settle = new("mall.physical_sale_settle", $"""
        UPDATE fn_mall_after_sale SET Status = 'Settled'
        WHERE {Scope} AND OrderId = @OrderId AND Id = @Id AND Status = 'Approved'
        """, SqlDataScope.TenantRequired, SqlTenantBinding.CurrentTenantId);
    internal static readonly SqlStatement UnitState = new("mall.physical_sale_unit_state", $"""
        SELECT Status FROM fn_mall_physical_unit WHERE {Scope} AND OrderId = @OrderId AND UnitNo = @UnitNo
        """, SqlDataScope.TenantRequired, SqlTenantBinding.CurrentTenantId);
    internal static readonly SqlStatement OpenUnitRefund = new("mall.physical_sale_open_unit_refund", $"""
        UPDATE fn_mall_physical_unit SET Status = 'Refunding'
        WHERE {Scope} AND OrderId = @OrderId AND UnitNo = @UnitNo AND Status = @Status
        """, SqlDataScope.TenantRequired, SqlTenantBinding.CurrentTenantId);
    internal static readonly SqlStatement CloseUnitRefund = new("mall.physical_sale_close_unit_refund", $"""
        UPDATE fn_mall_physical_unit SET Status = 'Refunded'
        WHERE {Scope} AND OrderId = @OrderId AND UnitNo = @UnitNo AND Status = 'Refunding'
        """, SqlDataScope.TenantRequired, SqlTenantBinding.CurrentTenantId);
    internal static readonly SqlStatement ReturnStock = new("mall.physical_sale_return_stock", $"""
        UPDATE fn_mall_physical_sku SET Sold = Sold - 1, Damaged = Damaged + @Damaged
        WHERE {Scope} AND Id = @Id AND Sold > 0
        """, SqlDataScope.TenantRequired, SqlTenantBinding.CurrentTenantId);
}
