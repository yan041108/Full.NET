using Full.NET.Abstractions.Ids;
using Full.NET.Abstractions.Messaging;
using Full.NET.Abstractions.Results;
using Full.NET.Abstractions.Tenancy;
using Full.NET.Abstractions.Time;
using Full.NET.Data.Abstractions;
using Full.NET.Modules.Notifications.Contracts;
using Full.NET.Modules.Notifications.Domain;
using Full.NET.Modules.Notifications.Features;
using Full.NET.Modules.Notifications.Features.ManageRecipientEndpoints;
using Full.NET.Modules.Notifications.Persistence;
using Full.NET.Modules.Notifications.Providers.Smtp;
using Full.NET.Modules.Notifications.Providers.WeChatMiniProgram;
using Microsoft.Extensions.Options;

namespace Full.NET.Modules.Notifications.Features.ManageWeChatMiniProgramBindings;

/// <summary>微信小程序 OpenId 绑定与订阅授权服务；订阅投递仍受 Profile 与端点闭包约束。</summary>
internal sealed class WeChatMiniProgramBindingService(
    IQueryExecutor queryExecutor,
    ICommandExecutor commandExecutor,
    ICommandTransaction transaction,
    ICurrentTenant currentTenant,
    IClock clock,
    IIdGenerator idGenerator,
    INotificationSecretResolver secretResolver,
    IWeChatMiniProgramTransport transport,
    NotificationRecipientEndpointProtector protector,
    RecipientEndpointStore recipientEndpointStore,
    IOptions<DatabaseOptions> databaseOptions)
{
    public async Task<Result<PagedResult<WeChatMiniProgramBindingResponse>>> ListAsync(
        int page,
        int pageSize,
        CancellationToken cancellationToken)
    {
        var scope = NotificationInboxScope.Resolve(currentTenant);
        page = Math.Max(page, 1);
        pageSize = Math.Clamp(pageSize, 1, 100);
        var offset = (long)(page - 1) * pageSize;
        var total = await queryExecutor.QuerySingleOrDefaultAsync<long>(
                WeChatMiniProgramBindingSql.CountForScope,
                NotificationPlatformSqlParameters.Create(("TenantScopeKey", scope.TenantScopeKey)),
                cancellationToken)
            .ConfigureAwait(false);
        var statement = SqlStatementSelector.SelectReference(databaseOptions.Value.Provider,
            WeChatMiniProgramBindingSql.ListForScopeSqlServer, WeChatMiniProgramBindingSql.ListForScopeMySql,
            distributedReference: WeChatMiniProgramBindingSql.ListForScopeMySql);
        var rows = await queryExecutor.QueryAsync<WeChatMiniProgramBindingRecord>(
                statement,
                NotificationPlatformSqlParameters.Create(
                    ("TenantScopeKey", scope.TenantScopeKey),
                    ("Offset", offset),
                    ("PageSize", pageSize)),
                cancellationToken)
            .ConfigureAwait(false);
        var items = await MapManyAsync(rows, cancellationToken).ConfigureAwait(false);
        return Result<PagedResult<WeChatMiniProgramBindingResponse>>.Success(
            new PagedResult<WeChatMiniProgramBindingResponse>(items, page, pageSize, total));
    }

    public async Task<Result<IReadOnlyList<WeChatMiniProgramBindingResponse>>> ListMineAsync(
        Guid userId,
        CancellationToken cancellationToken)
    {
        var scope = NotificationInboxScope.Resolve(currentTenant);
        var rows = await queryExecutor.QueryAsync<WeChatMiniProgramBindingRecord>(
                WeChatMiniProgramBindingSql.ListMineForScope,
                NotificationPlatformSqlParameters.Create(
                    ("TenantScopeKey", scope.TenantScopeKey),
                    ("UserId", userId),
                    ("Revoked", WeChatMiniProgramBindingStatusKeys.Revoked)),
                cancellationToken)
            .ConfigureAwait(false);
        var items = await MapManyAsync(rows, cancellationToken).ConfigureAwait(false);
        return Result<IReadOnlyList<WeChatMiniProgramBindingResponse>>.Success(items);
    }

    public async Task<Result<WeChatMiniProgramBindingResponse>> ExchangeCodeAsync(
        Guid userId,
        ExchangeWeChatMiniProgramBindingRequest request,
        CancellationToken cancellationToken)
    {
        try
        {
            return await ExchangeCoreAsync(userId, request, cancellationToken).ConfigureAwait(false);
        }
        catch (DataCommandException error) when (error.Kind == DataCommandFailureKind.UniqueConstraint)
        {
            // 绑定和端点已一起回滚，不向调用者暴露目标 OpenId 的占用者。
            return Result<WeChatMiniProgramBindingResponse>.Failure(ValidationFailed());
        }
    }

    public Task<Result<WeChatMiniProgramBindingResponse>> RecordSubscriptionAsync(
        Guid userId,
        string appId,
        RecordWeChatMiniProgramSubscriptionRequest request,
        CancellationToken cancellationToken) =>
        transaction.ExecuteResultAsync(
            async token =>
            {
                var scope = NotificationInboxScope.Resolve(currentTenant);
                var normalizedAppId = appId?.Trim() ?? string.Empty;
                var templateId = request.TemplateId?.Trim() ?? string.Empty;
                var statusKey = request.StatusKey?.Trim() ?? string.Empty;
                if (request.AuthorizationId == Guid.Empty
                    || normalizedAppId.Length is < 1 or > 32
                    || templateId.Length is < 1 or > 128
                    || templateId.Any(ch => ch > 127 || char.IsControl(ch))
                    || statusKey is not (
                        WeChatMiniProgramSubscriptionStatusKeys.Accepted
                        or WeChatMiniProgramSubscriptionStatusKeys.Rejected))
                {
                    return Result<WeChatMiniProgramBindingResponse>.Failure(ValidationFailed());
                }

                // 同一用户/应用的同意上报与发送预留串行，避免并发重复上报产生多份额度。
                await queryExecutor.QuerySingleOrDefaultAsync<Guid>(
                    NotificationSubscriptionGrantSql.SelectBindingLock(databaseOptions.Value.Provider),
                    NotificationPlatformSqlParameters.Create(
                        ("TenantScopeKey", scope.TenantScopeKey), ("UserId", userId), ("AppId", normalizedAppId)), token)
                    .ConfigureAwait(false);
                var binding = await queryExecutor.QuerySingleOrDefaultAsync<WeChatMiniProgramBindingRecord>(
                        WeChatMiniProgramBindingSql.FindByUserApp,
                        NotificationPlatformSqlParameters.Create(
                            ("TenantScopeKey", scope.TenantScopeKey),
                            ("UserId", userId),
                            ("AppId", normalizedAppId)),
                        token)
                    .ConfigureAwait(false);
                if (binding is null
                    || binding.VerificationStatusKey != WeChatMiniProgramBindingStatusKeys.Verified)
                {
                    return Result<WeChatMiniProgramBindingResponse>.Failure(NotFound());
                }

                var reportParameters = NotificationPlatformSqlParameters.Create(("BindingId", binding.Id),
                    ("TemplateId", templateId), ("AuthorizationId", request.AuthorizationId));
                var existingReport = await queryExecutor.QuerySingleOrDefaultAsync<string>(
                    NotificationSubscriptionGrantSql.FindReport, reportParameters, token).ConfigureAwait(false);
                if (existingReport is not null)
                {
                    // 网络重放只能返回当前事实，不能让旧接受覆盖后来的撤回；同键不同负载失败关闭。
                    return existingReport == statusKey ? await MapSingleAsync(binding, token).ConfigureAwait(false)
                        : Result<WeChatMiniProgramBindingResponse>.Failure(ValidationFailed());
                }
                var now = clock.UtcNow;
                reportParameters["Id"] = idGenerator.NewId();
                reportParameters["Now"] = now;
                reportParameters["ReportedStatusKey"] = statusKey;
                reportParameters["StateKey"] = statusKey == WeChatMiniProgramSubscriptionStatusKeys.Accepted ? "available" : "rejected";
                if (await commandExecutor.ExecuteAsync(NotificationSubscriptionGrantSql.Insert, reportParameters, token).ConfigureAwait(false) == 0)
                    return Result<WeChatMiniProgramBindingResponse>.Failure(ValidationFailed());

                var upsertStatement = SqlStatementSelector.SelectReference(databaseOptions.Value.Provider,
                    WeChatMiniProgramBindingSql.UpsertSubscription, WeChatMiniProgramBindingSql.UpsertSubscriptionMySql,
                    distributedReference: WeChatMiniProgramBindingSql.UpsertSubscriptionMySql);
                await commandExecutor.ExecuteAsync(
                        upsertStatement,
                        NotificationPlatformSqlParameters.Create(
                            ("BindingId", binding.Id),
                            ("TemplateId", templateId),
                            ("StatusKey", statusKey),
                            ("AuthorizedAtUtc", now)),
                        token)
                    .ConfigureAwait(false);
                if (statusKey == WeChatMiniProgramSubscriptionStatusKeys.Rejected)
                {
                    await commandExecutor.ExecuteAsync(NotificationSubscriptionGrantSql.RevokeAvailable,
                        NotificationPlatformSqlParameters.Create(("BindingId", binding.Id), ("TemplateId", templateId)), token)
                        .ConfigureAwait(false);
                }
                return await MapSingleAsync(binding, token).ConfigureAwait(false);
            },
            cancellationToken);

    private async Task<Result<WeChatMiniProgramBindingResponse>> ExchangeCoreAsync(
        Guid userId,
        ExchangeWeChatMiniProgramBindingRequest request,
        CancellationToken cancellationToken)
    {
        var jsCode = request.JsCode?.Trim() ?? string.Empty;
        if (jsCode.Length is < 8 or > 128)
        {
            return Result<WeChatMiniProgramBindingResponse>.Failure(ValidationFailed());
        }

        var profileResult = await ResolvePublishedProfileAsync(
                request.ProviderProfileVersionId,
                cancellationToken)
            .ConfigureAwait(false);
        if (!profileResult.IsSuccess || profileResult.Value is null)
        {
            return Result<WeChatMiniProgramBindingResponse>.Failure(profileResult.Error!);
        }

        var profile = profileResult.Value;
        if (!WeChatMiniProgramNotificationProviderAdapter.TryParseConfig(
                profile.NonSecretConfigJson,
                out var config)
            || config is null)
        {
            return Result<WeChatMiniProgramBindingResponse>.Failure(ValidationFailed());
        }

        var appSecret = await secretResolver.ResolveAsync(Providers.WeChatMiniProgram.WeChatMiniProgramNotificationProviderAdapter.ProviderTypeKeyValue, profile.SecretReference, cancellationToken)
            .ConfigureAwait(false);
        if (string.IsNullOrEmpty(appSecret))
        {
            return Result<WeChatMiniProgramBindingResponse>.Failure(ValidationFailed());
        }

        WeChatMiniProgramSession session;
        try
        {
            session = await transport
                .ExchangeJsCodeAsync(config.AppId, appSecret, jsCode, cancellationToken)
                .ConfigureAwait(false);
        }
        catch (WeChatMiniProgramTransportException)
        {
            return Result<WeChatMiniProgramBindingResponse>.Failure(ValidationFailed());
        }

        return await transaction.ExecuteResultAsync(
            async token =>
            {
                var scope = NotificationInboxScope.Resolve(currentTenant);
                var now = clock.UtcNow;
                var fingerprint = WeChatMiniProgramOpenIdFingerprint.Compute(session.OpenId);
                await queryExecutor.QuerySingleOrDefaultAsync<Guid>(
                    NotificationSubscriptionGrantSql.SelectBindingLock(databaseOptions.Value.Provider),
                    NotificationPlatformSqlParameters.Create(("TenantScopeKey", scope.TenantScopeKey),
                        ("UserId", userId), ("AppId", config.AppId)), token).ConfigureAwait(false);
                var existing = await queryExecutor.QuerySingleOrDefaultAsync<WeChatMiniProgramBindingRecord>(
                        WeChatMiniProgramBindingSql.FindByUserApp,
                        NotificationPlatformSqlParameters.Create(
                            ("TenantScopeKey", scope.TenantScopeKey),
                            ("UserId", userId),
                            ("AppId", config.AppId)),
                        token)
                    .ConfigureAwait(false);

                var saved = await SaveEndpointAsync(scope, userId, request.ProviderProfileVersionId, session.OpenId, token)
                    .ConfigureAwait(false);
                if (!saved.IsSuccess) return Result<WeChatMiniProgramBindingResponse>.Failure(saved.Error!);
                var recipientEndpointId = saved.Value;

                string? unionIdProtected = null;
                string? unionIdMask = null;
                if (!string.IsNullOrEmpty(session.UnionId))
                {
                    unionIdProtected = protector.Protect(session.UnionId);
                    unionIdMask = NotificationRecipientEndpointMasker.Mask(session.UnionId, "wechat_miniprogram");
                }

                if (existing is null)
                {
                    var id = idGenerator.NewId();
                    await commandExecutor.ExecuteAsync(
                            WeChatMiniProgramBindingSql.Insert,
                            NotificationPlatformSqlParameters.Create(
                                ("Id", id),
                                ("TenantScopeKey", scope.TenantScopeKey),
                                ("UserId", userId),
                                ("AppId", config.AppId),
                                ("ProviderProfileVersionId", request.ProviderProfileVersionId),
                                ("OpenIdProtected", protector.Protect(session.OpenId)),
                                ("OpenIdMask", NotificationRecipientEndpointMasker.Mask(session.OpenId, "wechat_miniprogram")),
                                ("OpenIdSha256Hex", fingerprint),
                                ("UnionIdProtected", unionIdProtected),
                                ("UnionIdMask", unionIdMask),
                                ("VerificationStatusKey", WeChatMiniProgramBindingStatusKeys.Verified),
                                ("RecipientEndpointId", recipientEndpointId),
                                ("CreatedAtUtc", now),
                                ("UpdatedAtUtc", now)),
                            token)
                        .ConfigureAwait(false);
                    var created = await queryExecutor.QuerySingleOrDefaultAsync<WeChatMiniProgramBindingRecord>(
                            WeChatMiniProgramBindingSql.FindById,
                            NotificationPlatformSqlParameters.Create(
                                ("Id", id),
                                ("TenantScopeKey", scope.TenantScopeKey)),
                            token)
                        .ConfigureAwait(false);
                    return created is null
                        ? Result<WeChatMiniProgramBindingResponse>.Failure(ValidationFailed())
                        : await MapSingleAsync(created, token).ConfigureAwait(false);
                }

                if (existing.OpenIdSha256Hex != fingerprint
                    || existing.VerificationStatusKey != WeChatMiniProgramBindingStatusKeys.Verified)
                    await InvalidateBindingAuthorizationAsync(commandExecutor, existing.Id, token).ConfigureAwait(false);

                await commandExecutor.ExecuteAsync(
                        WeChatMiniProgramBindingSql.Update,
                        NotificationPlatformSqlParameters.Create(
                            ("Id", existing.Id),
                            ("TenantScopeKey", scope.TenantScopeKey),
                            ("OpenIdProtected", protector.Protect(session.OpenId)),
                            ("OpenIdMask", NotificationRecipientEndpointMasker.Mask(session.OpenId, "wechat_miniprogram")),
                            ("OpenIdSha256Hex", fingerprint),
                            ("UnionIdProtected", unionIdProtected),
                            ("UnionIdMask", unionIdMask),
                            ("VerificationStatusKey", WeChatMiniProgramBindingStatusKeys.Verified),
                            ("ProviderProfileVersionId", request.ProviderProfileVersionId),
                            ("RecipientEndpointId", recipientEndpointId),
                            ("UpdatedAtUtc", now)),
                        token)
                    .ConfigureAwait(false);
                var updated = await queryExecutor.QuerySingleOrDefaultAsync<WeChatMiniProgramBindingRecord>(
                        WeChatMiniProgramBindingSql.FindById,
                        NotificationPlatformSqlParameters.Create(
                            ("Id", existing.Id),
                            ("TenantScopeKey", scope.TenantScopeKey)),
                        token)
                    .ConfigureAwait(false);
                return updated is null
                    ? Result<WeChatMiniProgramBindingResponse>.Failure(ValidationFailed())
                    : await MapSingleAsync(updated, token).ConfigureAwait(false);
            },
            cancellationToken).ConfigureAwait(false);
    }

    /// <summary>绑定身份变化不能继承旧 OpenId 的许可；调用者必须持有绑定行锁及本地事务。</summary>
    internal static async Task InvalidateBindingAuthorizationAsync(ICommandExecutor commands, Guid bindingId,
        CancellationToken cancellationToken)
    {
        var parameters = NotificationPlatformSqlParameters.Create(("BindingId", bindingId));
        await commands.ExecuteAsync(NotificationSubscriptionGrantSql.RevokeBinding, parameters, cancellationToken).ConfigureAwait(false);
        await commands.ExecuteAsync(NotificationSubscriptionGrantSql.ResetBindingSubscriptions, parameters, cancellationToken).ConfigureAwait(false);
    }

    // 换码在事务外完成，端点密文和绑定指纹必须在同一事务中变更，绑定失败时一起回滚。
    private async Task<Result<Guid>> SaveEndpointAsync(NotificationInboxScope scope, Guid userId,
        Guid profileVersionId, string openId, CancellationToken cancellationToken)
    {
        var existingEndpointId = await queryExecutor.QuerySingleOrDefaultAsync<Guid>(
                NotificationRecipientEndpointSql.FindIdByUserProfileKind,
                NotificationPlatformSqlParameters.Create(
                    ("TenantScopeKey", scope.TenantScopeKey),
                    ("UserId", userId),
                    ("ProviderProfileVersionId", profileVersionId),
                    ("EndpointKindKey", "wechat_miniprogram")),
                cancellationToken)
            .ConfigureAwait(false);
        if (existingEndpointId != Guid.Empty)
        {
            var now = clock.UtcNow;
            var affected = await commandExecutor.ExecuteAsync(
                    NotificationRecipientEndpointSql.RebindVerifiedValue,
                    NotificationPlatformSqlParameters.Create(
                        ("Id", existingEndpointId),
                        ("TenantScopeKey", scope.TenantScopeKey),
                        ("UserId", userId),
                        ("EndpointKindKey", "wechat_miniprogram"),
                        ("ProtectedValue", protector.Protect(openId)),
                        ("MaskedValue", NotificationRecipientEndpointMasker.Mask(openId, "wechat_miniprogram")),
                        ("UpdatedAtUtc", now)),
                    cancellationToken)
                .ConfigureAwait(false);
            if (affected == 0)
            {
                return Result<Guid>.Failure(ValidationFailed());
            }

            return Result<Guid>.Success(existingEndpointId);
        }
        else
        {
            var endpointResult = await recipientEndpointStore.UpsertAsync(
                    userId,
                    profileVersionId,
                    "wechat_miniprogram",
                    openId,
                    NotificationRecipientEndpointStatuses.Verified,
                    cancellationToken)
                .ConfigureAwait(false);
            if (!endpointResult.IsSuccess)
            {
                return Result<Guid>.Failure(endpointResult.Error!);
            }

            return Result<Guid>.Success(endpointResult.Value!.Id);
        }
    }

    private async Task<Result<NotificationProviderProfileVersionRecord>> ResolvePublishedProfileAsync(
        Guid providerProfileVersionId,
        CancellationToken cancellationToken)
    {
        var scope = NotificationInboxScope.Resolve(currentTenant);
        var providerTypeKey = await queryExecutor.QuerySingleOrDefaultAsync<string>(
                NotificationRecipientEndpointSql.FindPublishedProviderTypeForScope,
                NotificationPlatformSqlParameters.Create(
                    ("ProviderProfileVersionId", providerProfileVersionId),
                    ("TenantScopeKey", scope.TenantScopeKey)),
                cancellationToken)
            .ConfigureAwait(false);
        if (!string.Equals(
                providerTypeKey,
                WeChatMiniProgramNotificationProviderAdapter.ProviderTypeKeyValue,
                StringComparison.Ordinal))
        {
            return Result<NotificationProviderProfileVersionRecord>.Failure(new Error(
                NotificationsErrorCodes.ProviderProfileNotFound,
                "The provider profile was not found in the current scope.",
                ErrorType.NotFound));
        }

        var profile = await queryExecutor.QuerySingleOrDefaultAsync<NotificationProviderProfileVersionRecord>(
                NotificationPlatformSql.FindProfileVersionById,
                NotificationPlatformSqlParameters.Create(("Id", providerProfileVersionId)),
                cancellationToken)
            .ConfigureAwait(false);
        return profile is null
            ? Result<NotificationProviderProfileVersionRecord>.Failure(new Error(
                NotificationsErrorCodes.ProviderProfileNotFound,
                "The provider profile was not found.",
                ErrorType.NotFound))
            : Result<NotificationProviderProfileVersionRecord>.Success(profile);
    }

    private async Task<IReadOnlyList<WeChatMiniProgramBindingResponse>> MapManyAsync(
        IEnumerable<WeChatMiniProgramBindingRecord> rows,
        CancellationToken cancellationToken)
    {
        var list = new List<WeChatMiniProgramBindingResponse>();
        foreach (var row in rows)
        {
            var mapped = await MapSingleAsync(row, cancellationToken).ConfigureAwait(false);
            if (mapped.IsSuccess && mapped.Value is not null)
            {
                list.Add(mapped.Value);
            }
        }

        return list;
    }

    private async Task<Result<WeChatMiniProgramBindingResponse>> MapSingleAsync(
        WeChatMiniProgramBindingRecord row,
        CancellationToken cancellationToken)
    {
        var subscriptions = await queryExecutor.QueryAsync<WeChatMiniProgramSubscriptionRecord>(
                WeChatMiniProgramBindingSql.ListSubscriptionsByBinding,
                NotificationPlatformSqlParameters.Create(("BindingId", row.Id)),
                cancellationToken)
            .ConfigureAwait(false);
        return Result<WeChatMiniProgramBindingResponse>.Success(new WeChatMiniProgramBindingResponse(
            row.Id,
            row.UserId,
            row.AppId,
            row.ProviderProfileVersionId,
            row.OpenIdMask,
            row.VerificationStatusKey,
            row.RecipientEndpointId,
            subscriptions
                .Select(item => new WeChatMiniProgramSubscriptionResponse(
                    item.TemplateId,
                    item.StatusKey,
                    item.AuthorizedAtUtc))
                .ToArray(),
            row.CreatedAtUtc,
            row.UpdatedAtUtc));
    }

    private static Error ValidationFailed() =>
        new(
            NotificationsErrorCodes.WeChatMiniProgramBindingValidationFailed,
            "The WeChat mini program binding request was invalid.",
            ErrorType.Validation);

    private static Error NotFound() =>
        new(
            NotificationsErrorCodes.WeChatMiniProgramBindingNotFound,
            "The WeChat mini program binding was not found.",
            ErrorType.NotFound);
}
