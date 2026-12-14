using Full.NET.Abstractions.Messaging;
using Full.NET.Abstractions.Results;
using Full.NET.Data.Abstractions;
using Full.NET.Modules.Tenancy.Contracts;
using Full.NET.Modules.Tenancy.Persistence;

namespace Full.NET.Modules.Tenancy.Features.GetCurrentTenant;

/// <summary>按可信租户上下文查询当前活动租户，不从请求参数选择租户。</summary>
internal sealed class Handler(IQueryExecutor queryExecutor)
    : IQueryHandler<GetCurrentTenantQuery, TenantSummary>
{
    /// <summary>读取当前租户的摘要；租户标识由数据层绑定。</summary>
    /// <param name="query">当前租户查询，不包含客户端提供的租户标识。</param>
    /// <param name="cancellationToken">查询取消令牌。</param>
    /// <returns>查询到的活动租户摘要；在已绑定的租户范围内无匹配记录时返回未找到。</returns>
    public async Task<Result<TenantSummary>> HandleAsync(
        GetCurrentTenantQuery query,
        CancellationToken cancellationToken)
    {
        var tenant = await queryExecutor
            .QuerySingleOrDefaultAsync<TenantResolutionRecord>(
                TenantSql.GetCurrent,
                cancellationToken: cancellationToken)
            .ConfigureAwait(false);

        return tenant is null
            ? Result<TenantSummary>.Failure(new Error(
                Code: TenancyErrorCodes.NotFound,
                Message: "The current tenant was not found.",
                Type: ErrorType.NotFound))
            : Result<TenantSummary>.Success(tenant.ToSummary());
    }
}
