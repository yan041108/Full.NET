using Full.NET.Data.Abstractions;

namespace Full.NET.Modules.Mall.Persistence;

/// <summary>目录投影不读取付费正文。个人内容必须持有同一产品已完成的订单。</summary>
internal static class MallSql
{
    internal static readonly SqlStatement AddSku = new(
        "mall.add_sku", """
        INSERT INTO fn_mall_sku (Id, TenantId, ProductCode, RequestId, CreatedById, Category, Title, BodyText, Price, Capacity, Reserved, Sold, IsListed, Version, CreatedAtUtc)
        VALUES (@Id, @TenantId, @ProductCode, @RequestId, @CreatedById, @Category, @Title, @BodyText, @Price, @Capacity, @Reserved, @Sold, @IsListed, @Version, @CreatedAtUtc)
        """, SqlDataScope.TenantRequired, SqlTenantBinding.CurrentTenantId);

    internal static readonly SqlStatement AddOrder = new(
        "mall.add_order", """
        INSERT INTO fn_mall_redemption (Id, TenantId, ProductCode, ProgramId, UserId, RequestId, SkuId, SlotId, Version, AdmissionVersion, Price, Status, EvidenceId, CreatedAtUtc)
        VALUES (@Id, @TenantId, @ProductCode, @ProgramId, @UserId, @RequestId, @SkuId, @SlotId, @Version, @AdmissionVersion, @Price, @Status, @EvidenceId, @CreatedAtUtc)
        """, SqlDataScope.TenantRequired, SqlTenantBinding.CurrentTenantId);

    internal static readonly SqlStatement BySku = new(
        "mall.by_sku", """
        SELECT Id, TenantId, ProductCode, RequestId, CreatedById, Category, Title, Price, Capacity, Reserved, Sold, IsListed, Version, CreatedAtUtc
        FROM fn_mall_sku WHERE TenantId = @TenantId AND ProductCode = @ProductCode AND Id = @Id
        """, SqlDataScope.TenantRequired, SqlTenantBinding.CurrentTenantId);

    internal static readonly SqlStatement ByKey = new(
        "mall.by_key", """
        SELECT Id, TenantId, ProductCode, RequestId, CreatedById, Category, Title, Price, Capacity, Reserved, Sold, IsListed, Version, CreatedAtUtc
        FROM fn_mall_sku WHERE TenantId = @TenantId AND ProductCode = @ProductCode AND RequestId = @RequestId
        """, SqlDataScope.TenantRequired, SqlTenantBinding.CurrentTenantId);

    internal static readonly SqlStatement ByOrder = new(
        "mall.by_order", """
        SELECT r.Id, r.TenantId, r.ProductCode, r.ProgramId, r.UserId, r.RequestId, r.SkuId, r.SlotId, r.Version, r.AdmissionVersion, r.Price, r.Status, r.EvidenceId, r.CreatedAtUtc, s.Title
        FROM fn_mall_redemption r
        JOIN fn_mall_sku s ON s.TenantId = r.TenantId AND s.ProductCode = r.ProductCode AND s.Id = r.SkuId
        WHERE r.TenantId = @TenantId AND r.ProductCode = @ProductCode AND r.Id = @Id
        """, SqlDataScope.TenantRequired, SqlTenantBinding.CurrentTenantId);

    internal static readonly SqlStatement ByRequest = new(
        "mall.by_request", """
        SELECT r.Id, r.TenantId, r.ProductCode, r.ProgramId, r.UserId, r.RequestId, r.SkuId, r.SlotId, r.Version, r.AdmissionVersion, r.Price, r.Status, r.EvidenceId, r.CreatedAtUtc, s.Title
        FROM fn_mall_redemption r
        JOIN fn_mall_sku s ON s.TenantId = r.TenantId AND s.ProductCode = r.ProductCode AND s.Id = r.SkuId
        WHERE r.TenantId = @TenantId AND r.ProductCode = @ProductCode AND r.RequestId = @RequestId
        """, SqlDataScope.TenantRequired, SqlTenantBinding.CurrentTenantId);

    internal static readonly SqlStatement HasSlot = new(
        "mall.has_slot", """
        SELECT COUNT(*) FROM fn_mall_redemption
        WHERE TenantId = @TenantId AND ProductCode = @ProductCode AND SkuId = @SkuId AND SlotId = @UserId
        """, SqlDataScope.TenantRequired, SqlTenantBinding.CurrentTenantId);

    internal static readonly SqlStatement Revise = new(
        "mall.revise", """
        UPDATE fn_mall_sku SET Price = @Price, Capacity = @Capacity, IsListed = @IsListed, Version = Version + 1
        WHERE TenantId = @TenantId AND ProductCode = @ProductCode AND Id = @Id AND Version = @Version AND Reserved + Sold <= @Capacity
        """, SqlDataScope.TenantRequired, SqlTenantBinding.CurrentTenantId);

    internal static readonly SqlStatement Reserve = new(
        "mall.reserve", """
        UPDATE fn_mall_sku SET Reserved = Reserved + 1
        WHERE TenantId = @TenantId AND ProductCode = @ProductCode AND Id = @Id AND Version = @Version AND Price = @Price
            AND IsListed = 1 AND Reserved + Sold < Capacity
        """, SqlDataScope.TenantRequired, SqlTenantBinding.CurrentTenantId);

    internal static readonly SqlStatement Finish = new(
        "mall.finish", """
        UPDATE fn_mall_sku SET Reserved = Reserved - 1, Sold = Sold + @Units
        WHERE TenantId = @TenantId AND ProductCode = @ProductCode AND Id = @Id AND Reserved > 0
        """, SqlDataScope.TenantRequired, SqlTenantBinding.CurrentTenantId);

    internal static readonly SqlStatement Advance = new(
        "mall.advance", """
        UPDATE fn_mall_redemption SET Status = @NextStatus, SlotId = @SlotId
        WHERE TenantId = @TenantId AND ProductCode = @ProductCode AND Id = @Id AND Status = @Status AND UserId = @UserId
        """, SqlDataScope.TenantRequired, SqlTenantBinding.CurrentTenantId);

    internal static readonly SqlStatement DecideReading = new(
        "mall.decide_reading", """
        INSERT INTO fn_mall_reading (Id, TenantId, ProductCode, OrderId, UserId, Decision, CreatedAtUtc)
        VALUES (@Id, @TenantId, @ProductCode, @OrderId, @UserId, @Decision, @CreatedAtUtc)
        """, SqlDataScope.TenantRequired, SqlTenantBinding.CurrentTenantId);

    internal static readonly SqlStatement Revocation = new(
        "mall.revocation", """
        SELECT Id FROM fn_mall_reading WHERE TenantId = @TenantId AND ProductCode = @ProductCode
            AND OrderId = @OrderId AND UserId = @UserId AND Decision = 'Revoked'
        """, SqlDataScope.TenantRequired, SqlTenantBinding.CurrentTenantId);

    internal static readonly SqlStatement Restock = new(
        "mall.restock", """
        UPDATE fn_mall_sku SET Sold = Sold - 1
        WHERE TenantId = @TenantId AND ProductCode = @ProductCode AND Id = @Id AND Sold > 0
        """, SqlDataScope.TenantRequired, SqlTenantBinding.CurrentTenantId);

    internal static readonly SqlStatement PublicationText = new(
        "mall.publication_text", """
        SELECT BodyText FROM fn_mall_sku WHERE TenantId = @TenantId AND ProductCode = @ProductCode
            AND Id = @Id AND CreatedById = @UserId
        """, SqlDataScope.TenantRequired, SqlTenantBinding.CurrentTenantId);

    internal static readonly SqlStatement Content = new(
        "mall.content", """
        SELECT s.BodyText FROM fn_mall_sku s
        JOIN fn_mall_redemption r ON r.TenantId = s.TenantId AND r.ProductCode = s.ProductCode AND r.SkuId = s.Id
        WHERE s.TenantId = @TenantId AND s.ProductCode = @ProductCode AND r.Id = @Id AND r.UserId = @UserId AND r.Status IN ('Completed', 'Appealed', 'AppealDenied')
        """, SqlDataScope.TenantRequired, SqlTenantBinding.CurrentTenantId);

    internal static readonly SqlStatement CatalogFetch = new(
        "mall.catalog_fetch", """
        SELECT Id, TenantId, ProductCode, RequestId, CreatedById, Category, Title, Price, Capacity, Reserved, Sold, IsListed, Version, CreatedAtUtc
        FROM fn_mall_sku WHERE TenantId = @TenantId AND ProductCode = @ProductCode AND (IsListed = 1 OR @Manage = 1)
        ORDER BY CreatedAtUtc DESC, Id OFFSET @Skip ROWS FETCH NEXT 20 ROWS ONLY
        """, SqlDataScope.TenantRequired, SqlTenantBinding.CurrentTenantId);

    internal static readonly SqlStatement CatalogLimit = new(
        "mall.catalog_limit", """
        SELECT Id, TenantId, ProductCode, RequestId, CreatedById, Category, Title, Price, Capacity, Reserved, Sold, IsListed, Version, CreatedAtUtc
        FROM fn_mall_sku WHERE TenantId = @TenantId AND ProductCode = @ProductCode AND (IsListed = 1 OR @Manage = 1)
        ORDER BY CreatedAtUtc DESC, Id LIMIT 20 OFFSET @Skip
        """, SqlDataScope.TenantRequired, SqlTenantBinding.CurrentTenantId);

    internal static readonly SqlStatement HistoryFetch = new(
        "mall.history_fetch", """
        SELECT r.Id, r.TenantId, r.ProductCode, r.ProgramId, r.UserId, r.RequestId, r.SkuId, r.SlotId, r.Version, r.AdmissionVersion, r.Price, r.Status, r.EvidenceId, r.CreatedAtUtc, s.Title
        FROM fn_mall_redemption r
        JOIN fn_mall_sku s ON s.TenantId = r.TenantId AND s.ProductCode = r.ProductCode AND s.Id = r.SkuId
        WHERE r.TenantId = @TenantId AND r.ProductCode = @ProductCode AND r.UserId = @UserId
        ORDER BY r.CreatedAtUtc DESC, r.Id OFFSET @Skip ROWS FETCH NEXT 20 ROWS ONLY
        """, SqlDataScope.TenantRequired, SqlTenantBinding.CurrentTenantId);

    internal static readonly SqlStatement HistoryLimit = new(
        "mall.history_limit", """
        SELECT r.Id, r.TenantId, r.ProductCode, r.ProgramId, r.UserId, r.RequestId, r.SkuId, r.SlotId, r.Version, r.AdmissionVersion, r.Price, r.Status, r.EvidenceId, r.CreatedAtUtc, s.Title
        FROM fn_mall_redemption r
        JOIN fn_mall_sku s ON s.TenantId = r.TenantId AND s.ProductCode = r.ProductCode AND s.Id = r.SkuId
        WHERE r.TenantId = @TenantId AND r.ProductCode = @ProductCode AND r.UserId = @UserId
        ORDER BY r.CreatedAtUtc DESC, r.Id LIMIT 20 OFFSET @Skip
        """, SqlDataScope.TenantRequired, SqlTenantBinding.CurrentTenantId);
}
