using Microsoft.Extensions.Options;
using Full.NET.Abstractions.Results;
using Full.NET.Data.Abstractions;
using Full.NET.Modules.Tenancy.Contracts;
using Full.NET.Modules.Tenancy.Features.ManageTenantSubscriptions.Persistence;

namespace Full.NET.Modules.Tenancy.Features.ManageTenantSubscriptions;

/// <summary>按目标租户读取订阅详情和历史，不用管理列表推断当前订阅资格。</summary>
internal sealed class TenantSubscriptionQueryService(IQueryExecutor queryExecutor, IOptions<DatabaseOptions> databaseOptions)
{
    /// <summary>按可选的精确状态分页读取订阅，可查询已取消或过期的历史。</summary>
    /// <param name="tenantId">订阅所属租户。</param>
    /// <param name="cancellationToken">查询取消令牌。</param>
    /// <param name="page">从 1 开始的页码；小于 1 时按首页处理。</param>
    /// <param name="pageSize">单页行数；服务端限制在 1 到 100 之间。</param>
    /// <param name="status">状态机器码；省略或留空白时不按状态过滤。</param>
    /// <returns>匹配筛选的当前页和总数；未知状态返回验证失败。</returns>
    public async Task<Result<PagedResult<TenantSubscriptionResponse>>> ListAsync(
        Guid tenantId,
        CancellationToken cancellationToken = default, int page = 1, int pageSize = 20, string? status = null)
    {
        status = string.IsNullOrWhiteSpace(status) ? null : status.Trim();
        if (status is not null && status is not (TenantSubscriptionStatuses.Trial or TenantSubscriptionStatuses.Active
            or TenantSubscriptionStatuses.PastDue or TenantSubscriptionStatuses.Cancelled or TenantSubscriptionStatuses.Expired))
        {
            // 查询包含已结束的历史，不能借用仅允许创建非终态订阅的写入校验器。
            return Result<PagedResult<TenantSubscriptionResponse>>.Failure(new Error(TenancyErrorCodes.SubscriptionStatusInvalid,
                "Subscription status filter is invalid.", ErrorType.Validation));
        }
        page = Math.Max(1, page);
        pageSize = Math.Clamp(pageSize, 1, 100);
        var parameters = Tenancy.Persistence.TenancySqlParameters.Create(("TenantId", tenantId),
            ("Offset", ((long)page - 1) * pageSize), ("PageSize", pageSize), ("Status", status));
        var total = await queryExecutor.QuerySingleOrDefaultAsync<long>(TenantSubscriptionSql.CountByTenant,
            parameters, cancellationToken).ConfigureAwait(false);
        var statement = SqlStatementSelector.SelectReference(databaseOptions.Value.Provider,
            TenantSubscriptionSql.ListPageSqlServer, TenantSubscriptionSql.ListPageMySql,
            distributedReference: TenantSubscriptionSql.ListPageMySql);
        var rows = await queryExecutor.QueryAsync<TenantSubscriptionRecord>(
                statement,
                parameters,
                cancellationToken)
            .ConfigureAwait(false);
        var items = rows.Select(Map).ToArray();
        return Result<PagedResult<TenantSubscriptionResponse>>.Success(new PagedResult<TenantSubscriptionResponse>(items, page, pageSize, total));
    }

    /// <summary>按原租户和订阅身份读取，不从分页或筛选结果推断原记录是否存在。</summary>
    /// <param name="tenantId">订阅所属租户。</param>
    /// <param name="subscriptionId">订阅标识。</param>
    /// <param name="cancellationToken">查询取消令牌。</param>
    /// <returns>该租户内匹配的订阅详情；无匹配记录时返回未找到。</returns>
    public async Task<Result<TenantSubscriptionResponse>> GetAsync(Guid tenantId, Guid subscriptionId, CancellationToken cancellationToken = default)
    {
        var row = await queryExecutor.QuerySingleOrDefaultAsync<TenantSubscriptionRecord>(TenantSubscriptionSql.FindById,
            Tenancy.Persistence.TenancySqlParameters.Create(("TenantId", tenantId), ("Id", subscriptionId)), cancellationToken).ConfigureAwait(false);
        return row is null ? Result<TenantSubscriptionResponse>.Failure(new Error(TenancyErrorCodes.SubscriptionNotFound,
            "The tenant subscription was not found.", ErrorType.NotFound)) : Result<TenantSubscriptionResponse>.Success(Map(row));
    }

    private static TenantSubscriptionResponse Map(TenantSubscriptionRecord row) =>
        new(
            row.Id,
            row.TenantId,
            row.PackageId,
            row.Status,
            row.TrialEndsAtUtc,
            row.CurrentPeriodStartUtc,
            row.CurrentPeriodEndUtc,
            row.CancelledAtUtc,
            row.Version);
}
