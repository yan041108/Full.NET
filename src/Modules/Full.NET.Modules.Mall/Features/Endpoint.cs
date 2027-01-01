using Full.NET.Abstractions.Results;
using Full.NET.Hosting.Api;
using Full.NET.Modules.Identity.Contracts;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;

namespace Full.NET.Modules.Mall.Features;

/// <summary>运营和个人操作分别授权。正文仅由带原单标识的本人阅读入口返回。</summary>
internal static class Endpoint
{
    internal static void Map(IEndpointRouteBuilder endpoints)
    {
        var group = endpoints.MapGroup("/api/v1/mall").WithTags("MallRedemptions");

        group.MapGet("/catalog", async (int? page, HttpContext http,
            MallAccess guard, MallService service, IApiResultMapper mapper, CancellationToken token) =>
        {
            var owner = await guard.ResolveAsync(http, token).ConfigureAwait(false);
            if (owner is null)
                return Deny(mapper, http);
            return mapper.Map(await service.CatalogAsync(owner, page ?? 1, token).ConfigureAwait(false), http);
        })
        .WithName("mallCatalog")
        .Produces<Offer[]>()
        .ProducesProblem(400).ProducesProblem(401).ProducesProblem(403).ProducesProblem(404).ProducesProblem(409)
        .RequireAuthorization(FullNetPermissionPolicies.For(MallAuthorizationContributor.Catalog));

        group.MapGet("/inventory", async (int? page, HttpContext http,
            MallAccess guard, MallService service, IApiResultMapper mapper, CancellationToken token) =>
        {
            var owner = await guard.ResolveAsync(http, token).ConfigureAwait(false);
            if (owner is null)
                return Deny(mapper, http);
            return mapper.Map(await service.InventoryAsync(owner, page ?? 1, token).ConfigureAwait(false), http);
        })
        .WithName("mallInventory")
        .Produces<Inventory[]>()
        .ProducesProblem(400).ProducesProblem(401).ProducesProblem(403).ProducesProblem(404).ProducesProblem(409)
        .RequireAuthorization(FullNetPermissionPolicies.For(MallAuthorizationContributor.Inventory));

        group.MapPost("/inventory", async (Publication input, HttpContext http,
            MallAccess guard, MallService service, IApiResultMapper mapper, CancellationToken token) =>
        {
            var owner = await guard.ResolveAsync(http, token).ConfigureAwait(false);
            if (owner is null)
                return Deny(mapper, http);
            return mapper.Map(await service.PublishAsync(owner, input, token).ConfigureAwait(false), http);
        })
        .WithName("mallPublish")
        .Produces<Inventory>()
        .ProducesProblem(400).ProducesProblem(401).ProducesProblem(403).ProducesProblem(404).ProducesProblem(409)
        .RequireAuthorization(FullNetPermissionPolicies.For(MallAuthorizationContributor.Publish));

        group.MapPost("/inventory/{id:guid}/revisions", async (Guid id, Revision input, HttpContext http,
            MallAccess guard, MallService service, IApiResultMapper mapper, CancellationToken token) =>
        {
            var owner = await guard.ResolveAsync(http, token).ConfigureAwait(false);
            if (owner is null)
                return Deny(mapper, http);
            return mapper.Map(await service.ReviseAsync(owner, id, input, token).ConfigureAwait(false), http);
        })
        .WithName("mallRevise")
        .Produces<Inventory>()
        .ProducesProblem(400).ProducesProblem(401).ProducesProblem(403).ProducesProblem(404).ProducesProblem(409)
        .RequireAuthorization(FullNetPermissionPolicies.For(MallAuthorizationContributor.Revise));

        group.MapPost("/quotes", async (QuoteRequest input, HttpContext http,
            MallAccess guard, MallService service, IApiResultMapper mapper, CancellationToken token) =>
        {
            var owner = await guard.ResolveAsync(http, token).ConfigureAwait(false);
            if (owner is null)
                return Deny(mapper, http);
            return mapper.Map(await service.QuoteAsync(owner, input, token).ConfigureAwait(false), http);
        })
        .WithName("mallQuote")
        .Produces<Quote>()
        .ProducesProblem(400).ProducesProblem(401).ProducesProblem(403).ProducesProblem(404).ProducesProblem(409)
        .RequireAuthorization(FullNetPermissionPolicies.For(MallAuthorizationContributor.Quote),
            FullNetPermissionPolicies.For("points.wallets.read"));

        group.MapPost("/orders", async (Checkout input, HttpContext http,
            MallAccess guard, MallService service, IApiResultMapper mapper, CancellationToken token) =>
        {
            var owner = await guard.ResolveAsync(http, token).ConfigureAwait(false);
            if (owner is null)
                return Deny(mapper, http);
            return mapper.Map(await service.PlaceAsync(owner, input, token).ConfigureAwait(false), http);
        })
        .WithName("mallPlace")
        .Produces<Order>()
        .ProducesProblem(400).ProducesProblem(401).ProducesProblem(403).ProducesProblem(404).ProducesProblem(409)
        .RequireAuthorization(FullNetPermissionPolicies.For(MallAuthorizationContributor.Place));

        group.MapGet("/orders", async (int? page, HttpContext http,
            MallAccess guard, MallService service, IApiResultMapper mapper, CancellationToken token) =>
        {
            var owner = await guard.ResolveAsync(http, token).ConfigureAwait(false);
            if (owner is null)
                return Deny(mapper, http);
            return mapper.Map(await service.OrdersAsync(owner, page ?? 1, token).ConfigureAwait(false), http);
        })
        .WithName("mallOrders")
        .Produces<Order[]>()
        .ProducesProblem(400).ProducesProblem(401).ProducesProblem(403).ProducesProblem(404).ProducesProblem(409)
        .RequireAuthorization(FullNetPermissionPolicies.For(MallAuthorizationContributor.Orders));

        group.MapPost("/orders/{id:guid}/cancellations", async (Guid id, HttpContext http,
            MallAccess guard, MallService service, IApiResultMapper mapper, CancellationToken token) =>
        {
            var owner = await guard.ResolveAsync(http, token).ConfigureAwait(false);
            if (owner is null)
                return Deny(mapper, http);
            return mapper.Map(await service.CancelAsync(owner, id, token).ConfigureAwait(false), http);
        })
        .WithName("mallCancel")
        .Produces<Order>()
        .ProducesProblem(400).ProducesProblem(401).ProducesProblem(403).ProducesProblem(404).ProducesProblem(409)
        .RequireAuthorization(FullNetPermissionPolicies.For(MallAuthorizationContributor.Cancel),
            FullNetPermissionPolicies.For(MallAuthorizationContributor.Orders));

        group.MapPost("/orders/{id:guid}/openings", async (Guid id, HttpContext http,
            MallAccess guard, MallService service, IApiResultMapper mapper, CancellationToken token) =>
        {
            var owner = await guard.ResolveAsync(http, token).ConfigureAwait(false);
            if (owner is null)
                return Deny(mapper, http);
            return mapper.Map(await service.OpenAsync(owner, id, token).ConfigureAwait(false), http);
        })
        .WithName("mallOpen")
        .Produces<Order>()
        .ProducesProblem(400).ProducesProblem(401).ProducesProblem(403).ProducesProblem(404).ProducesProblem(409)
        .RequireAuthorization(FullNetPermissionPolicies.For(MallAuthorizationContributor.Open),
            FullNetPermissionPolicies.For(MallAuthorizationContributor.Read),
            FullNetPermissionPolicies.For(MallAuthorizationContributor.Orders));

        group.MapPost("/orders/{id:guid}/refunds", async (Guid id, HttpContext http,
            MallAccess guard, MallService service, IApiResultMapper mapper, CancellationToken token) =>
        {
            var owner = await guard.ResolveAsync(http, token).ConfigureAwait(false);
            if (owner is null)
                return Deny(mapper, http);
            return mapper.Map(await service.RefundAsync(owner, id, token).ConfigureAwait(false), http);
        })
        .WithName("mallRefund")
        .Produces<Order>()
        .ProducesProblem(400).ProducesProblem(401).ProducesProblem(403).ProducesProblem(404).ProducesProblem(409)
        .RequireAuthorization(FullNetPermissionPolicies.For(MallAuthorizationContributor.Refund),
            FullNetPermissionPolicies.For(MallAuthorizationContributor.Orders));

        group.MapPost("/orders/{id:guid}/appeal", async (Guid id, AppealInput input, HttpContext http,
            MallAccess guard, MallService service, IApiResultMapper mapper, CancellationToken token) =>
        {
            var owner = await guard.ResolveAsync(http, token).ConfigureAwait(false);
            if (owner is null)
                return Deny(mapper, http);
            http.Response.Headers.CacheControl = "private, no-store";
            return mapper.Map(await service.SubmitAppealAsync(owner, id, input, token).ConfigureAwait(false), http);
        })
        .WithName("mallSubmitAppeal")
        .Produces<Appeal>()
        .ProducesProblem(400).ProducesProblem(401).ProducesProblem(403).ProducesProblem(404).ProducesProblem(409)
        .RequireAuthorization(FullNetPermissionPolicies.For(MallAuthorizationContributor.SubmitAppeal),
            FullNetPermissionPolicies.For(MallAuthorizationContributor.Orders));

        group.MapGet("/orders/{id:guid}/appeal", async (Guid id, HttpContext http,
            MallAccess guard, MallService service, IApiResultMapper mapper, CancellationToken token) =>
        {
            var owner = await guard.ResolveAsync(http, token).ConfigureAwait(false);
            if (owner is null)
                return Deny(mapper, http);
            http.Response.Headers.CacheControl = "private, no-store";
            return mapper.Map(await service.GetAppealAsync(owner, id, token).ConfigureAwait(false), http);
        })
        .WithName("mallGetAppeal")
        .Produces<Appeal>()
        .ProducesProblem(400).ProducesProblem(401).ProducesProblem(403).ProducesProblem(404).ProducesProblem(409)
        .RequireAuthorization(FullNetPermissionPolicies.For(MallAuthorizationContributor.Orders));

        group.MapGet("/appeals", async (int? page, HttpContext http,
            MallAccess guard, MallService service, IApiResultMapper mapper, CancellationToken token) =>
        {
            var owner = await guard.ResolveAsync(http, token).ConfigureAwait(false);
            if (owner is null)
                return Deny(mapper, http);
            http.Response.Headers.CacheControl = "private, no-store";
            return mapper.Map(await service.ListAppealsAsync(owner, page ?? 1, token).ConfigureAwait(false), http);
        })
        .WithName("mallListAppeals")
        .Produces<Appeal[]>()
        .ProducesProblem(400).ProducesProblem(401).ProducesProblem(403).ProducesProblem(404).ProducesProblem(409)
        .RequireAuthorization(FullNetPermissionPolicies.For(MallAuthorizationContributor.Appeals));

        group.MapPost("/appeals/{id:guid}/decisions", async (Guid id, AppealDecision input, HttpContext http,
            MallAccess guard, MallService service, IApiResultMapper mapper, CancellationToken token) =>
        {
            var owner = await guard.ResolveAsync(http, token).ConfigureAwait(false);
            if (owner is null)
                return Deny(mapper, http);
            http.Response.Headers.CacheControl = "private, no-store";
            return mapper.Map(await service.ReviewAppealAsync(owner, id, input, token).ConfigureAwait(false), http);
        })
        .WithName("mallReviewAppeal")
        .Produces<Appeal>()
        .ProducesProblem(400).ProducesProblem(401).ProducesProblem(403).ProducesProblem(404).ProducesProblem(409)
        .RequireAuthorization(FullNetPermissionPolicies.For(MallAuthorizationContributor.ReviewAppeal),
            FullNetPermissionPolicies.For(MallAuthorizationContributor.Appeals));

        group.MapGet("/operations/orders", async (int? page, HttpContext http,
            MallAccess guard, MallService service, IApiResultMapper mapper, CancellationToken token) =>
        {
            var staff = await guard.ResolveAsync(http, token).ConfigureAwait(false);
            if (staff is null)
                return Deny(mapper, http);
            http.Response.Headers.CacheControl = "private, no-store";
            return mapper.Map(await service.UnsettledAsync(staff, page ?? 1, token).ConfigureAwait(false), http);
        })
        .WithName("mallUnsettled")
        .Produces<Order[]>()
        .ProducesProblem(400).ProducesProblem(401).ProducesProblem(403).ProducesProblem(404).ProducesProblem(409)
        .RequireAuthorization(FullNetPermissionPolicies.For(MallAuthorizationContributor.Inspect));

        group.MapGet("/operations/orders/{id:guid}", async (Guid id, HttpContext http,
            MallAccess guard, MallService service, IApiResultMapper mapper, CancellationToken token) =>
        {
            var staff = await guard.ResolveAsync(http, token).ConfigureAwait(false);
            if (staff is null)
                return Deny(mapper, http);
            http.Response.Headers.CacheControl = "private, no-store";
            return mapper.Map(await service.InspectOrderAsync(staff, id, token).ConfigureAwait(false), http);
        })
        .WithName("mallInspectOrder")
        .Produces<OrderInspection>()
        .ProducesProblem(400).ProducesProblem(401).ProducesProblem(403).ProducesProblem(404).ProducesProblem(409)
        .RequireAuthorization(FullNetPermissionPolicies.For(MallAuthorizationContributor.Inspect));

        group.MapPost("/operations/orders/{id:guid}/retries", async (Guid id, RetryOrder input, HttpContext http,
            MallAccess guard, MallService service, IApiResultMapper mapper, CancellationToken token) =>
        {
            var staff = await guard.ResolveAsync(http, token).ConfigureAwait(false);
            if (staff is null)
                return Deny(mapper, http);
            http.Response.Headers.CacheControl = "private, no-store";
            return mapper.Map(await service.RetryOrderAsync(staff, id, input, token).ConfigureAwait(false), http);
        })
        .WithName("mallRetryOrder")
        .Produces<RetryReceipt>()
        .ProducesProblem(400).ProducesProblem(401).ProducesProblem(403).ProducesProblem(404).ProducesProblem(409)
        .RequireAuthorization(FullNetPermissionPolicies.For(MallAuthorizationContributor.Recover),
            FullNetPermissionPolicies.For(MallAuthorizationContributor.Inspect));

        group.MapGet("/orders/{id:guid}/reading", async (Guid id, HttpContext http,
            MallAccess guard, MallService service, IApiResultMapper mapper, CancellationToken token) =>
        {
            var owner = await guard.ResolveAsync(http, token).ConfigureAwait(false);
            if (owner is null)
                return Deny(mapper, http);
            http.Response.Headers.CacheControl = "private, no-store";
            return mapper.Map(await service.ReadAsync(owner, id, token).ConfigureAwait(false), http);
        })
        .WithName("mallRead")
        .Produces<Reading>()
        .ProducesProblem(400).ProducesProblem(401).ProducesProblem(403).ProducesProblem(404).ProducesProblem(409)
        .RequireAuthorization(FullNetPermissionPolicies.For(MallAuthorizationContributor.Read));
    }

    private static IResult Deny(IApiResultMapper mapper, HttpContext http) =>
        mapper.Map(Result<Order>.Failure(new("mall.product.denied", "Product access denied.", ErrorType.Forbidden)), http);
}
