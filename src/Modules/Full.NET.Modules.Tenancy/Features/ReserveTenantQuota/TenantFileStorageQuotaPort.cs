using Full.NET.Abstractions.Results;
using Full.NET.Modules.Files.Contracts;
using Full.NET.Modules.Tenancy.Contracts;

namespace Full.NET.Modules.Tenancy.Features.ReserveTenantQuota;

/// <summary>将 Files 的上传配额操作映射到租户存储字节指标。</summary>
/// <remarks>预留保留配额服务的失败结果；确认和释放仅将确定不可继续的预留映射为成功且值为 false。</remarks>
internal sealed class TenantFileStorageQuotaPort(
    ITenantQuotaReservationService quotaReservationService) : ITenantFileStorageQuotaPort
{
    public Task<Result<bool>> TryReserveAsync(
        Guid tenantId,
        string operationId,
        long byteCount,
        CancellationToken cancellationToken = default) =>
        ReserveCoreAsync(tenantId, operationId, byteCount, cancellationToken);

    public Task<Result<bool>> ConfirmAsync(
        Guid tenantId,
        string operationId,
        CancellationToken cancellationToken = default) =>
        ConfirmCoreAsync(tenantId, operationId, cancellationToken);

    public Task<Result<bool>> ReleaseAsync(
        Guid tenantId,
        string operationId,
        CancellationToken cancellationToken = default) =>
        ReleaseCoreAsync(tenantId, operationId, cancellationToken);

    private async Task<Result<bool>> ReserveCoreAsync(
        Guid tenantId,
        string operationId,
        long byteCount,
        CancellationToken cancellationToken)
    {
        if (byteCount <= 0)
        {
            return Result<bool>.Failure(new Error(
                TenancyErrorCodes.QuotaRequestInvalid,
                "Storage quota byte count is invalid.",
                ErrorType.Validation));
        }

        var result = await quotaReservationService.ReserveAsync(
                tenantId,
                new ReserveTenantQuotaRequest(
                    TenantQuotaMetricCodes.FilesStorageBytes,
                    operationId,
                    byteCount),
                cancellationToken)
            .ConfigureAwait(false);
        return result.IsSuccess
            ? Result<bool>.Success(true)
            : Result<bool>.Failure(result.Error!);
    }

    private async Task<Result<bool>> ConfirmCoreAsync(
        Guid tenantId,
        string operationId,
        CancellationToken cancellationToken)
    {
        var result = await quotaReservationService.ConfirmAsync(
                tenantId,
                new ConfirmTenantQuotaRequest(operationId)
                {
                    MetricCode = TenantQuotaMetricCodes.FilesStorageBytes,
                },
                cancellationToken)
            .ConfigureAwait(false);
        // 契约中的 false 表示确定缺失或过期；临时数据库错误仍保持失败结果。
        if (!result.IsSuccess && result.Error!.Code == TenancyErrorCodes.QuotaReservationNotFound
            && result.Error.Type == ErrorType.NotFound)
            return Result<bool>.Success(false);
        return result.IsSuccess
            ? Result<bool>.Success(true)
            : Result<bool>.Failure(result.Error!);
    }

    private async Task<Result<bool>> ReleaseCoreAsync(
        Guid tenantId,
        string operationId,
        CancellationToken cancellationToken)
    {
        var result = await quotaReservationService.ReleaseAsync(
                tenantId,
                new ReleaseTenantQuotaRequest(operationId)
                {
                    MetricCode = TenantQuotaMetricCodes.FilesStorageBytes,
                },
                cancellationToken)
            .ConfigureAwait(false);
        // 已确认、已过期或缺失是权威终态；CAS 冲突和暂时失败仍须保留补偿凭据。
        if (!result.IsSuccess && result.Error!.Code == TenancyErrorCodes.QuotaReservationNotFound
            && result.Error.Type == ErrorType.NotFound)
            return Result<bool>.Success(false);
        return result.IsSuccess
            ? Result<bool>.Success(true)
            : Result<bool>.Failure(result.Error!);
    }
}
