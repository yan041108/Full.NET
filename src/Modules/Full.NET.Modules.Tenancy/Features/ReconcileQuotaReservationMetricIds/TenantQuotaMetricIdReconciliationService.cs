using Microsoft.Extensions.Options;
using Full.NET.Abstractions.Results;
using Full.NET.Abstractions.Time;
using Full.NET.Data.Abstractions;
using Full.NET.Modules.Tenancy.Contracts;
using Full.NET.Modules.Tenancy.Features.ReserveTenantQuota.Persistence;
using Full.NET.Modules.Tenancy.Persistence;

namespace Full.NET.Modules.Tenancy.Features.ReconcileQuotaReservationMetricIds;

/// <summary>分批为缺少指标标识的历史预留绑定同租户、同编码的默认周期指标。</summary>
internal sealed class TenantQuotaMetricIdReconciliationService(
    IQueryExecutor queryExecutor,
    ICommandExecutor commandExecutor,
    IClock clock, IOptions<DatabaseOptions> databaseOptions)
{
    /// <summary>扫描历史预留，并在写入模式下仅修复指标标识仍为空且版本未变的行。</summary>
    /// <param name="request">指定试运行或写入；试运行只检查是否存在匹配指标。</param>
    /// <param name="cancellationToken">请求取消令牌。</param>
    /// <returns>本次扫描和跳过数量，以及预计可修复或实际更新的数量。</returns>
    /// <remarks>不重算额度计数；各行独立更新，取消后重跑只扫描仍未绑定的预留。</remarks>
    public async Task<Result<ReconcileTenantQuotaMetricIdsResponse>> ReconcileAsync(
        ReconcileTenantQuotaMetricIdsRequest request,
        CancellationToken cancellationToken = default)
    {
        var statement = SqlStatementSelector.SelectReference(databaseOptions.Value.Provider,
            TenantQuotaSql.ListReservationsWithNullMetricId, TenantQuotaSql.ListReservationsWithNullMetricIdMySql,
            distributedReference: TenantQuotaSql.ListReservationsWithNullMetricIdMySql);
        var dryRun = request.DryRun;
        var repaired = 0;
        var skipped = 0;
        var scanned = 0;
        Guid? afterId = null;
        while (true)
        {
            var outstanding = await queryExecutor.QueryAsync<OutstandingReservationRow>(
                statement,
                TenancySqlParameters.Create(("AfterId", afterId)), cancellationToken).ConfigureAwait(false);
            scanned += outstanding.Count;
            if (outstanding.Count == 0) break;
            // 同一批次内同租户同指标只解析一次；缓存只活在这次有界修复页内。
            var metrics = new Dictionary<(Guid TenantId, string MetricCode), TenantQuotaMetricRecord?>();
            foreach (var row in outstanding)
            {
                if (!metrics.TryGetValue((row.TenantId, row.MetricCode), out var metric))
                {
                    metric = await queryExecutor.QuerySingleOrDefaultAsync<TenantQuotaMetricRecord>(
                        TenantQuotaSql.FindMetric,
                        TenancySqlParameters.Create(
                            ("TenantId", row.TenantId),
                            ("MetricCode", row.MetricCode),
                            ("PeriodKey", TenantQuotaDefaults.PeriodKey)),
                        cancellationToken)
                    .ConfigureAwait(false);
                    metrics[(row.TenantId, row.MetricCode)] = metric;
                }
                if (metric is null)
                {
                    skipped++;
                    continue;
                }

                if (!dryRun)
                {
                    var affected = await commandExecutor.ExecuteAsync(
                            TenantQuotaSql.UpdateReservationMetricId,
                            TenancySqlParameters.Create(
                                ("ReservationId", row.Id),
                                ("MetricId", metric.Id),
                                ("UpdatedAtUtc", clock.UtcNow),
                                ("Version", row.Version)),
                            cancellationToken)
                        .ConfigureAwait(false);
                    if (affected != 1)
                    {
                        skipped++;
                        continue;
                    }
                }

                repaired++;
            }

            afterId = outstanding[^1].Id;
            if (outstanding.Count < 500) break;
        }

        return Result<ReconcileTenantQuotaMetricIdsResponse>.Success(
            new ReconcileTenantQuotaMetricIdsResponse(
                scanned,
                repaired,
                skipped,
                dryRun));
    }

}
