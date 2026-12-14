using Full.NET.Abstractions.Ids;
using Full.NET.Abstractions.Messaging;
using Full.NET.Abstractions.Results;
using Full.NET.Abstractions.Time;
using Full.NET.Data.Abstractions;
using Full.NET.Modules.Tenancy.Contracts;
using Full.NET.Modules.Tenancy.Features.ReserveTenantQuota.Persistence;

namespace Full.NET.Modules.Tenancy.Features.ManageTenantQuota;

/// <summary>维护指定租户的周期配额指标；手工管理上限不替代用量对账。</summary>
internal sealed class TenantQuotaManagementService(
    IQueryExecutor queryExecutor,
    ICommandExecutor commandExecutor,
    ICommandTransaction transaction,
    IClock clock,
    IIdGenerator idGenerator)
{
    /// <summary>读取目标租户已保存的各周期指标。</summary>
    /// <param name="tenantId">管理操作选定的目标租户标识。</param>
    /// <param name="cancellationToken">查询取消令牌。</param>
    /// <returns>指标列表；没有指标时返回空列表。</returns>
    public Task<Result<IReadOnlyList<TenantQuotaMetricResponse>>> ListAsync(
        Guid tenantId,
        CancellationToken cancellationToken = default) =>
        transaction.ExecuteAsync(
            token => ListCoreAsync(tenantId, token),
            cancellationToken);

    /// <summary>按租户、指标和周期新建指标或更新上限。</summary>
    /// <param name="tenantId">管理操作选定的目标租户标识。</param>
    /// <param name="request">指标编码、周期键与非负上限。</param>
    /// <param name="cancellationToken">操作取消令牌。</param>
    /// <returns>新建或更新后的指标；输入非法或并发更新冲突时返回失败。</returns>
    /// <remarks>新指标的用量从零开始；更新已有指标仅改上限，并核对读到的版本，不重算用量。</remarks>
    public Task<Result<TenantQuotaMetricResponse>> UpsertAsync(
        Guid tenantId,
        UpsertTenantQuotaMetricRequest request,
        CancellationToken cancellationToken = default) =>
        transaction.ExecuteAsync(
            token => UpsertCoreAsync(tenantId, request, token),
            cancellationToken);

    private async Task<Result<IReadOnlyList<TenantQuotaMetricResponse>>> ListCoreAsync(
        Guid tenantId,
        CancellationToken cancellationToken)
    {
        var rows = await queryExecutor.QueryAsync<TenantQuotaMetricRecord>(
                TenantQuotaSql.ListMetricsByTenant,
                Tenancy.Persistence.TenancySqlParameters.Create(("TenantId", tenantId)),
                cancellationToken)
            .ConfigureAwait(false);
        return Result<IReadOnlyList<TenantQuotaMetricResponse>>.Success(
            rows.Select(MapMetric).ToArray());
    }

    private async Task<Result<TenantQuotaMetricResponse>> UpsertCoreAsync(
        Guid tenantId,
        UpsertTenantQuotaMetricRequest request,
        CancellationToken cancellationToken)
    {
        var metricCode = request.MetricCode?.Trim() ?? string.Empty;
        var periodKey = request.PeriodKey?.Trim() ?? string.Empty;
        if (metricCode.Length is < 1 or > 64 || periodKey.Length is < 1 or > 32 || request.LimitValue < 0)
        {
            return Result<TenantQuotaMetricResponse>.Failure(new Error(
                TenancyErrorCodes.QuotaRequestInvalid,
                "Quota metric request is invalid.",
                ErrorType.Validation));
        }

        var existing = await queryExecutor.QuerySingleOrDefaultAsync<TenantQuotaMetricRecord>(
                TenantQuotaSql.FindMetric,
                Tenancy.Persistence.TenancySqlParameters.Create(
                    ("TenantId", tenantId),
                    ("MetricCode", metricCode),
                    ("PeriodKey", periodKey)),
                cancellationToken)
            .ConfigureAwait(false);
        var now = clock.UtcNow;
        if (existing is null)
        {
            var id = idGenerator.NewId();
            await commandExecutor.ExecuteAsync(
                    TenantQuotaSql.InsertMetric,
                    Tenancy.Persistence.TenancySqlParameters.Create(
                        ("Id", id),
                        ("TenantId", tenantId),
                        ("MetricCode", metricCode),
                        ("PeriodKey", periodKey),
                        ("LimitValue", request.LimitValue),
                        ("UsedValue", 0L),
                        ("CreatedAtUtc", now),
                        ("UpdatedAtUtc", now)),
                    cancellationToken)
                .ConfigureAwait(false);
            return Result<TenantQuotaMetricResponse>.Success(
                new TenantQuotaMetricResponse(
                    id,
                    tenantId,
                    metricCode,
                    periodKey,
                    request.LimitValue,
                    0,
                    0,
                    1));
        }

        var affected = await commandExecutor.ExecuteAsync(
                TenantQuotaSql.UpdateMetricLimit,
                Tenancy.Persistence.TenancySqlParameters.Create(
                    ("MetricId", existing.Id),
                    ("LimitValue", request.LimitValue),
                    ("UpdatedAtUtc", now),
                    ("Version", existing.Version)),
                cancellationToken)
            .ConfigureAwait(false);
        if (affected != 1)
        {
            return Result<TenantQuotaMetricResponse>.Failure(new Error(
                TenancyErrorCodes.QuotaMetricNotFound,
                "The quota metric was not found.",
                ErrorType.Conflict));
        }

        return Result<TenantQuotaMetricResponse>.Success(
            new TenantQuotaMetricResponse(
                existing.Id,
                tenantId,
                metricCode,
                periodKey,
                request.LimitValue,
                existing.UsedValue,
                existing.ReservedValue,
                existing.Version + 1));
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
}
