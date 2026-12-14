using System.Text;
using System.Text.Json;
using Full.NET.Abstractions.Ids;
using Full.NET.Abstractions.Messaging;
using Full.NET.Abstractions.Results;
using Full.NET.Abstractions.Tenancy;
using Full.NET.Abstractions.Time;
using Full.NET.Data.Abstractions;
using Full.NET.Modules.Identity.Contracts;
using Full.NET.Modules.Settings.Contracts;
using Full.NET.Modules.Settings.Persistence;
using Full.NET.Modules.Settings.Serialization;
using Microsoft.Extensions.Options;

namespace Full.NET.Modules.Settings.Features.ManageQuerySchemes;

/// <summary>管理偏好事实；先完成业务权威授权，再在 Settings 自己的事务中串行化个人写入。</summary>
internal sealed class QuerySchemeService(QuerySchemeCatalog catalog, ICurrentSessionAuthorization authorization,
    ICurrentTenant tenant, IQueryExecutor queries, ICommandExecutor commands, ICommandTransaction transaction,
    IOptions<DatabaseOptions> database, IIdGenerator ids, IClock clock)
{
    private sealed record Context(QuerySchemeDefinition Schema, AuthorizedSessionActor Actor, string ScopeKey, QuerySchemeStatements Sql)
    {
        internal Dictionary<string, object?> Args(params (string Name, object? Value)[] values)
        {
            var args = SettingsSqlParameters.Create(("UserId", Actor.UserId), ("ScopeKey", ScopeKey), ("GridKey", Schema.GridKey));
            foreach (var value in values) args[value.Name] = value.Value;
            return args;
        }
    }

    /// <summary>在校验方案读取权限与业务列表读取权限后，读取当前上下文可用的静态结构。</summary>
    /// <param name="gridKey">业务列表的稳定网格键。</param>
    /// <param name="token">取消令牌。</param>
    /// <returns>成功时返回当前结构；未注册或当前上下文无权使用时返回失败。</returns>
    internal async Task<Result<QuerySchemeDefinition>> GetSchemaAsync(string gridKey, CancellationToken token)
    {
        var context = await ResolveAsync(gridKey, QuerySchemePermissions.Read, token).ConfigureAwait(false);
        return context.IsSuccess ? Result<QuerySchemeDefinition>.Success(context.Value!.Schema) : Result<QuerySchemeDefinition>.Failure(context.Error!);
    }

    /// <summary>分页读取本人方案或当前租户的共享方案，列表不解析配置正文。</summary>
    /// <param name="gridKey">业务列表的稳定网格键。</param>
    /// <param name="shared">为 true 时读取租户共享列表，不适用于 Host。</param>
    /// <param name="pageSize">页大小，限制在 1 到 100 之间。</param>
    /// <param name="cursor">空值表示从首页开始；后续页使用同一用户、作用域、网格和列表类型返回的游标。</param>
    /// <param name="token">取消令牌。</param>
    /// <returns>方案摘要及下一页游标；无更多记录时游标为空，游标不匹配时返回失败。</returns>
    internal async Task<Result<CursorPage<QuerySchemeSummary>>> ListAsync(string gridKey, bool shared, int pageSize, string? cursor, CancellationToken token)
    {
        var resolved = await ResolveAsync(gridKey, QuerySchemePermissions.Read, token).ConfigureAwait(false);
        if (!resolved.IsSuccess) return Result<CursorPage<QuerySchemeSummary>>.Failure(resolved.Error!);
        var context = resolved.Value!;
        if (shared && context.Actor.TenantId is null) return Result<CursorPage<QuerySchemeSummary>>.Failure(Denied());
        var cursorContext = $"settings.query_scheme.v1|{context.ScopeKey}|{context.Actor.UserId:N}|{gridKey}|{shared}";
        TimeIdQueryPosition? before = null;
        if (!string.IsNullOrEmpty(cursor))
        {
            if (!TimeIdQueryCursor.TryDecode(cursor, cursorContext, out var position)) return Result<CursorPage<QuerySchemeSummary>>.Failure(QuerySchemePolicy.InvalidError());
            before = position;
        }
        pageSize = Math.Clamp(pageSize, 1, 100);
        var statement = (shared, before is not null) switch
        {
            (false, false) => context.Sql.MineFirst, (false, true) => context.Sql.MineAfter,
            (true, false) => context.Sql.SharedFirst, _ => context.Sql.SharedAfter,
        };
        var rows = await queries.QueryAsync<QuerySchemeRecord>(statement,
            context.Args(("Take", pageSize + 1), ("BeforeCreatedAtUtc", before?.CreatedAtUtc.UtcDateTime), ("BeforeId", before?.Id)), token).ConfigureAwait(false);
        var more = rows.Count > pageSize;
        var items = rows.Take(pageSize).Select(row => Summary(row, context.Schema)).ToArray();
        var next = more ? TimeIdQueryCursor.Encode(new(items[^1].CreatedAtUtc, items[^1].Id), cursorContext) : null;
        return Result<CursorPage<QuerySchemeSummary>>.Success(new(items, next, more));
    }

    /// <summary>读取当前用户可见的方案，并按当前业务结构重新校验保存的条件。</summary>
    /// <param name="gridKey">业务列表的稳定网格键。</param>
    /// <param name="id">方案标识。</param>
    /// <param name="token">取消令牌。</param>
    /// <returns>可见方案即使配置过期或损坏也返回摘要，此时配置为空；不可见与不存在均返回未找到。</returns>
    internal async Task<Result<QuerySchemeDetail>> GetAsync(string gridKey, Guid id, CancellationToken token)
    {
        if (id == Guid.Empty) return Result<QuerySchemeDetail>.Failure(QuerySchemePolicy.InvalidError());
        var resolved = await ResolveAsync(gridKey, QuerySchemePermissions.Read, token).ConfigureAwait(false);
        if (!resolved.IsSuccess) return Result<QuerySchemeDetail>.Failure(resolved.Error!);
        var row = await FindAsync(resolved.Value!, id, token).ConfigureAwait(false);
        return row is null ? Result<QuerySchemeDetail>.Failure(NotFound()) : Result<QuerySchemeDetail>.Success(Detail(row, resolved.Value!.Schema));
    }

    /// <summary>按当前业务结构校验并保存本人方案；共享可见性不授予编辑权。</summary>
    /// <param name="gridKey">业务列表的稳定网格键。</param>
    /// <param name="id">空值表示新建；否则为本人已有方案的标识。</param>
    /// <param name="request">名称、结构、配置及并发版本；新建时版本为零。</param>
    /// <param name="token">取消令牌。</param>
    /// <returns>保存后的方案详情；新建达到个人上限或更新版本不符时返回对应失败。</returns>
    internal async Task<Result<QuerySchemeDetail>> SaveAsync(string gridKey, Guid? id, SaveQuerySchemeRequest request, CancellationToken token)
    {
        var resolved = await ResolveAsync(gridKey, id is null ? QuerySchemePermissions.Create : QuerySchemePermissions.Update, token).ConfigureAwait(false);
        if (!resolved.IsSuccess) return Result<QuerySchemeDetail>.Failure(resolved.Error!);
        var context = resolved.Value!; var name = request.Name?.Trim();
        if (string.IsNullOrEmpty(name) || name.Length > 64 || name.Any(char.IsControl) || id == Guid.Empty || (id is null ? request.Version != 0 : request.Version < 1))
            return Result<QuerySchemeDetail>.Failure(QuerySchemePolicy.InvalidError());
        var configuration = QuerySchemePolicy.Normalize(context.Schema, request.SchemaVersion, request.Configuration);
        if (!configuration.IsSuccess) return Result<QuerySchemeDetail>.Failure(configuration.Error!);
        var json = JsonSerializer.Serialize(configuration.Value!, SettingsJsonSerializerContext.Default.QuerySchemeConfiguration);
        return await transaction.ExecuteResultAsync(async cancellation =>
        {
            await LockAsync(context, cancellation).ConfigureAwait(false);
            if (id is null)
            {
                var count = await queries.QuerySingleOrDefaultAsync<long>(context.Sql.CountOwned, context.Args(), cancellation).ConfigureAwait(false);
                if (count >= QuerySchemePolicy.MaximumOwnedSchemes)
                    return Result<QuerySchemeDetail>.Failure(new(SettingsErrorCodes.QuerySchemeLimitReached, "The personal query scheme limit has been reached.", ErrorType.Validation));
            }
            else
            {
                var existing = await FindAsync(context, id.Value, cancellation).ConfigureAwait(false);
                if (existing?.OwnerUserId != context.Actor.UserId) return Result<QuerySchemeDetail>.Failure(NotFound());
                if (existing.Version != request.Version) return Result<QuerySchemeDetail>.Failure(Conflict());
            }
            var schemeId = id ?? ids.NewId();
            var changed = await commands.ExecuteAsync(id is null ? context.Sql.Insert : context.Sql.Update,
                context.Args(("Id", schemeId), ("Name", name), ("SchemaVersion", context.Schema.SchemaVersion),
                    ("ConfigurationJson", json), ("Version", request.Version), ("Now", clock.UtcNow.UtcDateTime)), cancellation).ConfigureAwait(false);
            if (changed != 1) return Result<QuerySchemeDetail>.Failure(Conflict());
            var saved = await FindAsync(context, schemeId, cancellation).ConfigureAwait(false);
            return Result<QuerySchemeDetail>.Success(Detail(saved!, context.Schema));
        }, token).ConfigureAwait(false);
    }

    /// <summary>变更本人方案在当前租户的共享状态；开启共享前重新校验配置。</summary>
    /// <param name="gridKey">业务列表的稳定网格键。</param>
    /// <param name="id">本人方案标识。</param>
    /// <param name="request">目标共享状态及已读取的方案版本。</param>
    /// <param name="token">取消令牌。</param>
    /// <returns>操作后的详情；版本正确且状态未变时返回现有详情，不推进版本。</returns>
    internal async Task<Result<QuerySchemeDetail>> ShareAsync(string gridKey, Guid id, ShareQuerySchemeRequest request, CancellationToken token)
    {
        var resolved = await ResolveAsync(gridKey, QuerySchemePermissions.Share, token).ConfigureAwait(false);
        if (!resolved.IsSuccess) return Result<QuerySchemeDetail>.Failure(resolved.Error!);
        var context = resolved.Value!;
        if (context.Actor.TenantId is null) return Result<QuerySchemeDetail>.Failure(Denied());
        if (request.Version < 1 || id == Guid.Empty) return Result<QuerySchemeDetail>.Failure(QuerySchemePolicy.InvalidError());
        return await transaction.ExecuteResultAsync(async cancellation =>
        {
            await LockAsync(context, cancellation).ConfigureAwait(false);
            var row = await FindAsync(context, id, cancellation).ConfigureAwait(false);
            if (row?.OwnerUserId != context.Actor.UserId) return Result<QuerySchemeDetail>.Failure(NotFound());
            if (row.Version != request.Version) return Result<QuerySchemeDetail>.Failure(Conflict());
            if (request.IsShared && !Detail(row, context.Schema).Summary.IsCompatible) return Result<QuerySchemeDetail>.Failure(QuerySchemePolicy.InvalidError());
            if (row.IsShared == request.IsShared) return Result<QuerySchemeDetail>.Success(Detail(row, context.Schema));
            var changed = await commands.ExecuteAsync(context.Sql.Share, context.Args(("Id", id), ("Version", request.Version),
                ("IsShared", request.IsShared), ("Now", clock.UtcNow.UtcDateTime)), cancellation).ConfigureAwait(false);
            return changed == 1 ? Result<QuerySchemeDetail>.Success(Detail((await FindAsync(context, id, cancellation).ConfigureAwait(false))!, context.Schema))
                : Result<QuerySchemeDetail>.Failure(Conflict());
        }, token).ConfigureAwait(false);
    }

    /// <summary>按版本删除本人方案，并在同一事务中清除本人对该方案的默认选择。</summary>
    /// <param name="gridKey">业务列表的稳定网格键。</param>
    /// <param name="id">本人方案标识。</param>
    /// <param name="version">已读取的方案版本。</param>
    /// <param name="token">取消令牌。</param>
    /// <returns>删除成功时为 true；缺失、不可编辑或版本冲突时返回失败。</returns>
    /// <remarks>不改写其他用户的默认选择，其引用在下次读取时判为不可用。</remarks>
    internal async Task<Result<bool>> DeleteAsync(string gridKey, Guid id, long version, CancellationToken token)
    {
        var resolved = await ResolveAsync(gridKey, QuerySchemePermissions.Delete, token).ConfigureAwait(false);
        if (!resolved.IsSuccess) return Result<bool>.Failure(resolved.Error!);
        if (version < 1 || id == Guid.Empty) return Result<bool>.Failure(QuerySchemePolicy.InvalidError());
        var context = resolved.Value!;
        return await transaction.ExecuteResultAsync(async cancellation =>
        {
            await LockAsync(context, cancellation).ConfigureAwait(false);
            var row = await FindAsync(context, id, cancellation).ConfigureAwait(false);
            if (row?.OwnerUserId != context.Actor.UserId) return Result<bool>.Failure(NotFound());
            if (row.Version != version) return Result<bool>.Failure(Conflict());
            if (await commands.ExecuteAsync(context.Sql.Delete, context.Args(("Id", id), ("Version", version)), cancellation).ConfigureAwait(false) != 1)
                return Result<bool>.Failure(Conflict());
            // 仅更新本人的默认；其他用户的共享默认在读取时判为失效，不跨用户改偏好。
            await commands.ExecuteAsync(context.Sql.ClearOwnDefault, context.Args(("Id", id)), cancellation).ConfigureAwait(false);
            return Result<bool>.Success(true);
        }, token).ConfigureAwait(false);
    }

    /// <summary>读取当前用户在当前作用域及网格的默认方案，不改写失效选择。</summary>
    /// <param name="gridKey">业务列表的稳定网格键。</param>
    /// <param name="token">取消令牌。</param>
    /// <returns>未选择与原选择不可用时均无方案，只有后者标记为不可用。</returns>
    internal async Task<Result<DefaultQuerySchemeResponse>> GetDefaultAsync(string gridKey, CancellationToken token)
    {
        var resolved = await ResolveAsync(gridKey, QuerySchemePermissions.Read, token).ConfigureAwait(false);
        return resolved.IsSuccess ? Result<DefaultQuerySchemeResponse>.Success(await ReadDefaultAsync(resolved.Value!, token).ConfigureAwait(false))
            : Result<DefaultQuerySchemeResponse>.Failure(resolved.Error!);
    }

    /// <summary>为当前用户设置或清除当前作用域及网格的默认方案。</summary>
    /// <param name="gridKey">业务列表的稳定网格键。</param>
    /// <param name="request">目标方案标识及个人默认记录的版本，不使用方案自身的版本。</param>
    /// <param name="token">取消令牌。</param>
    /// <returns>更新后的默认状态；版本冲突或目标方案不可见、不可用时返回失败。</returns>
    internal async Task<Result<DefaultQuerySchemeResponse>> SetDefaultAsync(string gridKey, SetDefaultQuerySchemeRequest request, CancellationToken token)
    {
        var resolved = await ResolveAsync(gridKey, QuerySchemePermissions.SetDefault, token).ConfigureAwait(false);
        if (!resolved.IsSuccess) return Result<DefaultQuerySchemeResponse>.Failure(resolved.Error!);
        if (request.Version < 0 || request.SchemeId == Guid.Empty) return Result<DefaultQuerySchemeResponse>.Failure(QuerySchemePolicy.InvalidError());
        var context = resolved.Value!;
        return await transaction.ExecuteResultAsync(async cancellation =>
        {
            var state = await LockAsync(context, cancellation).ConfigureAwait(false);
            if (state.Version != request.Version) return Result<DefaultQuerySchemeResponse>.Failure(Conflict());
            if (request.SchemeId is { } id)
            {
                var row = await FindAsync(context, id, cancellation).ConfigureAwait(false);
                if (row is null) return Result<DefaultQuerySchemeResponse>.Failure(NotFound());
                if (!Detail(row, context.Schema).Summary.IsCompatible) return Result<DefaultQuerySchemeResponse>.Failure(QuerySchemePolicy.InvalidError());
            }
            if (state.DefaultSchemeId != request.SchemeId
                && await commands.ExecuteAsync(context.Sql.UpdateDefault, context.Args(("SchemeId", request.SchemeId), ("Version", request.Version)), cancellation).ConfigureAwait(false) != 1)
                return Result<DefaultQuerySchemeResponse>.Failure(Conflict());
            return Result<DefaultQuerySchemeResponse>.Success(await ReadDefaultAsync(context, cancellation).ConfigureAwait(false));
        }, token).ConfigureAwait(false);
    }

    private async Task<DefaultQuerySchemeResponse> ReadDefaultAsync(Context context, CancellationToken token)
    {
        var state = await queries.QuerySingleOrDefaultAsync<QuerySchemeDefaultRecord>(context.Sql.FindDefault, context.Args(), token).ConfigureAwait(false);
        if (state?.DefaultSchemeId is not { } id) return new(null, false, state?.Version ?? 0);
        var row = await FindAsync(context, id, token).ConfigureAwait(false);
        var detail = row is null ? null : Detail(row, context.Schema);
        return new(detail?.Summary.IsCompatible == true ? detail : null, detail?.Summary.IsCompatible != true, state.Version);
    }

    private async Task<QuerySchemeDefaultRecord> LockAsync(Context context, CancellationToken token)
    {
        await commands.ExecuteAsync(context.Sql.EnsureDefault, context.Args(("DefaultId", ids.NewId()), ("Now", clock.UtcNow.UtcDateTime)), token).ConfigureAwait(false);
        return (await queries.QuerySingleOrDefaultAsync<QuerySchemeDefaultRecord>(context.Sql.LockDefault, context.Args(), token).ConfigureAwait(false))!;
    }

    private Task<QuerySchemeRecord?> FindAsync(Context context, Guid id, CancellationToken token) =>
        queries.QuerySingleOrDefaultAsync<QuerySchemeRecord>(context.Sql.FindVisible, context.Args(("Id", id)), token);

    private async Task<Result<Context>> ResolveAsync(string gridKey, string permission, CancellationToken token)
    {
        if (!catalog.TryGet(gridKey, out var schema)) return Result<Context>.Failure(NotFound());
        // 跨模块权威读取在进入本地事务之前完成；方案不能提升业务权限或切换可信作用域。
        var actor = await authorization.AuthorizeAllAsync([permission, schema.ReadPermission], token).ConfigureAwait(false);
        if (actor is null || actor.UserId == Guid.Empty || actor.TenantId == Guid.Empty || (tenant.IsHost
                ? actor.TenantId is not null || !schema.SupportsHost
                : !tenant.IsAvailable || actor.TenantId != tenant.Id || !schema.SupportsTenant)) return Result<Context>.Failure(Denied());
        return Result<Context>.Success(new(schema, actor, actor.TenantId is { } tenantId ? $"tenant:{tenantId:N}" : "host", QuerySchemeSql.For(tenant.IsHost, database.Value.Provider)));
    }

    private static QuerySchemeSummary Summary(QuerySchemeRecord row, QuerySchemeDefinition schema) =>
        new(row.Id, row.Name, row.OwnerUserId, row.SchemaVersion, row.IsShared, row.SchemaVersion == schema.SchemaVersion, row.CreatedAtUtc, row.UpdatedAtUtc, row.Version);

    private static QuerySchemeDetail Detail(QuerySchemeRecord row, QuerySchemeDefinition schema)
    {
        var summary = Summary(row, schema);
        if (!summary.IsCompatible || string.IsNullOrWhiteSpace(row.ConfigurationJson) || Encoding.UTF8.GetByteCount(row.ConfigurationJson) > QuerySchemePolicy.MaximumConfigurationBytes)
            return new(summary with { IsCompatible = false }, null);
        try
        {
            var configuration = JsonSerializer.Deserialize(row.ConfigurationJson, SettingsJsonSerializerContext.Default.QuerySchemeConfiguration);
            var checkedValue = QuerySchemePolicy.Normalize(schema, row.SchemaVersion, configuration);
            return checkedValue.IsSuccess ? new(summary, checkedValue.Value) : new(summary with { IsCompatible = false }, null);
        }
        catch (JsonException) { return new(summary with { IsCompatible = false }, null); }
    }

    private static Error NotFound() => new(SettingsErrorCodes.QuerySchemeNotFound, "The query scheme or business schema was not found.", ErrorType.NotFound);
    private static Error Conflict() => new(SettingsErrorCodes.QuerySchemeVersionConflict, "The query scheme has changed. Reload it before trying again.", ErrorType.Conflict);
    private static Error Denied() => new(CommonErrorCodes.PermissionDenied, "The current session cannot access this business query schema.", ErrorType.Forbidden);
}
