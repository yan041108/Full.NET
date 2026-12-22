using Full.NET.Abstractions.Results;
using Full.NET.Hosting.Api;
using Full.NET.Modules.Identity.Contracts;
using Full.NET.Modules.Payments.Contracts;
using Full.NET.Modules.Payments.Features.ManageRefunds;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;

namespace Full.NET.Modules.Payments.Features.ManageOrders;

/// <summary>支付订单创建与查询 HTTP 端点。</summary>
internal static class Endpoint
{
    /// <summary>注册支付订单管理路由。</summary>
    /// <param name="endpoints">路由构建器。</param>
    public static void Map(IEndpointRouteBuilder endpoints)
    {
        var group = endpoints.MapGroup("/api/v1/payments/orders")
            .WithTags("PaymentOrders");

        group.MapGet("/creation-requests/{idempotencyKey:guid}", async (
            Guid idempotencyKey, Guid tenantId, PaymentOrderCreationQueryService query, IApiResultMapper mapper,
            HttpContext httpContext, CancellationToken cancellationToken) =>
        {
            httpContext.Response.Headers.CacheControl = "no-store";
            return mapper.Map(await query.GetAsync(tenantId, idempotencyKey, cancellationToken).ConfigureAwait(false), httpContext);
        })
        .WithName("paymentsGetOrderCreationRequest")
        .Produces<PaymentOrderCreationLookupResponse>()
        .ProducesProblem(StatusCodes.Status400BadRequest)
        .ProducesProblem(StatusCodes.Status401Unauthorized)
        .ProducesProblem(StatusCodes.Status403Forbidden)
        .ProducesProblem(StatusCodes.Status404NotFound)
        .RequireAuthorization(FullNetPermissionPolicies.For(PaymentOrderPermissions.Read));

        group.MapGet("/", async (
            int? page,
            int? pageSize,
            Guid? tenantId,
            string? tradeStateKey,
            string? outTradeNoContains,
            DateTimeOffset? fromUtc,
            DateTimeOffset? toUtc,
            PaymentOrderQueryService queries,
            IApiResultMapper mapper,
            HttpContext httpContext,
            CancellationToken cancellationToken) =>
        {
            var result = await queries.ListAsync(
                    page ?? 1,
                    pageSize ?? 20,
                    tenantId,
                    tradeStateKey,
                    outTradeNoContains,
                    fromUtc,
                    toUtc,
                    cancellationToken)
                .ConfigureAwait(false);
            return mapper.Map(result, httpContext);
        })
        .WithName("paymentsListOrders")
        .Produces<PagedResult<PaymentOrderListItem>>(StatusCodes.Status200OK)
        .ProducesProblem(StatusCodes.Status400BadRequest)
        .ProducesProblem(StatusCodes.Status401Unauthorized)
        .ProducesProblem(StatusCodes.Status403Forbidden)
        .RequireAuthorization(FullNetPermissionPolicies.For(PaymentOrderPermissions.Read));

        group.MapGet("/{orderId:guid}", async (
            Guid orderId,
            PaymentOrderQueryService queries,
            IApiResultMapper mapper,
            HttpContext httpContext,
            CancellationToken cancellationToken) =>
        {
            var result = await queries.GetByIdAsync(orderId, cancellationToken)
                .ConfigureAwait(false);
            return mapper.Map(result, httpContext);
        })
        .WithName("paymentsGetOrder")
        .Produces<PaymentOrderResponse>(StatusCodes.Status200OK)
        .ProducesProblem(StatusCodes.Status401Unauthorized)
        .ProducesProblem(StatusCodes.Status403Forbidden)
        .ProducesProblem(StatusCodes.Status404NotFound)
        .RequireAuthorization(FullNetPermissionPolicies.For(PaymentOrderPermissions.Read));

        group.MapPost("/", async (
            CreatePaymentOrderRequest request,
            PaymentOrderManagementService service,
            IApiResultMapper mapper,
            HttpContext httpContext,
            CancellationToken cancellationToken) =>
        {
            var result = await service.CreateAsync(request, cancellationToken)
                .ConfigureAwait(false);
            if (!result.IsSuccess)
            {
                return mapper.Map(result, httpContext);
            }

            return Results.Created(
                $"/api/v1/payments/orders/{result.Value!.Id:D}",
                result.Value);
        })
        .WithName("paymentsCreateOrder")
        .Produces<PaymentOrderResponse>(StatusCodes.Status201Created)
        .ProducesProblem(StatusCodes.Status401Unauthorized)
        .ProducesProblem(StatusCodes.Status403Forbidden)
        .ProducesProblem(StatusCodes.Status422UnprocessableEntity)
        .RequireAuthorization(FullNetPermissionPolicies.For(PaymentOrderPermissions.Create));

        group.MapPost("/{orderId:guid}/reconcile", async (
            Guid orderId,
            PaymentOrderReconciliationService service,
            IApiResultMapper mapper,
            HttpContext httpContext,
            CancellationToken cancellationToken) =>
        {
            var result = await service.ReconcileAsync(orderId, cancellationToken)
                .ConfigureAwait(false);
            return mapper.Map(result, httpContext);
        })
        .WithName("paymentsReconcileOrder")
        .Produces<PaymentOrderResponse>(StatusCodes.Status200OK)
        .ProducesProblem(StatusCodes.Status401Unauthorized)
        .ProducesProblem(StatusCodes.Status403Forbidden)
        .ProducesProblem(StatusCodes.Status404NotFound)
        .ProducesProblem(StatusCodes.Status409Conflict)
        .ProducesProblem(StatusCodes.Status422UnprocessableEntity)
        .RequireAuthorization(FullNetPermissionPolicies.For(PaymentOrderPermissions.Reconcile));

        group.MapPost("/{orderId:guid}/refunds", async (
            Guid orderId,
            CreatePaymentRefundRequest request,
            PaymentRefundManagementService service,
            IApiResultMapper mapper,
            HttpContext httpContext,
            CancellationToken cancellationToken) =>
        {
            var result = await service.CreateForOrderAsync(orderId, request, cancellationToken)
                .ConfigureAwait(false);
            if (!result.IsSuccess)
            {
                return mapper.Map(result, httpContext);
            }

            return Results.Created(
                $"/api/v1/payments/refunds/{result.Value!.Id:D}",
                result.Value);
        })
        .WithName("paymentsCreateRefund")
        .Produces<PaymentRefundResponse>(StatusCodes.Status201Created)
        .ProducesProblem(StatusCodes.Status401Unauthorized)
        .ProducesProblem(StatusCodes.Status403Forbidden)
        .ProducesProblem(StatusCodes.Status404NotFound)
        .ProducesProblem(StatusCodes.Status409Conflict)
        .ProducesProblem(StatusCodes.Status422UnprocessableEntity)
        .RequireAuthorization(FullNetPermissionPolicies.For(PaymentRefundPermissions.Create));
    }
}
