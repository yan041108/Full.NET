using Full.NET.Abstractions.Ids;
using Full.NET.Abstractions.Messaging;
using Full.NET.Abstractions.Results;
using Full.NET.Abstractions.Time;
using Full.NET.Data.Abstractions;
using Full.NET.Modules.Tenancy.Contracts;
using Full.NET.Modules.Tenancy.Features.ManageHostTenants;
using Full.NET.Modules.Tenancy.Features.ManageTenantSubscriptions.Persistence;
using Full.NET.Modules.Tenancy.Features.SubscriptionBilling;

namespace Full.NET.Modules.Tenancy.Features.ManageTenantSubscriptions;

/// <summary>通过同一租户订阅写入边界串行处理创建和取消，并将本地写入纳入事务。</summary>
internal sealed class TenantSubscriptionManagementService(
    IQueryExecutor queryExecutor,
    ICommandExecutor commandExecutor,
    ICommandTransaction transaction,
    IClock clock,
    IIdGenerator idGenerator,
    TenantHostPackageBinder packageBinder,
    TenantSubscriptionWriteBoundary boundary)
{
    private static readonly HashSet<string> AllowedStatuses = new(StringComparer.Ordinal)
    {
        TenantSubscriptionStatuses.Trial,
        TenantSubscriptionStatuses.Active,
        TenantSubscriptionStatuses.PastDue,
    };

    /// <summary>为活动租户创建订阅；指定套餐时在同一事务中绑定套餐。</summary>
    /// <param name="tenantId">要建立订阅的目标租户。</param>
    /// <param name="request">初始状态、账期和可选套餐。</param>
    /// <param name="cancellationToken">操作取消令牌。</param>
    /// <returns>新订阅；账期无效、租户不可用、已有阻止新建的订阅或套餐绑定失败时返回失败。</returns>
    public Task<Result<TenantSubscriptionResponse>> CreateAsync(
        Guid tenantId,
        CreateTenantSubscriptionRequest request,
        CancellationToken cancellationToken = default) =>
        transaction.ExecuteResultAsync(
            token => CreateCoreAsync(tenantId, request, token),
            cancellationToken);

    /// <summary>停止订阅续订，不缩短已付款的有效账期。</summary>
    /// <param name="tenantId">订阅所属租户。</param>
    /// <param name="subscriptionId">要取消的订阅标识。</param>
    /// <param name="request">首次取消时用于并发检查的订阅版本。</param>
    /// <param name="cancellationToken">操作取消令牌。</param>
    /// <returns>已取消的订阅；已过期或首次取消时版本不匹配则返回失败。</returns>
    /// <remarks>已取消时直接返回当前记录，不重写取消时间，也不要求重放请求携带新版本。</remarks>
    public Task<Result<TenantSubscriptionResponse>> CancelAsync(
        Guid tenantId,
        Guid subscriptionId,
        CancelTenantSubscriptionRequest request,
        CancellationToken cancellationToken = default) =>
        transaction.ExecuteResultAsync(
            token => CancelCoreAsync(tenantId, subscriptionId, request, token),
            cancellationToken);

    internal static Result<string> ValidateStatus(string? status)
    {
        var normalized = status?.Trim() ?? string.Empty;
        if (!AllowedStatuses.Contains(normalized))
        {
            return Result<string>.Failure(new Error(
                TenancyErrorCodes.SubscriptionStatusInvalid,
                "Subscription status is invalid.",
                ErrorType.Validation));
        }

        return Result<string>.Success(normalized);
    }

    private async Task<Result<TenantSubscriptionResponse>> CreateCoreAsync(
        Guid tenantId,
        CreateTenantSubscriptionRequest request,
        CancellationToken cancellationToken)
    {
        var statusValidation = ValidateStatus(request.Status);
        if (!statusValidation.IsSuccess)
        {
            return Result<TenantSubscriptionResponse>.Failure(statusValidation.Error!);
        }

        if (request.CurrentPeriodEndUtc <= request.CurrentPeriodStartUtc)
        {
            return Result<TenantSubscriptionResponse>.Failure(new Error(
                TenancyErrorCodes.SubscriptionPeriodInvalid,
                "Subscription period is invalid.",
                ErrorType.Validation));
        }

        if (!await boundary.EnterAsync(tenantId, cancellationToken).ConfigureAwait(false))
            return Result<TenantSubscriptionResponse>.Failure(new Error(TenancyErrorCodes.NotFound, "Tenant was not found or is inactive.", ErrorType.NotFound));
        var existingActive = await queryExecutor.QuerySingleOrDefaultAsync<long>(
            TenantSubscriptionSql.CountBlockingCreation,
            Tenancy.Persistence.TenancySqlParameters.Create(("TenantId", tenantId),
                ("IgnoredSubscriptionId", null), ("NowUtc", clock.UtcNow)), cancellationToken).ConfigureAwait(false) > 0;
        if (existingActive)
        {
            return Result<TenantSubscriptionResponse>.Failure(new Error(
                TenancyErrorCodes.SubscriptionStatusInvalid,
                "An active subscription already exists for this tenant.",
                ErrorType.Conflict));
        }

        var now = clock.UtcNow;
        var id = idGenerator.NewId();
        await commandExecutor.ExecuteAsync(
                TenantSubscriptionSql.Insert,
                Tenancy.Persistence.TenancySqlParameters.Create(
                    ("Id", id),
                    ("TenantId", tenantId),
                    ("PackageId", request.PackageId),
                    ("Status", statusValidation.Value),
                    ("TrialEndsAtUtc", request.TrialEndsAtUtc),
                    ("CurrentPeriodStartUtc", request.CurrentPeriodStartUtc),
                    ("CurrentPeriodEndUtc", request.CurrentPeriodEndUtc),
                    ("CreatedAtUtc", now),
                    ("UpdatedAtUtc", now)),
                cancellationToken)
            .ConfigureAwait(false);

        if (request.PackageId is Guid packageId)
        {
            var bindResult = await packageBinder.BindActivePackageAsync(
                    tenantId,
                    packageId,
                    cancellationToken)
                .ConfigureAwait(false);
            if (!bindResult.IsSuccess)
            {
                return Result<TenantSubscriptionResponse>.Failure(bindResult.Error!);
            }
        }

        return Result<TenantSubscriptionResponse>.Success(
            new TenantSubscriptionResponse(
                id,
                tenantId,
                request.PackageId,
                statusValidation.Value!,
                request.TrialEndsAtUtc,
                request.CurrentPeriodStartUtc,
                request.CurrentPeriodEndUtc,
                null,
                1));
    }

    private async Task<Result<TenantSubscriptionResponse>> CancelCoreAsync(
        Guid tenantId,
        Guid subscriptionId,
        CancelTenantSubscriptionRequest request,
        CancellationToken cancellationToken)
    {
        if (!await boundary.EnterAsync(tenantId, cancellationToken, requireActive: false).ConfigureAwait(false))
            return Result<TenantSubscriptionResponse>.Failure(new Error(TenancyErrorCodes.NotFound,
                "Tenant was not found.", ErrorType.NotFound));
        var existing = await queryExecutor.QuerySingleOrDefaultAsync<TenantSubscriptionRecord>(
            TenantSubscriptionSql.FindById,
            Tenancy.Persistence.TenancySqlParameters.Create(("TenantId", tenantId), ("Id", subscriptionId)),
            cancellationToken).ConfigureAwait(false);
        if (existing is null)
        {
            return Result<TenantSubscriptionResponse>.Failure(new Error(
                TenancyErrorCodes.SubscriptionNotFound,
                "Subscription was not found.",
                ErrorType.NotFound));
        }

        if (existing.Status == TenantSubscriptionStatuses.Cancelled)
            return Result<TenantSubscriptionResponse>.Success(new(existing.Id, existing.TenantId, existing.PackageId, existing.Status,
                existing.TrialEndsAtUtc, existing.CurrentPeriodStartUtc, existing.CurrentPeriodEndUtc, existing.CancelledAtUtc, existing.Version));
        if (existing.Status == TenantSubscriptionStatuses.Expired)
            return Result<TenantSubscriptionResponse>.Failure(new Error(TenancyErrorCodes.SubscriptionStatusInvalid, "The subscription has expired.", ErrorType.Conflict));
        if (existing.Version != request.Version)
        {
            return Result<TenantSubscriptionResponse>.Failure(new Error(
                TenancyErrorCodes.SubscriptionVersionConflict,
                "Subscription version conflict.",
                ErrorType.Conflict));
        }

        var now = clock.UtcNow;
        var affected = await commandExecutor.ExecuteAsync(
                TenantSubscriptionSql.Cancel,
                Tenancy.Persistence.TenancySqlParameters.Create(
                    ("Id", subscriptionId),
                    ("TenantId", tenantId),
                    ("Status", TenantSubscriptionStatuses.Cancelled),
                    ("CancelledAtUtc", now),
                    ("UpdatedAtUtc", now),
                    ("Version", request.Version)),
                cancellationToken)
            .ConfigureAwait(false);
        if (affected == 0)
        {
            return Result<TenantSubscriptionResponse>.Failure(new Error(
                TenancyErrorCodes.SubscriptionVersionConflict,
                "Subscription version conflict.",
                ErrorType.Conflict));
        }

        return Result<TenantSubscriptionResponse>.Success(
            new TenantSubscriptionResponse(
                existing.Id,
                existing.TenantId,
                existing.PackageId,
                TenantSubscriptionStatuses.Cancelled,
                existing.TrialEndsAtUtc,
                existing.CurrentPeriodStartUtc,
                existing.CurrentPeriodEndUtc,
                now,
                existing.Version + 1));
    }
}
