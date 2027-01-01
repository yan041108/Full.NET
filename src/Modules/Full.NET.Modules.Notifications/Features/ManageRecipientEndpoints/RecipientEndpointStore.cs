using System.Net.Mail;
using Full.NET.Abstractions.Ids;
using Full.NET.Abstractions.Messaging;
using Full.NET.Abstractions.Results;
using Full.NET.Abstractions.Tenancy;
using Full.NET.Abstractions.Time;
using Full.NET.Data.Abstractions;
using Full.NET.Modules.Notifications.Contracts;
using Full.NET.Modules.Notifications.Domain;
using Full.NET.Modules.Notifications.Persistence;
using Full.NET.Modules.Notifications.Providers;
using Full.NET.Modules.Notifications.Providers.AliyunSms;
using Full.NET.Modules.Notifications.Providers.DingTalk;
using Full.NET.Modules.Notifications.Providers.WeCom;
using Full.NET.Modules.Notifications.Providers.WeChatMiniProgram;
using Microsoft.Extensions.Options;
using Microsoft.Extensions.Configuration;

namespace Full.NET.Modules.Notifications.Features.ManageRecipientEndpoints;

/// <summary>按受信作用域登记收件端点；查询只返回掩码与验证状态。</summary>
/// <param name="queryExecutor">执行受作用域保护的读取和行锁查询。</param>
/// <param name="commandExecutor">执行受保护端点的插入与删除。</param>
/// <param name="transaction">协调检查、锁和写入使用同一数据库事务。</param>
/// <param name="currentTenant">提供 Host 或 Tenant 的受信作用域。</param>
/// <param name="protector">在原值落库前执行 Data Protection。</param>
/// <param name="clock">提供可测试的 UTC 时间。</param>
/// <param name="idGenerator">生成 UUID v7 逻辑主键。</param>
/// <param name="providerAdapters">提供闭合 ProviderType 与端点类型目录。</param>
/// <param name="databaseOptions">选择端点归属锁及首次登记的并发处理方式。</param>
/// <param name="configuration">提供部署侧已核实的企业账号归属。</param>
internal sealed class RecipientEndpointStore(
    IQueryExecutor queryExecutor,
    ICommandExecutor commandExecutor,
    ICommandTransaction transaction,
    ICurrentTenant currentTenant,
    NotificationRecipientEndpointProtector protector,
    IClock clock,
    IIdGenerator idGenerator,
    IEnumerable<INotificationProviderAdapter> providerAdapters,
    IOptions<DatabaseOptions> databaseOptions, IConfiguration configuration)
{
    /// <summary>列出当前用户在当前受信作用域下的全部脱敏收件端点。</summary>
    /// <param name="userId">从认证 Claim 解析的当前用户标识。</param>
    /// <param name="cancellationToken">用于取消数据库查询的令牌。</param>
    /// <returns>不包含原值或受保护值的端点集合。</returns>
    public async Task<Result<IReadOnlyList<RecipientEndpointResponse>>> ListMineAsync(
        Guid userId,
        CancellationToken cancellationToken = default)
    {
        var scope = NotificationInboxScope.Resolve(currentTenant);
        var rows = await queryExecutor.QueryAsync<NotificationRecipientEndpointRecord>(
                NotificationRecipientEndpointSql.ListMaskedByScopeUser,
                NotificationPlatformSqlParameters.Create(
                    ("TenantScopeKey", scope.TenantScopeKey),
                    ("UserId", userId)),
                cancellationToken)
            .ConfigureAwait(false);
        return Result<IReadOnlyList<RecipientEndpointResponse>>.Success(rows.Select(Map).ToArray());
    }

    /// <summary>由当前用户登记待验证端点，验证状态不接受客户端输入。</summary>
    /// <param name="userId">从认证 Claim 解析的当前用户标识。</param>
    /// <param name="request">只包含 Profile 版本、端点类型和原值的请求。</param>
    /// <param name="cancellationToken">用于取消事务和数据库命令的令牌。</param>
    /// <returns>仅包含掩码和待验证状态的端点响应。</returns>
    public Task<Result<RecipientEndpointResponse>> CreateMineAsync(
        Guid userId,
        CreateMyRecipientEndpointRequest request,
        CancellationToken cancellationToken = default)
    {
        var kind = request.EndpointKindKey?.Trim() ?? string.Empty;
        var rawValue = request.RawValue;
        if (rawValue is null)
            return Task.FromResult(Result<RecipientEndpointResponse>.Failure(EndpointValidationFailed()));

        // 小程序只能经认证码交换登记。企业账号必须与部署侧按租户、版本和本人固定的映射一致。
        var initialStatus = NotificationRecipientEndpointStatuses.Pending;
        if (kind is "dingtalk" or "wecom")
        {
            var scope = NotificationInboxScope.Resolve(currentTenant);
            if (!NotificationVerifiedAccount.Matches(configuration, scope.TenantScopeKey, request.ProviderProfileVersionId, userId, rawValue.Trim()))
                return Task.FromResult(Result<RecipientEndpointResponse>.Failure(EndpointValidationFailed()));
            initialStatus = NotificationRecipientEndpointStatuses.Verified;
        }
        else if (kind is not ("email" or "sms"))
            return Task.FromResult(Result<RecipientEndpointResponse>.Failure(EndpointValidationFailed()));
        return UpsertAsync(
            userId,
            request.ProviderProfileVersionId,
            kind,
            rawValue,
            initialStatus,
            cancellationToken);
    }

    /// <summary>删除当前用户在当前受信作用域下拥有的端点。</summary>
    /// <param name="userId">从认证 Claim 解析的当前用户标识。</param>
    /// <param name="endpointId">待删除端点标识。</param>
    /// <param name="cancellationToken">用于取消事务和数据库命令的令牌。</param>
    /// <returns>删除成功时返回 true；越权和不存在统一返回未找到。</returns>
    public Task<Result<bool>> DeleteMineAsync(
        Guid userId,
        Guid endpointId,
        CancellationToken cancellationToken = default) =>
        transaction.ExecuteResultAsync(
            async token =>
            {
                var scope = NotificationInboxScope.Resolve(currentTenant);
                var endpoint = NotificationPlatformSqlParameters.Create(
                    ("Id", endpointId), ("TenantScopeKey", scope.TenantScopeKey), ("UserId", userId));
                var lockStatement = SqlStatementSelector.SelectReference(databaseOptions.Value.Provider,
                    NotificationRecipientEndpointSql.LockOwnedSqlServer, NotificationRecipientEndpointSql.LockOwnedForUpdate,
                    distributedReference: NotificationRecipientEndpointSql.LockOwnedForUpdate);
                var owned = await queryExecutor.QuerySingleOrDefaultAsync<Guid?>(lockStatement, endpoint, token)
                    .ConfigureAwait(false);
                if (owned is null) return Result<bool>.Failure(EndpointNotFound());

                // 与验证码事务使用相同的端点行锁，先删引用记录，再删除已锁定的端点。
                await commandExecutor.ExecuteAsync(
                    NotificationRecipientEndpointChallengeSql.DeleteOwnedByEndpoint,
                    NotificationPlatformSqlParameters.Create(
                        ("RecipientEndpointId", owned.Value), ("TenantScopeKey", scope.TenantScopeKey), ("UserId", userId)),
                    token).ConfigureAwait(false);
                var affected = await commandExecutor.ExecuteAsync(NotificationRecipientEndpointSql.DeleteMine, endpoint, token)
                    .ConfigureAwait(false);
                return affected == 0
                    ? Result<bool>.Failure(EndpointNotFound())
                    : Result<bool>.Success(true);
            },
            cancellationToken);

    /// <summary>
    /// 在可信模块边界登记指定验证状态的端点；HTTP 当前用户入口只能调用
    /// <see cref="CreateMineAsync"/> 并固定为待验证。
    /// </summary>
    /// <param name="actorUserId">端点所属且发起登记的用户标识。</param>
    /// <param name="providerProfileVersionId">当前作用域最新发布并启用的 Profile 版本标识。</param>
    /// <param name="endpointKindKey">Adapter 声明的端点类型键。</param>
    /// <param name="rawValue">需要在落库前保护的端点原值。</param>
    /// <param name="verificationStatusKey">可信模块边界提供的验证状态。</param>
    /// <param name="cancellationToken">用于取消事务和数据库命令的令牌。</param>
    /// <returns>登记后的脱敏端点。</returns>
    public async Task<Result<RecipientEndpointResponse>> UpsertAsync(
        Guid actorUserId,
        Guid providerProfileVersionId,
        string endpointKindKey,
        string rawValue,
        string verificationStatusKey,
        CancellationToken cancellationToken = default)
    {
        try
        {
            return await transaction.ExecuteResultAsync(
                token => UpsertCoreAsync(actorUserId, providerProfileVersionId, endpointKindKey, rawValue,
                    verificationStatusKey, token), cancellationToken).ConfigureAwait(false);
        }
        catch (DataCommandException error) when (error.Kind == DataCommandFailureKind.UniqueConstraint
            && databaseOptions.Value.Provider is DatabaseProvider.TiDb or DatabaseProvider.OceanBase)
        {
            // 首次登记没有可锁的行。仅将同一业务键的竞争归为重复登记，其他唯一冲突继续上抛。
            var scope = NotificationInboxScope.Resolve(currentTenant);
            var winner = await queryExecutor.QuerySingleOrDefaultAsync<Guid>(
                NotificationRecipientEndpointSql.FindIdByUserProfileKind,
                EndpointKey(scope, actorUserId, providerProfileVersionId, endpointKindKey.Trim()), cancellationToken)
                .ConfigureAwait(false);
            if (winner == Guid.Empty) throw;
            return EndpointConflict();
        }
    }

    /// <summary>在单一事务内完成 Profile 校验、重复登记检查和端点写入。</summary>
    /// <param name="actorUserId">端点所属用户标识。</param>
    /// <param name="providerProfileVersionId">不可变 Profile 版本标识。</param>
    /// <param name="endpointKindKey">端点类型键。</param>
    /// <param name="rawValue">端点原值。</param>
    /// <param name="verificationStatusKey">可信调用方指定的验证状态。</param>
    /// <param name="cancellationToken">用于取消数据库工作的令牌。</param>
    /// <returns>成功时只返回脱敏投影。</returns>
    private async Task<Result<RecipientEndpointResponse>> UpsertCoreAsync(
        Guid actorUserId,
        Guid providerProfileVersionId,
        string endpointKindKey,
        string rawValue,
        string verificationStatusKey,
        CancellationToken cancellationToken)
    {
        var kind = endpointKindKey?.Trim() ?? string.Empty;
        var value = rawValue?.Trim() ?? string.Empty;
        var status = verificationStatusKey?.Trim() ?? string.Empty;
        if (kind.Length is < 1 or > 32 || value.Length is < 1 or > 256
            || !IsValidEndpointValue(value, kind)
            || status is not (NotificationRecipientEndpointStatuses.Pending
                or NotificationRecipientEndpointStatuses.Verified
                or NotificationRecipientEndpointStatuses.Failed))
        {
            return Result<RecipientEndpointResponse>.Failure(EndpointValidationFailed());
        }

        var scope = NotificationInboxScope.Resolve(currentTenant);
        var providerTypeKey = await queryExecutor.QuerySingleOrDefaultAsync<string>(
                NotificationRecipientEndpointSql.FindPublishedProviderTypeForScope,
                NotificationPlatformSqlParameters.Create(
                    ("ProviderProfileVersionId", providerProfileVersionId),
                    ("TenantScopeKey", scope.TenantScopeKey)),
                cancellationToken)
            .ConfigureAwait(false);
        if (string.IsNullOrWhiteSpace(providerTypeKey))
        {
            // ProfileVersion 的 Guid 是全局标识，但仍必须与当前作用域和最新发布指针联合授权。
            return Result<RecipientEndpointResponse>.Failure(new Error(
                NotificationsErrorCodes.ProviderProfileNotFound,
                "The provider profile was not found in the current scope.",
                ErrorType.NotFound));
        }

        var matchingAdapters = providerAdapters
            .Where(adapter => string.Equals(
                adapter.Descriptor.ProviderTypeKey,
                providerTypeKey,
                StringComparison.Ordinal))
            .Take(2)
            .ToArray();
        if (matchingAdapters.Length != 1
            || !string.Equals(
                matchingAdapters[0].RecipientEndpointKindKey,
                kind,
                StringComparison.Ordinal))
        {
            // 客户端不能为 Profile 自行发明端点类型；类型必须来自闭合 Adapter 目录。
            return Result<RecipientEndpointResponse>.Failure(EndpointValidationFailed());
        }

        var existingStatement = SqlStatementSelector.SelectReference(databaseOptions.Value.Provider,
            NotificationRecipientEndpointSql.LockExistingSqlServer, NotificationRecipientEndpointSql.LockExistingMySql,
            distributedReference: NotificationRecipientEndpointSql.FindIdByUserProfileKind);
        var existingId = await queryExecutor.QuerySingleOrDefaultAsync<Guid>(
                existingStatement, EndpointKey(scope, actorUserId, providerProfileVersionId, kind), cancellationToken)
            .ConfigureAwait(false);
        if (existingId != Guid.Empty)
        {
            return EndpointConflict();
        }

        var now = clock.UtcNow;
        var id = idGenerator.NewId();
        await commandExecutor.ExecuteAsync(
                NotificationRecipientEndpointSql.Insert,
                NotificationPlatformSqlParameters.Create(
                    ("Id", id),
                    ("InboxTenantId", scope.TenantId),
                    ("ScopeKey", scope.ScopeKey),
                    ("TenantScopeKey", scope.TenantScopeKey),
                    ("UserId", actorUserId),
                    ("ProviderProfileVersionId", providerProfileVersionId),
                    ("EndpointKindKey", kind),
                    ("ProtectedValue", protector.Protect(value)),
                    ("MaskedValue", NotificationRecipientEndpointMasker.Mask(value, kind)),
                    ("VerificationStatusKey", status),
                    ("CreatedAtUtc", now)),
                cancellationToken)
            .ConfigureAwait(false);

        var record = await queryExecutor.QuerySingleOrDefaultAsync<NotificationRecipientEndpointRecord>(
                NotificationRecipientEndpointSql.FindMaskedById,
                NotificationPlatformSqlParameters.Create(
                    ("Id", id),
                    ("TenantScopeKey", scope.TenantScopeKey)),
                cancellationToken)
            .ConfigureAwait(false);
        return record is null
            ? Result<RecipientEndpointResponse>.Failure(EndpointValidationFailed())
            : Result<RecipientEndpointResponse>.Success(Map(record));
    }

    /// <summary>验证端点原值；邮箱禁止 display-name 等可产生歧义的扩展格式。</summary>
    /// <param name="value">已经去除首尾空白的端点原值。</param>
    /// <param name="kind">Adapter 声明的端点类型键。</param>
    /// <returns>原值满足对应闭合格式时返回 true。</returns>
    private static bool IsValidEndpointValue(string value, string kind)
    {
        if (string.Equals(kind, "email", StringComparison.Ordinal))
        {
            return MailAddress.TryCreate(value, out var address)
                && string.Equals(address.Address, value, StringComparison.OrdinalIgnoreCase);
        }

        if (string.Equals(kind, "sms", StringComparison.Ordinal))
        {
            return AliyunSmsNotificationProviderAdapter.IsValidChinaMobilePhone(value);
        }

        if (string.Equals(kind, "dingtalk", StringComparison.Ordinal))
        {
            return DingTalkNotificationProviderAdapter.IsValidDingTalkUserId(value);
        }

        if (string.Equals(kind, "wecom", StringComparison.Ordinal))
        {
            return WeComNotificationProviderAdapter.IsValidWeComUserId(value);
        }

        if (string.Equals(kind, "wechat_miniprogram", StringComparison.Ordinal))
        {
            return WeChatMiniProgramNotificationProviderAdapter.IsValidOpenId(value);
        }

        return true;
    }

    private static Dictionary<string, object?> EndpointKey(
        NotificationInboxScope scope, Guid userId, Guid profileVersionId, string kind) =>
        NotificationPlatformSqlParameters.Create(
            ("TenantScopeKey", scope.TenantScopeKey), ("UserId", userId),
            ("ProviderProfileVersionId", profileVersionId), ("EndpointKindKey", kind));

    private static Result<RecipientEndpointResponse> EndpointConflict() => Result<RecipientEndpointResponse>.Failure(new Error(
        NotificationsErrorCodes.RecipientEndpointConflict,
        "A recipient endpoint of this kind is already registered for the provider profile.",
        ErrorType.Conflict));

    /// <summary>创建不含端点原值的校验错误。</summary>
    /// <returns>稳定的收件端点校验错误。</returns>
    private static Error EndpointValidationFailed() => new(
        NotificationsErrorCodes.RecipientEndpointValidationFailed,
        "The recipient endpoint value or kind is invalid.",
        ErrorType.Validation);

    /// <summary>创建不区分不存在与越权的端点未找到错误。</summary>
    /// <returns>稳定的收件端点未找到错误。</returns>
    private static Error EndpointNotFound() => new(
        NotificationsErrorCodes.RecipientEndpointNotFound,
        "The recipient endpoint was not found in the current scope.",
        ErrorType.NotFound);

    /// <summary>把持久化投影转换为不含受保护原值的 HTTP 响应。</summary>
    /// <param name="record">不包含 ProtectedValue 的端点投影。</param>
    /// <returns>只含掩码和验证状态的响应。</returns>
    private static RecipientEndpointResponse Map(NotificationRecipientEndpointRecord record) =>
        new(
            record.Id,
            record.UserId,
            record.ProviderProfileVersionId,
            record.EndpointKindKey,
            record.MaskedValue,
            record.VerificationStatusKey,
            record.CreatedAtUtc);
}
