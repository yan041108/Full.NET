using Microsoft.Extensions.Options;
using System.Text.Json;
using Full.NET.Abstractions.Ids;
using Full.NET.Abstractions.Time;
using Full.NET.Data.Abstractions;
using Full.NET.Modules.Webhooks.Contracts;
using Full.NET.Modules.Webhooks.Serialization;
using Full.NET.Modules.Webhooks.Features.DeliverWebhooks.Persistence;
using Full.NET.Modules.Webhooks.Features.ManageWebhookSubscriptions;

/// <summary>Webhooks 模块应用服务；编排事务、权限与持久化。</summary>
namespace Full.NET.Modules.Webhooks.Features.DeliverWebhooks;

internal sealed class WebhookEventEnqueueService(
    IQueryExecutor queryExecutor,
    ICommandExecutor commandExecutor,
    IClock clock,
    IIdGenerator idGenerator, IOptions<DatabaseOptions>? databaseOptions = null)
{
    public Task EnqueueAsync(
        Guid tenantId,
        string eventType,
        Guid eventId,
        WebhookEventEnvelope payload,
        CancellationToken cancellationToken = default) =>
        EnqueueCoreAsync(tenantId, eventType, eventId,
            () => JsonSerializer.Serialize(payload, WebhookPayloadJsonSerializerContext.Default.WebhookEventEnvelope), cancellationToken);

    internal Task EnqueueActivityAsync(WebhookActivityEnvelope payload, CancellationToken token) =>
        EnqueueCoreAsync(payload.TenantId, payload.EventType, payload.EventId,
            () => JsonSerializer.Serialize(payload, WebhookPayloadJsonSerializerContext.Default.WebhookActivityEnvelope), token);

    private async Task EnqueueCoreAsync(Guid tenantId, string eventType, Guid eventId, Func<string> serialize,
        CancellationToken cancellationToken)
    {
        var provider = databaseOptions?.Value.Provider ?? DatabaseProvider.SqlServer;
        var subscriptions = await queryExecutor.QueryAsync<Guid>(
                SqlStatementSelector.SelectReference(provider, WebhookDeliverySql.ListTargetIdsSqlServer,
                    WebhookDeliverySql.ListTargetIdsMySql, WebhookDeliverySql.ListTargetIdsMySql),
                WebhookSqlParameters.Create(
                    ("TenantId", tenantId),
                    ("EventType", eventType)),
                cancellationToken)
            .ConfigureAwait(false);
        if (subscriptions.Count == 0)
        {
            return;
        }

        if (subscriptions.Count > 500)
            throw new InvalidOperationException("Webhook fanout exceeds the 500-target budget; subscription configuration must be corrected.");

        var payloadBody = serialize();
        var payloadDigest = Delivery.WebhookSignatureHelper.ComputePayloadDigest(payloadBody);
        var now = clock.UtcNow;
        var rows = subscriptions.Select(subscriptionId => new WebhookDeliveryInsertRow(idGenerator.NewId(), subscriptionId)).ToArray();
        var parameters = WebhookSqlParameters.Create(("EventId", eventId), ("PayloadBody", payloadBody),
            ("PayloadDigest", payloadDigest), ("Status", WebhookDeliveryStatuses.Pending), ("NowUtc", now));
        if (provider is DatabaseProvider.TiDb or DatabaseProvider.OceanBase)
        {
            var statement = WebhookDeliveryBatchInsertSql.BuildDistributed(rows, parameters);
            await commandExecutor.ExecuteAsync(statement, parameters, cancellationToken).ConfigureAwait(false);
            return;
        }

        parameters["Rows"] = JsonSerializer.Serialize(rows, WebhooksJsonSerializerContext.Default.WebhookDeliveryInsertRowArray);
        await commandExecutor.ExecuteAsync(SqlStatementSelector.SelectReference(provider,
            WebhookDeliverySql.InsertDeliveryBatchSqlServer, WebhookDeliverySql.InsertDeliveryBatchMySql),
            parameters, cancellationToken).ConfigureAwait(false);
    }
}
/// <summary>应用生成的投递标识和订阅标识；事件正文在批量参数中只传一次。</summary>
internal sealed record WebhookDeliveryInsertRow(Guid Id, Guid SubscriptionId);
