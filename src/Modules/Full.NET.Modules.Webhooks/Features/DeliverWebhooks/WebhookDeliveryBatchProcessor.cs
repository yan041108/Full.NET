// Webhook 投递批处理器；领取出站记录、重试与毒消息隔离。
using System.Net;
using System.Net.Http.Headers;
using Full.NET.Abstractions.Messaging;
using Full.NET.Abstractions.Ids;
using Full.NET.Abstractions.Results;
using Full.NET.Abstractions.Tenancy;
using Full.NET.Abstractions.Time;
using Full.NET.Data.Abstractions;
using Full.NET.Data.Dapper;
using Full.NET.Modules.Webhooks.Contracts;
using Full.NET.Modules.Webhooks.Delivery;
using Full.NET.Modules.Webhooks.Features.DeliverWebhooks.Persistence;
using Full.NET.Modules.Webhooks.Features.ManageWebhookSubscriptions;
using Full.NET.Modules.Webhooks.Features.ManageWebhookDeliveries.Persistence;
using Full.NET.Modules.Webhooks.Security;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace Full.NET.Modules.Webhooks.Features.DeliverWebhooks;

/// <summary>Webhook 投递批处理器；领取出站记录、重试与毒消息隔离。</summary>
internal sealed class WebhookDeliveryBatchProcessor(
    IQueryExecutor queryExecutor,
    ICommandExecutor commandExecutor,
    ICommandTransaction transaction,
    IHttpClientFactory httpClientFactory,
    WebhookSigningSecretProtector signingSecretProtector,
    IClock clock,
    IOptions<DatabaseOptions> databaseOptions,
    IOptions<WebhookDeliveryWorkerOptions> workerOptions,
    ILogger<WebhookDeliveryBatchProcessor> logger,
    IIdGenerator idGenerator,
    ITenantActivityReadPort tenantActivity,
    IDatabaseAdmissionPriorityScope admissionPriority)
{
    internal const string TenantInactive = "webhooks.delivery.tenant_inactive";
    internal const string TenantClosed = "webhooks.delivery.tenant_closed";
    internal const string TenantStateUnavailable = "webhooks.delivery.tenant_state_unavailable";
    internal const string SubscriptionInactive = "webhooks.delivery.subscription_inactive";

    internal static bool IsAdmissionCode(string? code) =>
        code is TenantInactive or TenantClosed or TenantStateUnavailable or SubscriptionInactive;

    private readonly WebhookDeliveryWorkerOptions _options = workerOptions.Value;

    public async Task<int> ProcessPendingAsync(CancellationToken cancellationToken, DistributedQueueScanState? scan = null)
    {
        var processed = 0;
        // 只有实际执行槽空闲才领取下一条，慢目标不会消耗尚未开始记录的租约。
        for (var index = 0; index < Math.Clamp(_options.BatchSize, 1, 50); index++)
        {
            cancellationToken.ThrowIfCancellationRequested();
            var items = await ClaimAsync(cancellationToken, scan).ConfigureAwait(false);
            if (items.Count == 0) break;
            await DeliverOneAsync(items[0], cancellationToken).ConfigureAwait(false);
            processed++;
        }
        return processed;
    }

    internal async Task<IReadOnlyList<WebhookDeliveryWorkItem>> ClaimAsync(
        CancellationToken cancellationToken, DistributedQueueScanState? scan = null)
    {
        var now = clock.UtcNow;
        var parameters = WebhookSqlParameters.Create(
            ("BatchSize", 1), ("Now", now),
            ("ExpiredBefore", now.AddSeconds(-LeaseSeconds)), ("PendingStatus", WebhookDeliveryStatuses.Pending));
        var provider = databaseOptions.Value.Provider;
        var distributed = provider is DatabaseProvider.TiDb or DatabaseProvider.OceanBase;
        var (items, next) = await transaction.ExecuteAsync<(IReadOnlyList<WebhookDeliveryWorkItem>, DistributedQueuePosition?)>(async token =>
        {
            (IReadOnlyList<WebhookDeliveryWorkItem> rows, DistributedQueuePosition? resume) = distributed
                ? await SelectDistributedAsync(provider, scan?.Position, parameters, token).ConfigureAwait(false)
                : (await queryExecutor.QueryAsync<WebhookDeliveryWorkItem>(SqlStatementSelector.SelectReference(provider,
                    WebhookDeliverySql.ClaimPendingSqlServer, WebhookDeliverySql.ClaimPendingMySql), parameters, token).ConfigureAwait(false), null);
            var claimed = new List<WebhookDeliveryWorkItem>();
            foreach (var row in rows)
            {
                var affected = await commandExecutor.ExecuteAsync(WebhookDeliverySql.Claim,
                    WebhookSqlParameters.Create(("DeliveryId", row.Id), ("Version", row.Version),
                        ("Now", now), ("ExpiredBefore", now.AddSeconds(-LeaseSeconds)),
                        ("PendingStatus", WebhookDeliveryStatuses.Pending)), token).ConfigureAwait(false);
                if (affected == 1)
                {
                    var attemptId = idGenerator.NewId();
                    if (attemptId == Guid.Empty) throw new InvalidOperationException("The attempt identifier is invalid.");
                    var recorded = await commandExecutor.ExecuteAsync(WebhookDeliveryAttemptSql.Start,
                        WebhookSqlParameters.Create(("AttemptId", attemptId), ("TenantId", row.TenantId), ("SubscriptionId", row.SubscriptionId),
                            ("DeliveryId", row.Id), ("ClaimVersion", row.Version + 1), ("StartedAtUtc", now)), token).ConfigureAwait(false);
                    if (recorded != 1) throw new InvalidOperationException("The claim has no matching attempt start.");
                    claimed.Add(row with { Version = row.Version + 1, AttemptId = attemptId });
                }
                else if (distributed)
                    throw new InvalidOperationException("The locked Webhook delivery did not receive its claim.");
            }
            return (claimed, resume);
        }, cancellationToken).ConfigureAwait(false);
        if (scan is not null) scan.Position = next;
        return items;
    }

    private async Task<(IReadOnlyList<WebhookDeliveryWorkItem> Rows, DistributedQueuePosition? Next)> SelectDistributedAsync(
        DatabaseProvider provider, DistributedQueuePosition? position, Dictionary<string, object?> parameters, CancellationToken token)
    {
        const int limit = 16;
        parameters["Limit"] = limit;
        parameters["AfterId"] = position?.Id;
        parameters["AfterCreatedAtUtc"] = position?.CreatedAtUtc;
        var candidates = await queryExecutor.QueryAsync<DistributedQueuePosition>(
            WebhookDeliverySql.SelectPendingDistributed, parameters, token).ConfigureAwait(false);
        foreach (var candidate in candidates)
        {
            parameters["DeliveryId"] = candidate.Id;
            var locked = await DistributedQueueLocks.TryLockAsync(provider, queryExecutor,
                WebhookDeliverySql.LockPendingDistributed, parameters, token).ConfigureAwait(false);
            if (locked != candidate.Id) continue;
            var row = await queryExecutor.QuerySingleOrDefaultAsync<WebhookDeliveryWorkItem>(
                WebhookDeliverySql.ReadLockedDeliveryDistributed, parameters, token).ConfigureAwait(false);
            if (row is not null) return ([row], null);
        }
        // 首屏冲突或订阅已停用时，提交后继续向后扫描。末页回到队首补领已释放记录。
        return ([], candidates.Count == limit ? candidates[^1] : null);
    }

    private int LeaseSeconds => Math.Clamp(_options.LeaseSeconds, 60, 3600);

    private async Task DeliverOneAsync(
        WebhookDeliveryWorkItem item,
        CancellationToken cancellationToken)
    {
        var now = clock.UtcNow;
        var owned = await commandExecutor.ExecuteAsync(WebhookDeliverySql.RenewLease,
            WebhookSqlParameters.Create(("DeliveryId", item.Id), ("Version", item.Version),
                ("Now", now), ("ExpiredBefore", now.AddSeconds(-LeaseSeconds))), cancellationToken).ConfigureAwait(false);
        if (owned != 1) return;
        using var attemptCancellation = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        attemptCancellation.CancelAfter(TimeSpan.FromSeconds(Math.Clamp(_options.TimeoutSeconds, 1, LeaseSeconds - 5)));
        AttemptOutcome outcome;
        var requestStarted = false;
        try
        {
            outcome = await SendAsync(item, () => requestStarted = true, attemptCancellation.Token).ConfigureAwait(false);
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested) { throw; }
        catch (OperationCanceledException)
        {
            outcome = new("Webhook delivery timed out.", "webhooks.delivery.timeout", null);
        }
        catch (ServiceCapacityExceededException) when (!requestStarted)
        {
            // 签名配置或租户准入尚未读完，原租约等待接管。这里只通知宿主退避。
            throw;
        }
        catch (Exception exception)
        {
            logger.LogWarning(
                exception,
                "Webhook delivery {DeliveryId} to {TargetUrl} failed.",
                item.Id,
                item.TargetUrl);
            outcome = new(exception.Message, "webhooks.delivery.transport_error", null);
        }

        // 落账异常必须向上传播并保留未确认尝试，不能被外发异常分支误记为接收端失败。
        // 只在已开始外发后的结果事务使用关键许可，领取、校验与网络调用不占用预留连接。
        using var priority = requestStarted ? admissionPriority.EnterCritical() : null;
        if (IsAdmissionCode(outcome.ErrorCode))
            await MarkNotSentAsync(item, outcome.ErrorCode!, cancellationToken).ConfigureAwait(false);
        else if (outcome.Error is null)
            await MarkDeliveredAsync(item, outcome.HttpStatus!.Value, cancellationToken).ConfigureAwait(false);
        else
            await MarkFailureAsync(item, outcome.Error, outcome.ErrorCode!, outcome.HttpStatus, cancellationToken).ConfigureAwait(false);
    }

    private async Task<AttemptOutcome> SendAsync(WebhookDeliveryWorkItem item, Action markRequestStarted, CancellationToken token)
    {
        if (!Uri.TryCreate(item.TargetUrl, UriKind.Absolute, out var targetUri))
            return new("Target URL is invalid.", "webhooks.delivery.target_invalid", null);
        var (allowed, reason) = await WebhookDeliverySsrfGuard.ValidateAsync(targetUri, token).ConfigureAwait(false);
        if (!allowed) return new(reason ?? "Target URL is blocked.", "webhooks.delivery.target_blocked", null);
        // 每次外发只增加一次有界单行读取；不可沿用整批领取时缓存的旧身份/秘密。
        var profile = await queryExecutor.QuerySingleOrDefaultAsync<WebhookSigningProfileRecord>(WebhookDeliverySql.FindSigningProfile,
            WebhookSqlParameters.Create(("SubscriptionId", item.SubscriptionId), ("TenantId", item.TenantId)), token).ConfigureAwait(false);
        // 企业活动状态来自 Tenancy，不能由订阅开关或领取时快照推断。
        try
        {
            var activity = await tenantActivity.ReadActivityAsync(item.TenantId, token).ConfigureAwait(false);
            if (activity != TenantActivityState.Active)
                return new(null, activity == TenantActivityState.Closed ? TenantClosed : TenantInactive, null);
        }
        catch (Exception exception) when (exception is not ServiceCapacityExceededException)
        {
            return new(null, TenantStateUnavailable, null);
        }

        if (profile is null)
            return new(null, SubscriptionInactive, null);

        token.ThrowIfCancellationRequested();
        var secret = signingSecretProtector.Unprotect(profile.SigningSecretHash);
        var stamp = new WebhookSignatureStamp(profile.SigningKeyId, item.EventId, item.Id, item.EventType, clock.UtcNow.ToUnixTimeSeconds());
        var signature = WebhookSignatureHelper.ComputeSignature(secret, item.PayloadBody, stamp);
        using var client = httpClientFactory.CreateClient(WebhookHttpClientNames.Delivery);
        using var request = new HttpRequestMessage(HttpMethod.Post, item.TargetUrl)
        {
            Content = new StringContent(item.PayloadBody, System.Text.Encoding.UTF8, "application/json"),
        };
        request.Headers.Add("X-FullNet-Signature", signature);
        request.Headers.Add("X-FullNet-Signature-Version", WebhookSignatureHelper.Version);
        request.Headers.Add("X-FullNet-Key-Id", stamp.KeyId.ToString("D"));
        request.Headers.Add("X-FullNet-Timestamp", stamp.Timestamp.ToString(System.Globalization.CultureInfo.InvariantCulture));
        request.Headers.Add("X-FullNet-Event-Id", item.EventId.ToString("D"));
        request.Headers.Add("X-FullNet-Delivery-Id", item.Id.ToString("D"));
        request.Headers.Add("X-FullNet-Event-Type", item.EventType);
        request.Headers.Accept.Add(new MediaTypeWithQualityHeaderValue("application/json"));
        markRequestStarted();
        using var response = await client.SendAsync(request, HttpCompletionOption.ResponseHeadersRead, token).ConfigureAwait(false);
        return response.IsSuccessStatusCode ? new(null, null, (int)response.StatusCode)
            : new($"HTTP {(int)response.StatusCode}", "webhooks.delivery.http_error", (int)response.StatusCode);
    }

    private sealed record AttemptOutcome(string? Error, string? ErrorCode, int? HttpStatus);

    private Task MarkDeliveredAsync(WebhookDeliveryWorkItem item, int httpStatus, CancellationToken token) =>
        RecordOutcomeAsync(item, WebhookDeliverySql.MarkDelivered, WebhookSqlParameters.Create(
            ("DeliveryId", item.Id), ("Status", WebhookDeliveryStatuses.Delivered), ("UpdatedAtUtc", clock.UtcNow), ("Version", item.Version)),
            "delivered", httpStatus, null, token);

    private Task MarkNotSentAsync(WebhookDeliveryWorkItem item, string code, CancellationToken token)
    {
        var now = clock.UtcNow;
        var closed = code == TenantClosed;
        return RecordOutcomeAsync(item, WebhookDeliverySql.Defer, WebhookSqlParameters.Create(
            ("DeliveryId", item.Id), ("Status", closed ? WebhookDeliveryStatuses.Failed : WebhookDeliveryStatuses.Pending), ("UpdatedAtUtc", now),
            ("NextAttemptAtUtc", closed ? null : now.AddSeconds(code == TenantStateUnavailable ? 30 : 300)),
            ("Version", item.Version), ("ErrorCode", code)), "failed", null, code, token);
    }

    private async Task MarkFailureAsync(
        WebhookDeliveryWorkItem item,
        string error,
        string errorCode,
        int? httpStatus,
        CancellationToken cancellationToken)
    {
        // 退避从本次失败结束时计算，不能沿用外发前的时间令慢响应立即重试。
        var now = clock.UtcNow;
        var nextAttempt = item.AttemptCount + 1;
        var isTerminal = nextAttempt >= Math.Clamp(_options.MaxAttempts, 1, 20);
        var delaySeconds = Math.Min(3600, Math.Pow(2, Math.Min(nextAttempt, 10)));
        await RecordOutcomeAsync(item,
                WebhookDeliverySql.MarkFailed,
                WebhookSqlParameters.Create(
                    ("DeliveryId", item.Id),
                    ("Status", isTerminal ? WebhookDeliveryStatuses.Failed : WebhookDeliveryStatuses.Pending),
                    ("NextAttemptAtUtc", isTerminal ? null : now.AddSeconds(delaySeconds)),
                    ("LastError", Truncate(error, 512)),
                    ("UpdatedAtUtc", now),
                    ("Version", item.Version)),
                "failed", httpStatus, errorCode, cancellationToken)
            .ConfigureAwait(false);
    }

    // 先按原租约版本推进主记录，再首次完成本次尝试。旧租约仍可记录真实应答，但不能覆盖新投递状态。
    private Task<int> RecordOutcomeAsync(WebhookDeliveryWorkItem item, SqlStatement statement, IReadOnlyDictionary<string, object?> parameters,
        string outcome, int? httpStatus, string? errorCode, CancellationToken token) => transaction.ExecuteAsync(async cancellation =>
    {
        var applied = await commandExecutor.ExecuteAsync(statement, parameters, cancellation).ConfigureAwait(false);
        var recorded = await commandExecutor.ExecuteAsync(WebhookDeliveryAttemptSql.Complete, WebhookSqlParameters.Create(
            ("AttemptId", item.AttemptId), ("TenantId", item.TenantId), ("SubscriptionId", item.SubscriptionId), ("DeliveryId", item.Id),
            ("ClaimVersion", item.Version), ("CompletedAtUtc", clock.UtcNow), ("OutcomeKey", outcome), ("HttpStatus", httpStatus),
            ("ErrorCode", errorCode), ("AppliedToDelivery", applied == 1)), cancellation).ConfigureAwait(false);
        if (applied == 1 && recorded != 1) throw new InvalidOperationException("The delivery outcome has no matching open attempt.");
        return applied;
    }, token);

    private static string Truncate(string value, int maxLength) =>
        value.Length <= maxLength ? value : value[..maxLength];
}

internal static class WebhookHttpClientNames
{
    public const string Delivery = "FullNet.Webhooks.Delivery";
}
