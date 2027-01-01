using Full.NET.Abstractions.Results;
using Full.NET.Abstractions.Tenancy;
using Full.NET.Data.Abstractions;
using Full.NET.Modules.Ai.Contracts;
using Full.NET.Modules.Ai.Persistence;
using Microsoft.Extensions.Options;

namespace Full.NET.Modules.Ai.Features.ManageChatSessions;

/// <summary>HTTP 和工具调用共享同一个会话分页边界，当前用户与租户范围同时限制计数和行集。</summary>
internal sealed class AiChatSessionListQueryService(
    IMultiResultQueryExecutor pages,
    ICurrentTenant currentTenant,
    IOptions<DatabaseOptions> databaseOptions)
{
    /// <summary>仅分页列出当前用户所属范围内的会话。</summary>
    /// <param name="ownerUserId">当前会话所有者。</param>
    /// <param name="page">从一开始的页码。</param>
    /// <param name="pageSize">每页条数。</param>
    /// <param name="cancellationToken">取消当前操作的令牌。</param>
    public async Task<Result<PagedResult<AiChatSessionListItem>>> ListAsync(
        Guid ownerUserId,
        int page,
        int pageSize,
        CancellationToken cancellationToken = default)
    {
        var scope = AiChatScope.Resolve(currentTenant);
        page = Math.Max(page, 1);
        pageSize = Math.Clamp(pageSize, 1, 100);
        var offset = (long)(page - 1) * pageSize;
        var filter = AiSqlParameters.Create(("OwnerUserId", ownerUserId), ("Offset", offset), ("PageSize", pageSize));
        var tenant = scope.TenantId.HasValue;
        var statement = SqlStatementSelector.SelectReference(databaseOptions.Value.Provider,
            tenant ? AiChatSql.TenantSessionsSqlServer : AiChatSql.HostSessionsSqlServer,
            tenant ? AiChatSql.TenantSessionsMySql : AiChatSql.HostSessionsMySql);
        var (total, rows) = await pages.QueryMultipleAsync(statement, filter, static async (reader, _) =>
        {
            var count = await reader.ReadSingleOrDefaultAsync<long>().ConfigureAwait(false);
            var items = await reader.ReadAsync<AiChatSessionRecord>().ConfigureAwait(false);
            return (count, items);
        }, cancellationToken).ConfigureAwait(false);
        return Result<PagedResult<AiChatSessionListItem>>.Success(
            new PagedResult<AiChatSessionListItem>(
                rows.Select(AiChatMapper.MapListItem).ToArray(),
                page,
                pageSize,
                total));
    }
}
