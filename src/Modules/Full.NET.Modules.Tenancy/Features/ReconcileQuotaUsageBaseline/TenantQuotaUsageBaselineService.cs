using Microsoft.Extensions.Options;
using Full.NET.Abstractions.Ids;
using Full.NET.Abstractions.Results;
using Full.NET.Abstractions.Time;
using Full.NET.Data.Abstractions;
using Full.NET.Modules.Files.Contracts;
using Full.NET.Modules.Identity.Contracts;
using Full.NET.Modules.Tenancy.Contracts;
using Full.NET.Modules.Tenancy.Features.ReserveTenantQuota.Persistence;
using Full.NET.Modules.Tenancy.Persistence;

namespace Full.NET.Modules.Tenancy.Features.ReconcileQuotaUsageBaseline;

/// <summary>按页将默认周期的已用配额对齐权威用量，写入模式可补建缺失指标。</summary>
internal sealed class TenantQuotaUsageBaselineService(
    IQueryExecutor queryExecutor,
    ICommandExecutor commandExecutor,
    ITenantActiveMemberCountPort activeMemberCount,
    IClock clock,
    IIdGenerator idGenerator,
    IOptions<DatabaseOptions> databaseOptions,
    ITenantResourceFileStorageUsagePort? storageUsage = null)
{
    /// <summary>检查一页已有指标及可补建指标的活跃租户，跳过仍有预留额度或席位操作未结算的租户。</summary>
    /// <param name="request">目标指标、页大小、续页游标和试运行标记。</param>
    /// <param name="cancellationToken">请求取消令牌。</param>
    /// <returns>本页候选、实际写入数量和续页游标；缺少目标指标的权威读取能力时返回失败。</returns>
    /// <remarks>更新现有指标时核对版本；候选数量不保证等于写入数量。</remarks>
    public async Task<Result<ReconcileTenantQuotaUsageBaselineResponse>> ReconcileAsync(
        ReconcileTenantQuotaUsageBaselineRequest request,
        CancellationToken cancellationToken = default)
    {
        var metricCode = string.IsNullOrWhiteSpace(request.MetricCode)
            ? TenantQuotaMetricCodes.IdentitySeats
            : request.MetricCode.Trim();
        // Files 为可选模块；缺少权威用量端口时拒绝对账，不能以零用量覆盖存量配额。
        if (!IsSupportedMetric(metricCode)
            || (string.Equals(metricCode, TenantQuotaMetricCodes.FilesStorageBytes, StringComparison.Ordinal)
                && storageUsage is null))
        {
            return Result<ReconcileTenantQuotaUsageBaselineResponse>.Failure(new Error(
                TenancyErrorCodes.QuotaUsageBaselineUnsupportedMetric,
                "The requested quota metric does not support usage baseline reconciliation.",
                ErrorType.Validation));
        }

        if (request.AfterTenantId == Guid.Empty)
        {
            return Result<ReconcileTenantQuotaUsageBaselineResponse>.Failure(new Error(
                ValidationErrorCodes.Failed, "A continuation cursor must be an assigned tenant identifier.", ErrorType.Validation));
        }

        var candidateTenantIds = new HashSet<Guid>();
        var applied = 0;
        var now = clock.UtcNow;
        var defaultLimit = ResolveDefaultLimit(metricCode);

        var pageSize = Math.Clamp(request.PageSize, 1, 100);
        var parameters = TenancySqlParameters.Create(("LifecycleStatus", TenantLifecycleStatuses.Active),
            ("MetricCode", metricCode), ("PeriodKey", TenantQuotaDefaults.PeriodKey),
            ("DefaultLimit", defaultLimit), ("AfterTenantId", request.AfterTenantId), ("Take", pageSize + 1));
        var statement = SqlStatementSelector.SelectReference(databaseOptions.Value.Provider,
            TenantQuotaSql.ListBaselinePageSqlServer, TenantQuotaSql.ListBaselinePageMySql,
            distributedReference: TenantQuotaSql.ListBaselinePageDistributed);
        var window = await queryExecutor.QueryAsync<TenantQuotaUsageBaselineRecord>(
            statement, parameters, cancellationToken).ConfigureAwait(false);
        var metrics = window.Take(pageSize).ToArray();
        var tenantIds = metrics.Where(metric => metric.ReservedValue == 0).Select(metric => metric.TenantId).Distinct().ToArray();
        // 成员计数前后均探测工作项，覆盖激活完成与移除开始两个方向；新消费另由指标版本 CAS 保护。
        var unsettled = string.Equals(metricCode, TenantQuotaMetricCodes.IdentitySeats, StringComparison.Ordinal)
            ? (await activeMemberCount.FindUnsettledSeatTenantsAsync(tenantIds, cancellationToken).ConfigureAwait(false)).ToHashSet()
            : [];
        var usages = string.Equals(metricCode, TenantQuotaMetricCodes.IdentitySeats, StringComparison.Ordinal)
            ? await activeMemberCount.CountActiveMembersByTenantsAsync(tenantIds, cancellationToken).ConfigureAwait(false)
            : await storageUsage!.SumReadyStorageBytesByTenantsAsync(tenantIds, cancellationToken).ConfigureAwait(false);
        if (string.Equals(metricCode, TenantQuotaMetricCodes.IdentitySeats, StringComparison.Ordinal))
            unsettled.UnionWith(await activeMemberCount.FindUnsettledSeatTenantsAsync(tenantIds, cancellationToken).ConfigureAwait(false));
        foreach (var metric in metrics)
        {
            cancellationToken.ThrowIfCancellationRequested();
            if (metric.ReservedValue != 0 || unsettled.Contains(metric.TenantId)) continue;
            var authoritative = usages[metric.TenantId];
            var missing = metric.Id is null;
            if (!missing && metric.UsedValue == authoritative) continue;
            candidateTenantIds.Add(metric.TenantId);
            if (request.DryRun) continue;
            var affected = missing
                ? await TryInsertMetricAsync(metric.TenantId, metricCode, defaultLimit, authoritative, now, cancellationToken).ConfigureAwait(false)
                : await commandExecutor.ExecuteAsync(TenantQuotaSql.UpdateMetricUsedValue,
                    TenancySqlParameters.Create(("MetricId", metric.Id), ("UsedValue", authoritative),
                        ("UpdatedAtUtc", now), ("Version", metric.Version)), cancellationToken).ConfigureAwait(false);
            if (affected == 1) applied++;
        }

        return Result<ReconcileTenantQuotaUsageBaselineResponse>.Success(
            new ReconcileTenantQuotaUsageBaselineResponse(
                candidateTenantIds.Count,
                applied,
                request.DryRun,
                candidateTenantIds.ToList())
            { NextAfterTenantId = window.Count > pageSize ? metrics[^1].TenantId : null,
                IsComplete = window.Count <= pageSize });
    }

    private async Task<int> TryInsertMetricAsync(Guid tenantId, string metricCode, long limit, long used,
        DateTimeOffset now, CancellationToken cancellationToken)
    {
        try
        {
            return await commandExecutor.ExecuteAsync(TenantQuotaSql.InsertMetric,
                TenancySqlParameters.Create(("Id", idGenerator.NewId()), ("TenantId", tenantId),
                    ("MetricCode", metricCode), ("PeriodKey", TenantQuotaDefaults.PeriodKey),
                    ("LimitValue", limit), ("UsedValue", used), ("CreatedAtUtc", now), ("UpdatedAtUtc", now)),
                cancellationToken).ConfigureAwait(false);
        }
        catch (DataCommandException exception) when (exception.Kind == DataCommandFailureKind.UniqueConstraint)
        {
            // 另一请求可能已经初始化同一指标。交给后续轮次核对用量，保留并发写入的版本和值。
            var existing = await queryExecutor.QuerySingleOrDefaultAsync<TenantQuotaMetricRecord>(TenantQuotaSql.FindMetric,
                TenancySqlParameters.Create(("TenantId", tenantId), ("MetricCode", metricCode), ("PeriodKey", TenantQuotaDefaults.PeriodKey)),
                cancellationToken).ConfigureAwait(false);
            if (existing is not null) return 0;
            throw;
        }
    }

    private static long ResolveDefaultLimit(string metricCode) =>
        string.Equals(metricCode, TenantQuotaMetricCodes.FilesStorageBytes, StringComparison.Ordinal)
            ? TenantQuotaDefaults.FilesStorageBytesLimit
            : TenantQuotaDefaults.IdentitySeatsLimit;

    private static bool IsSupportedMetric(string metricCode) =>
        string.Equals(metricCode, TenantQuotaMetricCodes.IdentitySeats, StringComparison.Ordinal)
        || string.Equals(metricCode, TenantQuotaMetricCodes.FilesStorageBytes, StringComparison.Ordinal);
}
