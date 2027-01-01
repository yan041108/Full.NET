using Full.NET.Abstractions.Results;
using Full.NET.Hosting.Api;
using Full.NET.Modules.Identity.Contracts;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;

namespace Full.NET.Modules.Points.Features;

/// <summary>每个管理动作单独鉴权，产品和本人均从已验证会话取得。</summary>
internal static class Endpoint
{
    internal static void Map(IEndpointRouteBuilder endpoints)
    {
        var group = endpoints.MapGroup("/api/v1/points").WithTags("PointsPrograms");

        group.MapGet("/programs", async (HttpContext http,
            PointsAccess guard, PointsService service, IApiResultMapper mapper, CancellationToken token) =>
        {
            var access = await guard.ResolveAsync(http, null, token).ConfigureAwait(false);
            if (access is null)
                return Deny(mapper, http);
            return mapper.Map(await service.ProgramsAsync(access, token).ConfigureAwait(false), http);
        })
        .WithName("pointsListPrograms")
        .Produces<ProgramSummary[]>()
        .ProducesProblem(400).ProducesProblem(401).ProducesProblem(403).ProducesProblem(404).ProducesProblem(409)
        .RequireAuthorization(FullNetPermissionPolicies.For(PointsPermissions.ListPrograms));

        group.MapPost("/programs", async (OpenProgram input, HttpContext http,
            PointsAccess guard, PointsService service, IApiResultMapper mapper, CancellationToken token) =>
        {
            var access = await guard.ResolveAsync(http, null, token).ConfigureAwait(false);
            if (access is null)
                return Deny(mapper, http);
            return mapper.Map(await service.OpenAsync(access, input, token).ConfigureAwait(false), http);
        })
        .WithName("pointsCreateProgram")
        .Produces<Receipt>()
        .ProducesProblem(400).ProducesProblem(401).ProducesProblem(403).ProducesProblem(404).ProducesProblem(409)
        .RequireAuthorization(FullNetPermissionPolicies.For(PointsPermissions.CreateProgram));

        group.MapPost("/programs/{program:guid}/activations", async (Guid program, ProgramDecision input, HttpContext http,
            PointsAccess guard, PointsService service, IApiResultMapper mapper, CancellationToken token) =>
        {
            var access = await guard.ResolveAsync(http, null, token).ConfigureAwait(false);
            if (access is null)
                return Deny(mapper, http);
            return mapper.Map(await service.ChangeAsync(access, program, input.Version, "Active", token).ConfigureAwait(false), http);
        })
        .WithName("pointsActivateProgram")
        .Produces<Receipt>()
        .ProducesProblem(400).ProducesProblem(401).ProducesProblem(403).ProducesProblem(404).ProducesProblem(409)
        .RequireAuthorization(FullNetPermissionPolicies.For(PointsPermissions.ActivateProgram));

        group.MapPost("/programs/{program:guid}/switches", async (Guid program, ProgramSwitch input, HttpContext http,
            PointsAccess guard, PointsService service, IApiResultMapper mapper, CancellationToken token) =>
        {
            var access = await guard.ResolveAsync(http, null, token).ConfigureAwait(false);
            if (access is null)
                return Deny(mapper, http);
            return mapper.Map(await service.SwitchAsync(access, program, input, token).ConfigureAwait(false), http);
        })
        .WithName("pointsSwitchProgram")
        .Produces<Receipt>()
        .ProducesProblem(400).ProducesProblem(401).ProducesProblem(403).ProducesProblem(404).ProducesProblem(409)
        .RequireAuthorization(FullNetPermissionPolicies.For(PointsPermissions.ClearProgram),
            FullNetPermissionPolicies.For(PointsPermissions.ActivateProgram));

        group.MapPost("/programs/{program:guid}/pauses", async (Guid program, ProgramDecision input, HttpContext http,
            PointsAccess guard, PointsService service, IApiResultMapper mapper, CancellationToken token) =>
        {
            var access = await guard.ResolveAsync(http, null, token).ConfigureAwait(false);
            if (access is null)
                return Deny(mapper, http);
            return mapper.Map(await service.ChangeAsync(access, program, input.Version, "Paused", token).ConfigureAwait(false), http);
        })
        .WithName("pointsPauseProgram")
        .Produces<Receipt>()
        .ProducesProblem(400).ProducesProblem(401).ProducesProblem(403).ProducesProblem(404).ProducesProblem(409)
        .RequireAuthorization(FullNetPermissionPolicies.For(PointsPermissions.PauseProgram));

        group.MapPost("/programs/{program:guid}/clearings", async (Guid program, ProgramDecision input, HttpContext http,
            PointsAccess guard, PointsService service, IApiResultMapper mapper, CancellationToken token) =>
        {
            var access = await guard.ResolveAsync(http, null, token).ConfigureAwait(false);
            if (access is null)
                return Deny(mapper, http);
            return mapper.Map(await service.ChangeAsync(access, program, input.Version, "Clearing", token).ConfigureAwait(false), http);
        })
        .WithName("pointsClearProgram")
        .Produces<Receipt>()
        .ProducesProblem(400).ProducesProblem(401).ProducesProblem(403).ProducesProblem(404).ProducesProblem(409)
        .RequireAuthorization(FullNetPermissionPolicies.For(PointsPermissions.ClearProgram));

        group.MapPost("/programs/{program:guid}/archives", async (Guid program, ProgramDecision input, HttpContext http,
            PointsAccess guard, PointsService service, IApiResultMapper mapper, CancellationToken token) =>
        {
            var access = await guard.ResolveAsync(http, null, token).ConfigureAwait(false);
            if (access is null)
                return Deny(mapper, http);
            return mapper.Map(await service.ChangeAsync(access, program, input.Version, "Archived", token).ConfigureAwait(false), http);
        })
        .WithName("pointsArchiveProgram")
        .Produces<Receipt>()
        .ProducesProblem(400).ProducesProblem(401).ProducesProblem(403).ProducesProblem(404).ProducesProblem(409)
        .RequireAuthorization(FullNetPermissionPolicies.For(PointsPermissions.ArchiveProgram));

        group.MapGet("/programs/{program:guid}/requests", async (Guid program, HttpContext http,
            PointsAccess guard, PointsService service, IApiResultMapper mapper, CancellationToken token) =>
        {
            var access = await guard.ResolveAsync(http, null, token).ConfigureAwait(false);
            if (access is null)
                return Deny(mapper, http);
            return mapper.Map(await service.ReviewsAsync(access, program, token).ConfigureAwait(false), http);
        })
        .WithName("pointsListRequests")
        .Produces<ReviewItem[]>()
        .ProducesProblem(400).ProducesProblem(401).ProducesProblem(403).ProducesProblem(404).ProducesProblem(409)
        .RequireAuthorization(FullNetPermissionPolicies.For(PointsPermissions.ListRequests));

        group.MapPost("/programs/{program:guid}/grants", async (Guid program, SubmitGrant input, HttpContext http,
            PointsAccess guard, PointsService service, IApiResultMapper mapper, CancellationToken token) =>
        {
            var access = await guard.ResolveAsync(http, input.UserId, token).ConfigureAwait(false);
            if (access is null)
                return Deny(mapper, http);
            return mapper.Map(await service.GrantAsync(access, program, input, token).ConfigureAwait(false), http);
        })
        .WithName("pointsCreateGrant")
        .Produces<Receipt>()
        .ProducesProblem(400).ProducesProblem(401).ProducesProblem(403).ProducesProblem(404).ProducesProblem(409)
        .RequireAuthorization(FullNetPermissionPolicies.For(PointsPermissions.CreateGrant));

        group.MapPost("/programs/{program:guid}/adjustments", async (Guid program, SubmitAdjustment input, HttpContext http,
            PointsAccess guard, PointsService service, IApiResultMapper mapper, CancellationToken token) =>
        {
            var access = await guard.ResolveAsync(http, input.UserId, token).ConfigureAwait(false);
            if (access is null)
                return Deny(mapper, http);
            return mapper.Map(await service.AdjustAsync(access, program, input, token).ConfigureAwait(false), http);
        })
        .WithName("pointsCreateAdjustment")
        .Produces<Receipt>()
        .ProducesProblem(400).ProducesProblem(401).ProducesProblem(403).ProducesProblem(404).ProducesProblem(409)
        .RequireAuthorization(FullNetPermissionPolicies.For(PointsPermissions.CreateAdjustment));

        group.MapPost("/programs/{program:guid}/grants/{id:guid}/reviews", async (Guid program, Guid id, ReviewRequest input, HttpContext http,
            PointsAccess guard, PointsService service, IApiResultMapper mapper, CancellationToken token) =>
        {
            var access = await guard.ResolveAsync(http, input.Approve ? input.UserId : null, token).ConfigureAwait(false);
            if (access is null)
                return Deny(mapper, http);
            return mapper.Map(await service.ReviewAsync(access, program, id, input, false, token).ConfigureAwait(false), http);
        })
        .WithName("pointsReviewGrant")
        .Produces<Receipt>()
        .ProducesProblem(400).ProducesProblem(401).ProducesProblem(403).ProducesProblem(404).ProducesProblem(409)
        .RequireAuthorization(FullNetPermissionPolicies.For(PointsPermissions.ReviewGrant));

        group.MapPost("/programs/{program:guid}/adjustments/{id:guid}/reviews", async (Guid program, Guid id, ReviewRequest input, HttpContext http,
            PointsAccess guard, PointsService service, IApiResultMapper mapper, CancellationToken token) =>
        {
            var access = await guard.ResolveAsync(http, input.Approve ? input.UserId : null, token).ConfigureAwait(false);
            if (access is null)
                return Deny(mapper, http);
            return mapper.Map(await service.ReviewAsync(access, program, id, input, true, token).ConfigureAwait(false), http);
        })
        .WithName("pointsReviewAdjustment")
        .Produces<Receipt>()
        .ProducesProblem(400).ProducesProblem(401).ProducesProblem(403).ProducesProblem(404).ProducesProblem(409)
        .RequireAuthorization(FullNetPermissionPolicies.For(PointsPermissions.ReviewAdjustment));

        group.MapPost("/programs/{program:guid}/accounts/{user:guid}/reconciliations", async (Guid program, Guid user, HttpContext http,
            PointsAccess guard, PointsService service, IApiResultMapper mapper, CancellationToken token) =>
        {
            var access = await guard.ResolveAsync(http, user, token).ConfigureAwait(false);
            if (access is null)
                return Deny(mapper, http);
            return mapper.Map(await service.CheckAsync(access, program, user, token).ConfigureAwait(false), http);
        })
        .WithName("pointsCreateReconciliation")
        .Produces<CheckResult>()
        .ProducesProblem(400).ProducesProblem(401).ProducesProblem(403).ProducesProblem(404).ProducesProblem(409)
        .RequireAuthorization(FullNetPermissionPolicies.For(PointsPermissions.CreateReconciliation));

        group.MapGet("/me/history", async (int? page, HttpContext http,
            PointsAccess guard, PointsService service, IApiResultMapper mapper, CancellationToken token) =>
        {
            var access = await guard.ResolveAsync(http, null, token).ConfigureAwait(false);
            if (access is null)
                return Deny(mapper, http);
            return mapper.Map(await service.HistoryAsync(access, page ?? 1, token).ConfigureAwait(false), http);
        })
        .WithName("pointsListMyHistory")
        .Produces<HistoricalWallet[]>()
        .ProducesProblem(400).ProducesProblem(401).ProducesProblem(403).ProducesProblem(404).ProducesProblem(409)
        .RequireAuthorization(FullNetPermissionPolicies.For(PointsPermissions.GetMyAccount));

        group.MapGet("/me/accounts", async (Guid? program, HttpContext http,
            PointsAccess guard, PointsService service, IApiResultMapper mapper, CancellationToken token) =>
        {
            var access = await guard.ResolveAsync(http, null, token).ConfigureAwait(false);
            if (access is null)
                return Deny(mapper, http);
            return mapper.Map(await service.WalletAsync(access, program, token).ConfigureAwait(false), http);
        })
        .WithName("pointsGetMyAccount")
        .Produces<Wallet>()
        .ProducesProblem(400).ProducesProblem(401).ProducesProblem(403).ProducesProblem(404).ProducesProblem(409)
        .RequireAuthorization(FullNetPermissionPolicies.For(PointsPermissions.GetMyAccount));

        group.MapGet("/me/entries", async (Guid program, long? after, HttpContext http,
            PointsAccess guard, PointsService service, IApiResultMapper mapper, CancellationToken token) =>
        {
            var access = await guard.ResolveAsync(http, null, token).ConfigureAwait(false);
            if (access is null)
                return Deny(mapper, http);
            return mapper.Map(await service.EntriesAsync(access, program, after ?? 0, token).ConfigureAwait(false), http);
        })
        .WithName("pointsListMyEntries")
        .Produces<WalletEntry[]>()
        .ProducesProblem(400).ProducesProblem(401).ProducesProblem(403).ProducesProblem(404).ProducesProblem(409)
        .RequireAuthorization(FullNetPermissionPolicies.For(PointsPermissions.ListMyEntries));

        group.MapGet("/me/batches", async (Guid program, HttpContext http,
            PointsAccess guard, PointsService service, IApiResultMapper mapper, CancellationToken token) =>
        {
            var access = await guard.ResolveAsync(http, null, token).ConfigureAwait(false);
            if (access is null)
                return Deny(mapper, http);
            return mapper.Map(await service.BatchesAsync(access, program, token).ConfigureAwait(false), http);
        })
        .WithName("pointsListMyBatches")
        .Produces<WalletBatch[]>()
        .ProducesProblem(400).ProducesProblem(401).ProducesProblem(403).ProducesProblem(404).ProducesProblem(409)
        .RequireAuthorization(FullNetPermissionPolicies.For(PointsPermissions.ListMyBatches));
    }

    private static IResult Deny(IApiResultMapper mapper, HttpContext http) =>
        mapper.Map(Result<Receipt>.Failure(new("points.product.denied", "Product access denied.", ErrorType.Forbidden)), http);
}
