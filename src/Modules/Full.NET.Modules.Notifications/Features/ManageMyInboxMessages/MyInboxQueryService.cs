using Full.NET.Abstractions.Results;
using Full.NET.Abstractions.Tenancy;
using Full.NET.Abstractions.Time;
using Full.NET.Data.Abstractions;
using Full.NET.Modules.Notifications.Contracts;
using Full.NET.Modules.Notifications.Persistence;
using Microsoft.Extensions.Options;

namespace Full.NET.Modules.Notifications.Features.ManageMyInboxMessages;

/// <summary>当前用户站内信分页查询与未读计数；作用域只来自受信会话。</summary>
internal sealed class MyInboxQueryService(
    IQueryExecutor queryExecutor,
    IMultiResultQueryExecutor multiResultQueryExecutor,
    ICurrentTenant currentTenant,
    IClock clock,
    IOptions<DatabaseOptions> databaseOptions)
{
    /// <summary>精确读取本人当前作用域的消息；深链不依赖分页位置，也不隐式改变已读状态。</summary>
    public async Task<Result<InboxMessageResponse>> GetAsync(
        Guid recipientUserId, Guid messageId, CancellationToken cancellationToken = default)
    {
        var scope = NotificationInboxScope.Resolve(currentTenant);
        var row = await queryExecutor.QuerySingleOrDefaultAsync<InboxMessageRecord>(
            InboxMessageSql.FindForRecipientById,
            NotificationPlatformSqlParameters.Create(("Id", messageId), ("RecipientUserId", recipientUserId),
                ("TenantScopeKey", scope.TenantScopeKey)), cancellationToken).ConfigureAwait(false);
        return row is null
            ? Result<InboxMessageResponse>.Failure(new Error(NotificationsErrorCodes.InboxMessageNotFound,
                "The inbox message was not found.", ErrorType.NotFound))
            : Result<InboxMessageResponse>.Success(Map(row));
    }

    /// <summary>
    /// 按收件人与当前作用域分页查询站内信，按创建时间倒序排列。
    /// </summary>
    /// <remarks>
    /// 查询以 <paramref name="recipientUserId"/> 与受信 <c>TenantScopeKey</c> 共同作为行守卫，
    /// 收件人标识必须来自可信认证上下文；分页参数在服务端做上下界钳制。
    /// </remarks>
    public async Task<Result<PagedResult<InboxMessageResponse>>> ListAsync(
        Guid recipientUserId,
        int page,
        int pageSize,
        InboxMessageListFilter? filter = null,
        CancellationToken cancellationToken = default)
    {
        page = Math.Max(page, 1);
        pageSize = Math.Clamp(pageSize, 1, 100);
        var title = NormalizeTitle(filter?.Title);
        var timeRangeError = new NotificationsContainsTimeRangePolicy(clock).Validate(
            filter?.FromUtc,
            filter?.ToUtc,
            title is not null,
            out var effectiveFromUtc,
            out var effectiveToUtc);
        if (timeRangeError is not null)
        {
            return Result<PagedResult<InboxMessageResponse>>.Failure(timeRangeError);
        }

        var offset = (long)(page - 1) * pageSize;
        var scope = NotificationInboxScope.Resolve(currentTenant);
        var parameters = BuildFilterParameters(
            scope.TenantScopeKey, recipientUserId, filter, title, effectiveFromUtc, effectiveToUtc, offset, pageSize);

        var pageResult = await multiResultQueryExecutor.QueryMultipleAsync(
                ResolveRecipientPageStatement(),
                parameters,
                async (reader, _) =>
                {
                    var total = await reader.ReadSingleOrDefaultAsync<long>().ConfigureAwait(false);
                    var rows = await reader.ReadAsync<InboxMessageRecord>().ConfigureAwait(false);
                    return (Total: total, Rows: rows);
                },
                cancellationToken)
            .ConfigureAwait(false);

        return Result<PagedResult<InboxMessageResponse>>.Success(
            new PagedResult<InboxMessageResponse>(
                pageResult.Rows.Select(Map).ToArray(),
                page,
                pageSize,
                pageResult.Total));
    }

    /// <summary>收件箱顺序浏览。仅多取一行判断下一页，跨范围或筛选变更必须从首页重新读取。</summary>
    public async Task<Result<CursorPage<InboxMessageResponse>>> ListCursorAsync(
        Guid recipientUserId, int pageSize, string? cursor, InboxMessageListFilter filter, CancellationToken cancellationToken)
    {
        var scope = NotificationInboxScope.Resolve(currentTenant);
        var title = NormalizeTitle(filter.Title);
        // 生成游标后不允许默认时间窗随时钟滑动，标题检索由客户端冻结起止时间。
        if (title is not null && (filter.FromUtc is null || filter.ToUtc is null))
            return Result<CursorPage<InboxMessageResponse>>.Failure(new Error(NotificationsErrorCodes.InboxContainsTimeRangeRequired,
                "Cursor searches require both fromUtc and toUtc.", ErrorType.Validation));
        var error = new NotificationsContainsTimeRangePolicy(clock).Validate(
            filter.FromUtc, filter.ToUtc, title is not null, out var from, out var to);
        if (error is not null) return Result<CursorPage<InboxMessageResponse>>.Failure(error);
        pageSize = Math.Clamp(pageSize, 1, 100);
        var parameters = BuildFilterParameters(scope.TenantScopeKey, recipientUserId, filter, title, from, to, 0, pageSize + 1);
        parameters.Remove("Offset");
        // 变长字段使用长度前缀，避免分隔符出现在标题或场景键中导致上下文重叠。
        static string Part(object? text) => text is string value ? $"{value.Length}:{value}" : "-";
        var context = FormattableString.Invariant(
            $"inbox/v1/{scope.TenantScopeKey}/{recipientUserId:N}/{from?.UtcTicks}/{to?.UtcTicks}/{filter.Archived}/{Part(title)}{Part(parameters["Status"])}{Part(parameters["ProducerKey"])}{Part(parameters["SceneKey"])}");
        if (cursor is not null)
        {
            if (!TimeIdQueryCursor.TryDecode(cursor, context, out var position))
                return Result<CursorPage<InboxMessageResponse>>.Failure(new Error(CommonErrorCodes.RequestInvalid,
                    "The inbox cursor is invalid.", ErrorType.Validation));
            parameters.Add("BeforeUtc", position.CreatedAtUtc.UtcDateTime);
            parameters.Add("AfterId", position.Id);
        }

        var first = cursor is null;
        var server = scope.IsHost
            ? first ? InboxMessageSql.HostFirstSqlServer : InboxMessageSql.HostAfterSqlServer
            : first ? InboxMessageSql.TenantFirstSqlServer : InboxMessageSql.TenantAfterSqlServer;
        var reference = scope.IsHost
            ? first ? InboxMessageSql.HostFirstMySql : InboxMessageSql.HostAfterMySql
            : first ? InboxMessageSql.TenantFirstMySql : InboxMessageSql.TenantAfterMySql;
        var statement = SqlStatementSelector.SelectReference(databaseOptions.Value.Provider, server, reference);
        var rows = await queryExecutor.QueryAsync<InboxMessageRecord>(statement, parameters, cancellationToken).ConfigureAwait(false);
        var hasMore = rows.Count > pageSize;
        var items = rows.Take(pageSize).Select(Map).ToArray();
        var next = hasMore ? TimeIdQueryCursor.Encode(new(rows[pageSize - 1].CreatedAtUtc, rows[pageSize - 1].Id), context) : null;
        return Result<CursorPage<InboxMessageResponse>>.Success(new(items, next, hasMore));
    }

    /// <summary>按发送者与当前作用域分页查询已发送站内信。</summary>
    public async Task<Result<PagedResult<SentInboxMessageResponse>>> ListSentAsync(
        Guid senderUserId,
        int page,
        int pageSize,
        InboxMessageListFilter? filter = null,
        CancellationToken cancellationToken = default)
    {
        page = Math.Max(page, 1);
        pageSize = Math.Clamp(pageSize, 1, 100);
        var title = NormalizeTitle(filter?.Title);
        var timeRangeError = new NotificationsContainsTimeRangePolicy(clock).Validate(
            filter?.FromUtc,
            filter?.ToUtc,
            title is not null,
            out var effectiveFromUtc,
            out var effectiveToUtc);
        if (timeRangeError is not null)
        {
            return Result<PagedResult<SentInboxMessageResponse>>.Failure(timeRangeError);
        }

        var offset = (long)(page - 1) * pageSize;
        var scope = NotificationInboxScope.Resolve(currentTenant);
        var parameters = BuildSentFilterParameters(
            scope.TenantScopeKey, senderUserId, title, effectiveFromUtc, effectiveToUtc, offset, pageSize);

        var pageResult = await multiResultQueryExecutor.QueryMultipleAsync(
                ResolveSenderPageStatement(),
                parameters,
                async (reader, _) =>
                {
                    var total = await reader.ReadSingleOrDefaultAsync<long>().ConfigureAwait(false);
                    var rows = await reader.ReadAsync<InboxMessageRecord>().ConfigureAwait(false);
                    return (Total: total, Rows: rows);
                },
                cancellationToken)
            .ConfigureAwait(false);
        var total = pageResult.Total;
        var rows = pageResult.Rows;

        return Result<PagedResult<SentInboxMessageResponse>>.Success(
            new PagedResult<SentInboxMessageResponse>(
                rows.Select(MapSent).ToArray(),
                page,
                pageSize,
                total));
    }

    /// <summary>
    /// 查询指定收件人在当前作用域的未读站内信数量，作为实时徽标的权威值。
    /// </summary>
    public async Task<Result<InboxUnreadCountResponse>> GetUnreadCountAsync(
        Guid recipientUserId,
        CancellationToken cancellationToken = default)
    {
        var scope = NotificationInboxScope.Resolve(currentTenant);
        var unreadCount = await queryExecutor.QuerySingleOrDefaultAsync<long>(
                InboxMessageSql.CountUnreadForRecipient,
                NotificationPlatformSqlParameters.Create(
                    ("RecipientUserId", recipientUserId),
                    ("TenantScopeKey", scope.TenantScopeKey),
                    ("UnreadStatus", InboxMessageStatuses.Unread)),
                cancellationToken)
            .ConfigureAwait(false);

        return Result<InboxUnreadCountResponse>.Success(
            new InboxUnreadCountResponse((int)unreadCount));
    }

    internal static InboxMessageResponse Map(InboxMessageRecord record) =>
        new(
            record.Id,
            record.Title,
            record.RevokedAtUtc is null ? record.Content : string.Empty,
            record.Status,
            record.ReadAtUtc,
            record.CreatedAtUtc,
            record.CreatedByUserId, record.ArchivedAtUtc, record.RevokedAtUtc, record.RevocationReason,
            record.RevokedAtUtc is null && record.DeepLinkJson is not null
                ? System.Text.Json.JsonSerializer.Deserialize(record.DeepLinkJson,
                    Serialization.NotificationsJsonSerializerContext.Default.NotificationDeepLink) : null,
            record.ProducerKey, record.SceneKey);

    internal static SentInboxMessageResponse MapSent(InboxMessageRecord record) =>
        new(
            record.Id,
            record.RecipientUserId,
            record.Title,
            record.Content,
            record.Status,
            record.ReadAtUtc,
            record.CreatedAtUtc);

    private SqlStatement ResolveRecipientPageStatement() =>
        SqlStatementSelector.SelectReference(databaseOptions.Value.Provider,
            InboxMessageSql.PageForRecipientSqlServer, InboxMessageSql.PageForRecipientMySql,
            distributedReference: InboxMessageSql.PageForRecipientMySql);

    private SqlStatement ResolveSenderPageStatement() =>
        SqlStatementSelector.SelectReference(databaseOptions.Value.Provider,
            InboxMessageSql.PageForSenderSqlServer, InboxMessageSql.PageForSenderMySql,
            distributedReference: InboxMessageSql.PageForSenderMySql);

    private static Dictionary<string, object?> BuildFilterParameters(
        string tenantScopeKey,
        Guid recipientUserId,
        InboxMessageListFilter? filter,
        string? title,
        DateTimeOffset? createdFromUtc,
        DateTimeOffset? createdToUtc,
        long offset,
        int pageSize)
    {
        var status = NormalizeStatusFilter(filter?.Status);
        return NotificationPlatformSqlParameters.Create(
            ("RecipientUserId", recipientUserId),
            ("TenantScopeKey", tenantScopeKey),
            ("Offset", offset),
            ("PageSize", pageSize),
            ("Title", title),
            ("TitlePattern", title is null ? null : $"%{title}%"),
            ("Status", status), ("Archived", filter?.Archived == true),
            ("ProducerKey", string.IsNullOrWhiteSpace(filter?.ProducerKey) ? null : filter.ProducerKey.Trim()),
            ("SceneKey", string.IsNullOrWhiteSpace(filter?.SceneKey) ? null : filter.SceneKey.Trim()),
            ("CreatedFromUtc", createdFromUtc),
            ("CreatedToUtc", createdToUtc));
    }

    private static Dictionary<string, object?> BuildSentFilterParameters(
        string tenantScopeKey,
        Guid senderUserId,
        string? title,
        DateTimeOffset? createdFromUtc,
        DateTimeOffset? createdToUtc,
        long offset,
        int pageSize)
    {
        return NotificationPlatformSqlParameters.Create(
            ("CreatedByUserId", senderUserId),
            ("TenantScopeKey", tenantScopeKey),
            ("Offset", offset),
            ("PageSize", pageSize),
            ("Title", title),
            ("TitlePattern", title is null ? null : $"%{title}%"),
            ("CreatedFromUtc", createdFromUtc),
            ("CreatedToUtc", createdToUtc));
    }

    private static string? NormalizeTitle(string? title)
    {
        var normalized = title?.Trim();
        return string.IsNullOrEmpty(normalized) ? null : normalized;
    }

    internal static string? NormalizeStatusFilter(string? status)
    {
        if (string.IsNullOrWhiteSpace(status))
        {
            return null;
        }

        var normalized = status.Trim();
        return normalized is InboxMessageStatuses.Read or InboxMessageStatuses.Unread
            ? normalized
            : null;
    }
}
