using Full.NET.Abstractions.Tenancy;
using Full.NET.Abstractions.Time;
using Full.NET.Data.Abstractions;
using Full.NET.Modules.Growth.Persistence;
using Full.NET.Modules.Tenancy.Contracts;
using Microsoft.Extensions.Options;
using static Full.NET.Modules.Growth.Persistence.PromoterStore;

namespace Full.NET.Modules.Growth.Features;

/// <summary>单条有界删除语句负责重试和并发时的最后条件核对，不保留进程内进度。</summary>
internal sealed class ReferralSourceRetention(ICommandExecutor commands, IOptions<DatabaseOptions> database,
    ICurrentTenant tenant, IClock clock)
{
    internal Task<int> PruneBatchAsync(ProductAdmission product, CancellationToken token)
    {
        if (tenant.Id != product.TenantId)
            return Task.FromResult(0);

        var now = ReferralAttribution.ToUtcPrecision(clock.UtcNow);
        var provider = database.Value.Provider;
        var statement = provider is DatabaseProvider.MySql or DatabaseProvider.TiDb or DatabaseProvider.OceanBase
            ? ReferralRetentionSql.DeleteLimit : ReferralRetentionSql.DeleteFetch;
        // 独立核对收件时间，确保意外过早失效的数据仍覆盖渠道报表窗口。
        return commands.ExecuteAsync(statement, Args(product.ProductCode, ("CutoffUtc", now),
            ("ReceivedThroughUtc", now.AddDays(-ReferralAttribution.SourceValidityDays))), token);
    }
}
