using Full.NET.Abstractions.Results;
using Full.NET.Modules.Identity.Contracts;
using Full.NET.Modules.Tenancy.Contracts;

namespace Full.NET.Modules.Tenancy.Features.ReserveTenantQuota;

/// <summary>将 Identity 的成员席位操作映射到租户席位指标，每次预留一个席位。</summary>
/// <remarks>确认、释放和消费撤销沿用原始操作键；撤销时将确定不存在的预留映射为 Identity 的操作不存在错误。</remarks>
internal sealed class TenantMemberSeatQuotaPort(
    ITenantQuotaReservationService quotaReservationService) : ITenantMemberSeatQuotaPort
{
    public async Task<Result<bool>> CancelConsumptionAsync(Guid tenantId, string operationId, CancellationToken cancellationToken = default)
    {
        var result = await quotaReservationService.CancelConsumptionAsync(tenantId, TenantQuotaMetricCodes.IdentitySeats,
            operationId, cancellationToken).ConfigureAwait(false);
        if (result.IsSuccess) return Result<bool>.Success(true);
        return Result<bool>.Failure(result.Error!.Code == TenancyErrorCodes.QuotaReservationNotFound
            && result.Error.Type == ErrorType.NotFound
            ? result.Error with { Code = TenantMemberSeatQuotaErrorCodes.OperationNotFound }
            : result.Error);
    }

    public Task<Result<bool>> TryReserveAsync(
        Guid tenantId,
        string operationId,
        CancellationToken cancellationToken = default) =>
        ReserveCoreAsync(tenantId, operationId, cancellationToken);

    public async Task<Result<bool>> ConfirmAsync(
        Guid tenantId,
        string operationId,
        CancellationToken cancellationToken = default)
    {
        var result = await quotaReservationService.ConfirmAsync(
                tenantId,
                new ConfirmTenantQuotaRequest(operationId) { MetricCode = TenantQuotaMetricCodes.IdentitySeats },
                cancellationToken)
            .ConfigureAwait(false);
        return result.IsSuccess
            ? Result<bool>.Success(true)
            : Result<bool>.Failure(result.Error!);
    }

    public async Task<Result<bool>> ReleaseAsync(
        Guid tenantId,
        string operationId,
        CancellationToken cancellationToken = default)
    {
        var result = await quotaReservationService.ReleaseAsync(
                tenantId,
                new ReleaseTenantQuotaRequest(operationId) { MetricCode = TenantQuotaMetricCodes.IdentitySeats },
                cancellationToken)
            .ConfigureAwait(false);
        return result.IsSuccess
            ? Result<bool>.Success(true)
            : Result<bool>.Failure(result.Error!);
    }

    private async Task<Result<bool>> ReserveCoreAsync(
        Guid tenantId,
        string operationId,
        CancellationToken cancellationToken)
    {
        var normalizedOperationId = operationId?.Trim() ?? string.Empty;
        if (normalizedOperationId.Length is < 1 or > 128)
        {
            return Result<bool>.Failure(new Error(
                TenancyErrorCodes.QuotaRequestInvalid,
                "Seat quota operation id is invalid.",
                ErrorType.Validation));
        }

        var result = await quotaReservationService.ReserveAsync(
                tenantId,
                new ReserveTenantQuotaRequest(
                    TenantQuotaMetricCodes.IdentitySeats,
                    normalizedOperationId,
                    1),
                cancellationToken)
            .ConfigureAwait(false);
        return result.IsSuccess
            ? Result<bool>.Success(true)
            : Result<bool>.Failure(result.Error!);
    }
}
