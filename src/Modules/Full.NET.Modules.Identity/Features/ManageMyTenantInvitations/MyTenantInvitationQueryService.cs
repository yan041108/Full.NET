using Full.NET.Abstractions.Results;
using Full.NET.Abstractions.Tenancy;
using Full.NET.Abstractions.Time;
using Full.NET.Data.Abstractions;
using Full.NET.Modules.Identity.Contracts;
using Full.NET.Modules.Identity.Features.ManageTenantMembers;
using Full.NET.Modules.Identity.Features.ManageTenantMembers.Persistence;
using Full.NET.Modules.Identity.Persistence;
using Microsoft.Extensions.Options;

/// <summary>Identity 模块应用服务；编排事务、权限与持久化。</summary>
namespace Full.NET.Modules.Identity.Features.ManageMyTenantInvitations;

internal sealed class MyTenantInvitationQueryService(
    IQueryExecutor queryExecutor,
    IActiveTenantContextResolver tenantResolver,
    IClock clock,
    IOptions<DatabaseOptions> databaseOptions)
{
    public async Task<Result<PagedResult<MyTenantInvitationResponse>>> ListPendingAsync(
        Guid userId,
        CancellationToken cancellationToken = default, int page = 1, int pageSize = 20)
    {
        page = Math.Max(1, page);
        pageSize = Math.Clamp(pageSize, 1, 100);
        var parameters = IdentitySqlParameters.Create(
            ("UserId", userId), ("PendingStatus", TenantInvitationStatuses.Pending),
            ("NowUtc", clock.UtcNow), ("Offset", ((long)page - 1) * pageSize), ("PageSize", pageSize));
        var total = await queryExecutor.QuerySingleOrDefaultAsync<long>(
            TenantMembershipSql.CountPendingInvitationsForInvitee, parameters, cancellationToken).ConfigureAwait(false);
        var statement = SqlStatementSelector.SelectReference(databaseOptions.Value.Provider,
            TenantMembershipSql.ListPendingInvitationsPageSqlServer, TenantMembershipSql.ListPendingInvitationsPageMySql,
            distributedReference: TenantMembershipSql.ListPendingInvitationsPageMySql);
        var rows = await queryExecutor.QueryAsync<TenantInvitationRecord>(
            statement, parameters, cancellationToken).ConfigureAwait(false);
        // 只解析本页由用户标识绑定的租户，最多 100 个。保持邀请顺序，不跨请求缓存准入结果。
        var tenants = await tenantResolver.ResolveActiveByIdsAsync(
            rows.Select(row => row.TenantId).Distinct().ToArray(), cancellationToken).ConfigureAwait(false);
        var responses = new List<MyTenantInvitationResponse>(rows.Count);
        foreach (var row in rows)
        {
            if (!tenants.TryGetValue(row.TenantId, out var tenant))
            {
                continue;
            }

            responses.Add(new MyTenantInvitationResponse(
                row.Id,
                row.TenantId,
                tenant.Name,
                row.TargetEmail,
                row.MemberRole,
                row.ExpiresAtUtc,
                row.CreatedAtUtc, row.Status));
        }

        return Result<PagedResult<MyTenantInvitationResponse>>.Success(new PagedResult<MyTenantInvitationResponse>(responses, page, pageSize, total));
    }
}
