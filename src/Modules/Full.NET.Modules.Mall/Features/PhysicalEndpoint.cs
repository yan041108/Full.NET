using Full.NET.Abstractions.Results;
using Full.NET.Hosting.Api;
using Full.NET.Modules.Identity.Contracts;
using Full.NET.Modules.Mall.Persistence;
using Full.NET.Modules.Points.Contracts;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.HttpLogging;
using Microsoft.AspNetCore.Routing;

namespace Full.NET.Modules.Mall.Features;

/// <summary>实物接口单独授权。地址只在精确授权的原仓库入口返回。</summary>
internal static class PhysicalEndpoint
{
    internal static void Map(IEndpointRouteBuilder endpoints)
    {
        var group = endpoints.MapGroup("/api/v1/mall/physical").WithTags("MallPhysical").WithHttpLogging(HttpLoggingFields.None);

        group.MapPost("/warehouses", (WarehouseInput input, HttpContext http, MallAccess guard, PhysicalMallService service,
            IApiResultMapper mapper, CancellationToken token) => RespondAsync(http, guard, mapper,
            owner => service.CreateWarehouseAsync(owner, input, token), token))
            .WithName("mallPhysicalWarehouseCreate").Produces<WarehouseRow>().RequireAuthorization(Policy(MallAuthorizationContributor.Warehouses));

        group.MapGet("/warehouses", (int? page, HttpContext http, MallAccess guard, PhysicalMallService service,
            IApiResultMapper mapper, CancellationToken token) => RespondAsync(http, guard, mapper,
            owner => service.WarehousesAsync(owner, page ?? 1, true, token), token))
            .WithName("mallPhysicalWarehouses").Produces<WarehouseRow[]>().RequireAuthorization(Policy(MallAuthorizationContributor.Warehouses));

        group.MapGet("/my-warehouses", (int? page, HttpContext http, MallAccess guard, PhysicalMallService service,
            IApiResultMapper mapper, CancellationToken token) => RespondAsync(http, guard, mapper,
            owner => service.WarehousesAsync(owner, page ?? 1, false, token), token))
            .WithName("mallPhysicalMyWarehouses").Produces<WarehouseRow[]>().RequireAuthorization(Policy(MallAuthorizationContributor.Ship));

        group.MapGet("/review-warehouses", (int? page, HttpContext http, MallAccess guard, PhysicalMallService service,
            IApiResultMapper mapper, CancellationToken token) => RespondAsync(http, guard, mapper,
            owner => service.WarehousesAsync(owner, page ?? 1, false, token), token))
            .WithName("mallPhysicalReviewWarehouses").Produces<WarehouseRow[]>().RequireAuthorization(Policy(MallAuthorizationContributor.PhysicalReview));

        group.MapGet("/inventory", (int? page, HttpContext http, MallAccess guard, PhysicalMallService service,
            IApiResultMapper mapper, CancellationToken token) => RespondAsync(http, guard, mapper,
            owner => service.CatalogAsync(owner, page ?? 1, true, token), token))
            .WithName("mallPhysicalInventory").Produces<PhysicalOffer[]>().RequireAuthorization(Policy(MallAuthorizationContributor.Inventory));

        group.MapPost("/inventory", (PhysicalPublication input, HttpContext http, MallAccess guard, PhysicalMallService service,
            IApiResultMapper mapper, CancellationToken token) => RespondAsync(http, guard, mapper,
            owner => service.PublishAsync(owner, input, token), token))
            .WithName("mallPhysicalPublish").Produces<PhysicalOffer>().RequireAuthorization(Policy(MallAuthorizationContributor.PhysicalPublish));

        group.MapPost("/inventory/{id:guid}/revisions", (Guid id, Revision input, HttpContext http, MallAccess guard, PhysicalMallService service,
            IApiResultMapper mapper, CancellationToken token) => RespondAsync(http, guard, mapper,
            owner => service.ReviseAsync(owner, id, input, token), token))
            .WithName("mallPhysicalRevise").Produces<PhysicalOffer>().RequireAuthorization(Policy(MallAuthorizationContributor.PhysicalRevise));

        group.MapGet("/warehouses/{warehouseId:guid}/inventory/{skuId:guid}/reconciliation", (Guid warehouseId, Guid skuId,
            HttpContext http, MallAccess guard, PhysicalMallService service, IApiResultMapper mapper, CancellationToken token) =>
            RespondAsync(http, guard, mapper, owner => service.AuditStockAsync(owner, warehouseId, skuId, token), token))
            .WithName("mallPhysicalReconcile").Produces<PhysicalStockAudit>()
            .RequireAuthorization(Policy(MallAuthorizationContributor.PhysicalReconcile));

        group.MapGet("/catalog", (int? page, HttpContext http, MallAccess guard, PhysicalMallService service,
            IApiResultMapper mapper, CancellationToken token) => RespondAsync(http, guard, mapper,
            owner => service.CatalogAsync(owner, page ?? 1, false, token), token))
            .WithName("mallPhysicalCatalog").Produces<PhysicalOffer[]>().RequireAuthorization(Policy(MallAuthorizationContributor.PhysicalCatalog));

        group.MapPost("/quotes", (PhysicalQuoteInput input, HttpContext http, MallAccess guard, PhysicalMallService service,
            IApiResultMapper mapper, CancellationToken token) => RespondAsync(http, guard, mapper,
            owner => service.QuoteAsync(owner, input, token), token))
            .WithName("mallPhysicalQuote").Produces<PhysicalQuote>()
            .RequireAuthorization(Policy(MallAuthorizationContributor.Quote), Policy("points.wallets.read"));

        group.MapPost("/orders", (PhysicalCheckout input, HttpContext http, MallAccess guard, PhysicalMallService service,
            IApiResultMapper mapper, CancellationToken token) => RespondAsync(http, guard, mapper,
            owner => service.PlaceAsync(owner, input, token), token))
            .WithName("mallPhysicalPlace").Produces<PhysicalOrder>().RequireAuthorization(Policy(MallAuthorizationContributor.Place));

        group.MapGet("/orders/{id:guid}", (Guid id, HttpContext http, MallAccess guard, PhysicalMallService service,
            IApiResultMapper mapper, CancellationToken token) => RespondAsync(http, guard, mapper,
            owner => service.GetAsync(owner, id, token), token))
            .WithName("mallPhysicalOrder").Produces<PhysicalOrder>().RequireAuthorization(Policy(MallAuthorizationContributor.Orders));

        group.MapGet("/orders", (int? page, HttpContext http, MallAccess guard, PhysicalMallService service,
            IApiResultMapper mapper, CancellationToken token) => RespondAsync(http, guard, mapper,
            owner => service.OrdersAsync(owner, null, page ?? 1, token), token))
            .WithName("mallPhysicalOrders").Produces<PhysicalOrder[]>().RequireAuthorization(Policy(MallAuthorizationContributor.Orders));

        group.MapGet("/warehouses/{id:guid}/orders", (Guid id, int? page, HttpContext http, MallAccess guard, PhysicalMallService service,
            IApiResultMapper mapper, CancellationToken token) => RespondAsync(http, guard, mapper,
            owner => service.OrdersAsync(owner, id, page ?? 1, token), token))
            .WithName("mallPhysicalWarehouseOrders").Produces<PhysicalOrder[]>().RequireAuthorization(Policy(MallAuthorizationContributor.Ship));

        group.MapGet("/warehouses/{id:guid}/review-orders", (Guid id, int? page, HttpContext http, MallAccess guard, PhysicalMallService service,
            IApiResultMapper mapper, CancellationToken token) => RespondAsync(http, guard, mapper,
            owner => service.OrdersAsync(owner, id, page ?? 1, token), token))
            .WithName("mallPhysicalWarehouseReviewOrders").Produces<PhysicalOrder[]>().RequireAuthorization(Policy(MallAuthorizationContributor.PhysicalReview));

        group.MapPost("/orders/{id:guid}/cancellations", (Guid id, HttpContext http, MallAccess guard, PhysicalMallService service,
            IApiResultMapper mapper, CancellationToken token) => RespondAsync(http, guard, mapper,
            owner => service.CancelAsync(owner, id, token), token))
            .WithName("mallPhysicalCancel").Produces<PhysicalOrder>()
            .RequireAuthorization(Policy(MallAuthorizationContributor.Orders), Policy(MallAuthorizationContributor.Cancel));

        group.MapPost("/warehouses/{warehouseId:guid}/orders/{orderId:guid}/address-accesses", (Guid warehouseId, Guid orderId,
            HttpContext http, MallAccess guard, PhysicalMallService service, IApiResultMapper mapper, CancellationToken token) =>
            RespondAsync(http, guard, mapper, owner => service.RevealAddressAsync(owner, warehouseId, orderId, token), token))
            .WithName("mallPhysicalRevealAddress").Produces<DeliveryAddress>()
            .RequireAuthorization(Policy(MallAuthorizationContributor.RevealAddress));

        group.MapPost("/warehouses/{warehouseId:guid}/orders/{orderId:guid}/shipments", (Guid warehouseId, Guid orderId,
            WarehouseShipment input, HttpContext http, MallAccess guard, PhysicalMallService service, IApiResultMapper mapper,
            CancellationToken token) => RespondAsync(http, guard, mapper, owner => service.ShipAsync(owner, warehouseId, orderId, input, token), token))
            .WithName("mallPhysicalShip").Produces<PhysicalShipment>().RequireAuthorization(Policy(MallAuthorizationContributor.Ship));

        group.MapGet("/orders/{id:guid}/shipments", (Guid id, HttpContext http, MallAccess guard, PhysicalMallService service,
            IApiResultMapper mapper, CancellationToken token) => RespondAsync(http, guard, mapper,
            owner => service.ShipmentsAsync(owner, id, token), token))
            .WithName("mallPhysicalShipments").Produces<PhysicalShipment[]>().RequireAuthorization(Policy(MallAuthorizationContributor.Orders));

        group.MapPost("/orders/{id:guid}/shipments/{shipmentId:guid}/receipts", (Guid id, Guid shipmentId, HttpContext http,
            MallAccess guard, PhysicalMallService service, IApiResultMapper mapper, CancellationToken token) =>
            RespondAsync(http, guard, mapper, owner => service.SignAsync(owner, id, shipmentId, token), token))
            .WithName("mallPhysicalSign").Produces<PhysicalShipment>().RequireAuthorization(Policy(MallAuthorizationContributor.Orders));

        group.MapPost("/orders/{id:guid}/after-sales", (Guid id, PhysicalSaleInput input, HttpContext http, MallAccess guard,
            PhysicalMallService service, IApiResultMapper mapper, CancellationToken token) => RespondAsync(http, guard, mapper,
            owner => service.RequestSaleAsync(owner, id, input, token), token))
            .WithName("mallPhysicalRequestSale").Produces<PhysicalSale>()
            .RequireAuthorization(Policy(MallAuthorizationContributor.Orders), Policy(MallAuthorizationContributor.PhysicalSales));

        group.MapGet("/orders/{id:guid}/after-sales", (Guid id, int? page, HttpContext http, MallAccess guard, PhysicalMallService service,
            IApiResultMapper mapper, CancellationToken token) => RespondAsync(http, guard, mapper,
            owner => service.SalesAsync(owner, id, null, page ?? 1, token), token))
            .WithName("mallPhysicalSales").Produces<PhysicalSale[]>().RequireAuthorization(Policy(MallAuthorizationContributor.Orders));

        group.MapGet("/warehouses/{warehouseId:guid}/orders/{orderId:guid}/after-sales", (Guid warehouseId, Guid orderId, int? page,
            HttpContext http, MallAccess guard, PhysicalMallService service, IApiResultMapper mapper, CancellationToken token) =>
            RespondAsync(http, guard, mapper, owner => service.SalesAsync(owner, orderId, warehouseId, page ?? 1, token), token))
            .WithName("mallPhysicalWarehouseSales").Produces<PhysicalSale[]>()
            .RequireAuthorization(Policy(MallAuthorizationContributor.PhysicalReview));

        group.MapPost("/warehouses/{warehouseId:guid}/after-sales/{saleId:guid}/decisions", (Guid warehouseId, Guid saleId,
            PhysicalSaleDecision input, HttpContext http, MallAccess guard, PhysicalMallService service, IApiResultMapper mapper,
            CancellationToken token) => RespondAsync(http, guard, mapper,
            owner => service.DecideSaleAsync(owner, warehouseId, saleId, input, token), token))
            .WithName("mallPhysicalDecideSale").Produces<PhysicalSale>().RequireAuthorization(Policy(MallAuthorizationContributor.PhysicalReview));

        group.ProducesProblem(400).ProducesProblem(401).ProducesProblem(403).ProducesProblem(404).ProducesProblem(409);
    }

    private static string Policy(string name) => FullNetPermissionPolicies.For(name);

    private static async Task<IResult> RespondAsync<T>(HttpContext http, MallAccess guard, IApiResultMapper mapper,
        Func<MallWallet, Task<Result<T>>> action, CancellationToken token)
    {
        http.Response.Headers.CacheControl = "private, no-store";
        var owner = await guard.ResolveAsync(http, token).ConfigureAwait(false);
        return owner is null
            ? mapper.Map(Result<T>.Failure(new("mall.product.denied", "Product access denied.", ErrorType.Forbidden)), http)
            : mapper.Map(await action(owner).ConfigureAwait(false), http);
    }
}
