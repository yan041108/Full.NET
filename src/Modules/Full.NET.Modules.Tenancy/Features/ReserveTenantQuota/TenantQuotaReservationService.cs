using Full.NET.Abstractions.Ids;
using Full.NET.Abstractions.Messaging;
using Full.NET.Abstractions.Results;
using Full.NET.Abstractions.Time;
using Full.NET.Data.Abstractions;
using Full.NET.Modules.Tenancy.Contracts;
using Full.NET.Modules.Tenancy.Features.ReserveTenantQuota.Persistence;

namespace Full.NET.Modules.Tenancy.Features.ReserveTenantQuota;

/// <summary>维护租户配额预留和实际用量，后续操作沿用预留时绑定的指标行。</summary>
/// <remarks>额度计数与预留状态共享同一事务；任一写入失败不得留下部分用量变化。</remarks>
internal sealed class TenantQuotaReservationService(
    IQueryExecutor queryExecutor,
    ICommandExecutor commandExecutor,
    ICommandTransaction transaction,
    IClock clock,
    IIdGenerator idGenerator) : ITenantQuotaReservationService
{
    /// <inheritdoc/>
    public Task<Result<TenantQuotaMetricResponse>> CancelConsumptionAsync(Guid tenantId, string metricCode, string operationId,
        CancellationToken cancellationToken = default) => transaction.ExecuteResultAsync(async token =>
    {
        if (tenantId == Guid.Empty || string.IsNullOrWhiteSpace(metricCode) || metricCode.Length > 64
            || string.IsNullOrWhiteSpace(operationId) || operationId.Length > 128)
            return MetricFailure(TenancyErrorCodes.QuotaRequestInvalid, ErrorType.Validation);
        var reservation = await queryExecutor.QuerySingleOrDefaultAsync<TenantQuotaReservationRecord>(
            TenantQuotaSql.FindReservationByOperation,
            Tenancy.Persistence.TenancySqlParameters.Create(("TenantId", tenantId), ("MetricCode", metricCode), ("OperationId", operationId)), token).ConfigureAwait(false);
        if (reservation is null)
            return MetricFailure(TenancyErrorCodes.QuotaReservationNotFound, ErrorType.NotFound);
        if (reservation.MetricId is null)
            return MetricFailure(TenancyErrorCodes.QuotaMetricNotFound, ErrorType.NotFound);
        var metric = await FindBoundMetricAsync(tenantId, reservation, token).ConfigureAwait(false);
        if (metric is null) return MetricFailure(TenancyErrorCodes.QuotaMetricNotFound, ErrorType.NotFound);
        if (reservation.Status is TenantQuotaReservationStatuses.Cancelled or TenantQuotaReservationStatuses.Released or TenantQuotaReservationStatuses.Expired)
            return Result<TenantQuotaMetricResponse>.Success(MapMetric(metric));
        if (reservation.Status != TenantQuotaReservationStatuses.Confirmed)
            return MetricFailure(TenancyErrorCodes.QuotaReservationNotFound, ErrorType.Conflict);
        var parameters = Tenancy.Persistence.TenancySqlParameters.Create(("TenantId", tenantId), ("MetricCode", metricCode),
            ("MetricId", metric.Id), ("Amount", reservation.Amount), ("Version", metric.Version), ("UpdatedAtUtc", clock.UtcNow));
        if (await commandExecutor.ExecuteAsync(TenantQuotaSql.CancelConsumedMetric, parameters, token).ConfigureAwait(false) != 1)
            return MetricFailure(TenancyErrorCodes.QuotaExceeded, ErrorType.Conflict);
        if (await commandExecutor.ExecuteAsync(TenantQuotaSql.CancelConsumption,
            Tenancy.Persistence.TenancySqlParameters.Create(("TenantId", tenantId), ("MetricCode", metricCode),
                ("ReservationId", reservation.Id), ("Version", reservation.Version), ("Status", TenantQuotaReservationStatuses.Cancelled),
                ("ExpectedStatus", TenantQuotaReservationStatuses.Confirmed), ("UpdatedAtUtc", clock.UtcNow)), token).ConfigureAwait(false) != 1)
            return MetricFailure(TenancyErrorCodes.QuotaReservationNotFound, ErrorType.Conflict);
        return Result<TenantQuotaMetricResponse>.Success(MapMetric(metric with { UsedValue = metric.UsedValue - reservation.Amount, Version = metric.Version + 1 }));
    }, cancellationToken);

    // 预留记录与额度、终态与用量是同一事务；后续 CAS 失败不得提交前一条写入。
    /// <inheritdoc/>
    public Task<Result<ReserveTenantQuotaResponse>> ReserveAsync(
        Guid tenantId,
        ReserveTenantQuotaRequest request,
        CancellationToken cancellationToken = default) =>
        transaction.ExecuteResultAsync(
            token => ReserveCoreAsync(tenantId, request, token),
            cancellationToken);

    /// <inheritdoc/>
    public Task<Result<TenantQuotaMetricResponse>> ConfirmAsync(
        Guid tenantId,
        ConfirmTenantQuotaRequest request,
        CancellationToken cancellationToken = default) =>
        transaction.ExecuteResultAsync(
            token => ConfirmCoreAsync(tenantId, request, token),
            cancellationToken);

    /// <inheritdoc/>
    public Task<Result<TenantQuotaMetricResponse>> ReleaseAsync(
        Guid tenantId,
        ReleaseTenantQuotaRequest request,
        CancellationToken cancellationToken = default) =>
        transaction.ExecuteResultAsync(
            token => ReleaseCoreAsync(tenantId, request, token),
            cancellationToken);

    internal static Result<(string MetricCode, string OperationId, long Amount)> ValidateReserveRequest(
        ReserveTenantQuotaRequest request)
    {
        var metricCode = request.MetricCode?.Trim() ?? string.Empty;
        var operationId = request.OperationId?.Trim() ?? string.Empty;
        if (metricCode.Length is < 1 or > 64 || operationId.Length is < 1 or > 128 || request.Amount <= 0)
        {
            return Result<(string, string, long)>.Failure(new Error(
                TenancyErrorCodes.QuotaRequestInvalid,
                "Quota reservation request is invalid.",
                ErrorType.Validation));
        }

        return Result<(string, string, long)>.Success((metricCode, operationId, request.Amount));
    }

    private async Task<Result<ReserveTenantQuotaResponse>> ReserveCoreAsync(
        Guid tenantId,
        ReserveTenantQuotaRequest request,
        CancellationToken cancellationToken)
    {
        var validation = ValidateReserveRequest(request);
        if (!validation.IsSuccess)
        {
            return Result<ReserveTenantQuotaResponse>.Failure(validation.Error!);
        }

        var (metricCode, operationId, amount) = validation.Value;
        var existingReservation = await queryExecutor.QuerySingleOrDefaultAsync<TenantQuotaReservationRecord>(
                TenantQuotaSql.FindReservationByOperation,
                Tenancy.Persistence.TenancySqlParameters.Create(
                    ("TenantId", tenantId),
                    ("MetricCode", metricCode),
                    ("OperationId", operationId)),
                cancellationToken)
            .ConfigureAwait(false);
        if (existingReservation is not null)
        {
            if (existingReservation.MetricId is null)
            {
                return Result<ReserveTenantQuotaResponse>.Failure(new Error(
                    TenancyErrorCodes.QuotaReservationNotFound,
                    "The legacy reservation requires reconciliation before reuse.", ErrorType.Conflict));
            }

            // 操作键绑定首次金额；释放或过期的预留不能被当作新的额度凭证。
            if (existingReservation.Amount != amount)
            {
                return Result<ReserveTenantQuotaResponse>.Failure(new Error(
                    TenancyErrorCodes.QuotaRequestInvalid,
                    "The operation id is already bound to a different amount.",
                    ErrorType.Conflict));
            }

            if (existingReservation.Status != TenantQuotaReservationStatuses.Confirmed
                && (existingReservation.Status != TenantQuotaReservationStatuses.Reserved
                    || existingReservation.ExpiresAtUtc <= clock.UtcNow))
            {
                return Result<ReserveTenantQuotaResponse>.Failure(new Error(
                    TenancyErrorCodes.QuotaReservationNotFound,
                    "The reservation can no longer be reused.",
                    ErrorType.Conflict));
            }

            return Result<ReserveTenantQuotaResponse>.Success(new ReserveTenantQuotaResponse(
                existingReservation.Id,
                tenantId,
                metricCode,
                operationId,
                existingReservation.Amount,
                existingReservation.Status,
                existingReservation.ExpiresAtUtc));
        }

        var metric = await FindMetricAsync(tenantId, metricCode, cancellationToken)
            .ConfigureAwait(false);
        if (metric is null)
        {
            return Result<ReserveTenantQuotaResponse>.Failure(new Error(
                TenancyErrorCodes.QuotaMetricNotFound,
                "The quota metric was not found.",
                ErrorType.NotFound));
        }

        if (metric.LimitValue <= 0)
        {
            return Result<ReserveTenantQuotaResponse>.Failure(new Error(
                TenancyErrorCodes.QuotaExceeded,
                "The tenant quota limit has been exceeded.",
                ErrorType.BusinessRule));
        }

        var now = clock.UtcNow;
        var reservationId = idGenerator.NewId();
        var expiresAt = now.AddMinutes(Math.Clamp(request.ExpiresInMinutes, 1, 1440));
        await commandExecutor.ExecuteAsync(
                TenantQuotaSql.InsertReservation,
                Tenancy.Persistence.TenancySqlParameters.Create(
                    ("Id", reservationId),
                    ("MetricId", metric.Id),
                    ("TenantId", tenantId),
                    ("MetricCode", metricCode),
                    ("OperationId", operationId),
                    ("Amount", amount),
                    ("Status", TenantQuotaReservationStatuses.Reserved),
                    ("ExpiresAtUtc", expiresAt),
                    ("CreatedAtUtc", now),
                    ("UpdatedAtUtc", now)),
                cancellationToken)
            .ConfigureAwait(false);

        var affected = await commandExecutor.ExecuteAsync(
                TenantQuotaSql.ReserveMetric,
                Tenancy.Persistence.TenancySqlParameters.Create(
                    ("MetricId", metric.Id),
                    ("Amount", amount),
                    ("UpdatedAtUtc", now),
                    ("Version", metric.Version)),
                cancellationToken)
            .ConfigureAwait(false);
        if (affected != 1)
        {
            return Result<ReserveTenantQuotaResponse>.Failure(new Error(
                TenancyErrorCodes.QuotaExceeded,
                "The tenant quota limit has been exceeded.",
                ErrorType.BusinessRule));
        }

        return Result<ReserveTenantQuotaResponse>.Success(new ReserveTenantQuotaResponse(
            reservationId,
            tenantId,
            metricCode,
            operationId,
            amount,
            TenantQuotaReservationStatuses.Reserved,
            expiresAt));
    }

    private async Task<Result<TenantQuotaMetricResponse>> ConfirmCoreAsync(
        Guid tenantId,
        ConfirmTenantQuotaRequest request,
        CancellationToken cancellationToken)
    {
        var operationId = request.OperationId?.Trim() ?? string.Empty;
        var metricCode = request.MetricCode?.Trim();
        if (operationId.Length is < 1 or > 128 || metricCode is { Length: < 1 or > 64 })
        {
            return MetricFailure(TenancyErrorCodes.QuotaRequestInvalid, ErrorType.Validation);
        }

        return await CompleteReservationAsync(
                tenantId,
                operationId,
                metricCode,
                TenantQuotaReservationStatuses.Confirmed,
                TenantQuotaSql.ConfirmMetric,
                cancellationToken)
            .ConfigureAwait(false);
    }

    private async Task<Result<TenantQuotaMetricResponse>> ReleaseCoreAsync(
        Guid tenantId,
        ReleaseTenantQuotaRequest request,
        CancellationToken cancellationToken)
    {
        var operationId = request.OperationId?.Trim() ?? string.Empty;
        var metricCode = request.MetricCode?.Trim();
        if (operationId.Length is < 1 or > 128 || metricCode is { Length: < 1 or > 64 })
        {
            return MetricFailure(TenancyErrorCodes.QuotaRequestInvalid, ErrorType.Validation);
        }

        return await CompleteReservationAsync(
                tenantId,
                operationId,
                metricCode,
                TenantQuotaReservationStatuses.Released,
                TenantQuotaSql.ReleaseMetric,
                cancellationToken)
            .ConfigureAwait(false);
    }

    private async Task<Result<TenantQuotaMetricResponse>> CompleteReservationAsync(
        Guid tenantId,
        string operationId,
        string? metricCode,
        string targetStatus,
        SqlStatement metricUpdate,
        CancellationToken cancellationToken)
    {
        var reservation = await queryExecutor.QuerySingleOrDefaultAsync<TenantQuotaReservationRecord>(
                metricCode is null ? TenantQuotaSql.FindReservationByTenantOperation : TenantQuotaSql.FindReservationByOperation,
                Tenancy.Persistence.TenancySqlParameters.Create(
                    ("TenantId", tenantId),
                    ("OperationId", operationId),
                    ("MetricCode", metricCode)),
                cancellationToken)
            .ConfigureAwait(false);
        if (reservation is null || reservation.MetricId is null)
        {
            return MetricFailure(TenancyErrorCodes.QuotaReservationNotFound, ErrorType.NotFound);
        }

        // 终态确认已持久化时，响应丢失后的同向重放只读返回，不再次调整计数。
        if (reservation.Status == targetStatus)
        {
            var completedMetric = await FindBoundMetricAsync(tenantId, reservation, cancellationToken)
                .ConfigureAwait(false);
            return completedMetric is null
                ? MetricFailure(TenancyErrorCodes.QuotaMetricNotFound, ErrorType.NotFound)
                : Result<TenantQuotaMetricResponse>.Success(MapMetric(completedMetric));
        }

        if (reservation.Status != TenantQuotaReservationStatuses.Reserved
            || (targetStatus == TenantQuotaReservationStatuses.Confirmed && reservation.ExpiresAtUtc <= clock.UtcNow))
        {
            return MetricFailure(TenancyErrorCodes.QuotaReservationNotFound, ErrorType.NotFound);
        }

        var metric = await FindBoundMetricAsync(tenantId, reservation, cancellationToken)
            .ConfigureAwait(false);
        if (metric is null)
        {
            return MetricFailure(TenancyErrorCodes.QuotaMetricNotFound, ErrorType.NotFound);
        }

        var now = clock.UtcNow;
        var affected = await commandExecutor.ExecuteAsync(
                metricUpdate,
                Tenancy.Persistence.TenancySqlParameters.Create(
                    ("MetricId", metric.Id),
                    ("Amount", reservation.Amount),
                    ("UpdatedAtUtc", now),
                    ("Version", metric.Version)),
                cancellationToken)
            .ConfigureAwait(false);
        if (affected != 1)
        {
            return MetricFailure(TenancyErrorCodes.QuotaExceeded, ErrorType.BusinessRule);
        }

        var statusAffected = await commandExecutor.ExecuteAsync(
                TenantQuotaSql.UpdateReservationStatus,
                Tenancy.Persistence.TenancySqlParameters.Create(
                    ("ReservationId", reservation.Id),
                    ("Status", targetStatus),
                    ("UpdatedAtUtc", now),
                    ("Version", reservation.Version)),
                cancellationToken)
            .ConfigureAwait(false);
        if (statusAffected != 1)
        {
            return MetricFailure(TenancyErrorCodes.QuotaReservationNotFound, ErrorType.Conflict);
        }

        var updatedMetric = await FindBoundMetricAsync(tenantId, reservation, cancellationToken)
            .ConfigureAwait(false);
        if (updatedMetric is null)
        {
            return MetricFailure(TenancyErrorCodes.QuotaMetricNotFound, ErrorType.NotFound);
        }

        return Result<TenantQuotaMetricResponse>.Success(MapMetric(updatedMetric));
    }

    // 历史空绑定保留失败关闭；禁止按 default 或当前月份猜测原始计量归属。
    private Task<TenantQuotaMetricRecord?> FindBoundMetricAsync(
        Guid tenantId,
        TenantQuotaReservationRecord reservation,
        CancellationToken cancellationToken) =>
        queryExecutor.QuerySingleOrDefaultAsync<TenantQuotaMetricRecord>(
            TenantQuotaSql.FindBoundMetric,
            Tenancy.Persistence.TenancySqlParameters.Create(
                ("TenantId", tenantId), ("MetricId", reservation.MetricId), ("MetricCode", reservation.MetricCode)),
            cancellationToken);

    private async Task<TenantQuotaMetricRecord?> FindMetricAsync(
        Guid tenantId,
        string metricCode,
        CancellationToken cancellationToken)
    {
        var periodKeys = new[]
        {
            TenantQuotaDefaults.PeriodKey,
            clock.UtcNow.ToString("yyyy-MM"),
        };
        foreach (var periodKey in periodKeys.Distinct(StringComparer.Ordinal))
        {
            var metric = await queryExecutor.QuerySingleOrDefaultAsync<TenantQuotaMetricRecord>(
                    TenantQuotaSql.FindMetric,
                    Tenancy.Persistence.TenancySqlParameters.Create(
                        ("TenantId", tenantId),
                        ("MetricCode", metricCode),
                        ("PeriodKey", periodKey)),
                    cancellationToken)
                .ConfigureAwait(false);
            if (metric is not null)
            {
                return metric;
            }
        }

        return null;
    }

    private static TenantQuotaMetricResponse MapMetric(TenantQuotaMetricRecord metric) =>
        new(
            metric.Id,
            metric.TenantId,
            metric.MetricCode,
            metric.PeriodKey,
            metric.LimitValue,
            metric.UsedValue,
            metric.ReservedValue,
            metric.Version);

    private static Result<TenantQuotaMetricResponse> MetricFailure(string code, ErrorType type) =>
        Result<TenantQuotaMetricResponse>.Failure(new Error(
            code,
            "Quota operation failed.",
            type));
}
