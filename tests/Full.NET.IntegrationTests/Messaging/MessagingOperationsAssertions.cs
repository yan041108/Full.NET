using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Security.Cryptography;
using System.Text.Json;
using Confluent.Kafka;
using Dapper;
using Full.NET.Abstractions.Messaging;
using Full.NET.Abstractions.Results;
using Full.NET.Abstractions.Tenancy;
using Full.NET.Data.Abstractions;
using Full.NET.Data.MySql;
using Full.NET.IntegrationTests.Api;
using Full.NET.IntegrationTests.Messaging;
using Full.NET.Messaging.Abstractions;
using Full.NET.Messaging.Kafka;
using Full.NET.Modules.Identity.Contracts;
using Full.NET.Modules.Messaging.Contracts;
using Microsoft.Data.SqlClient;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Options;
using MySqlConnector;

namespace Full.NET.IntegrationTests.Messaging;

/// <summary>Host 消息运维纵向切片：权限、死信重放幂等与切换前置校验。</summary>
internal static class MessagingOperationsAssertions
{
    internal const string LegacyEventType = "fullnet.messaging.ops.legacy.event";
    internal const string LegacyTopicCode = "messaging.ops-legacy.v1";

    public static void ConfigureTestServices(IServiceCollection services)
    {
        services.AddSingleton(
            IntegrationEventTopicDefinition.Create(
                MessagingInboxTestSupport.TopicCode,
                MessagingOutboxTestSupport.TestEventType,
                MessagingOutboxTestSupport.TestSchemaVersion,
                EventDeliveryOwner.CdcKafka));
        services.AddSingleton(
            IntegrationEventTopicDefinition.Create(
                LegacyTopicCode,
                LegacyEventType,
                MessagingOutboxTestSupport.TestSchemaVersion,
                EventDeliveryOwner.LegacyPolling));
        services.TryAddEnumerable(
            ServiceDescriptor.Scoped<IIntegrationEventSubscription, OpsNoOpSubscription>());
        services.RemoveAll<IIntegrationEventSubscriptionCatalog>();
        services.RemoveAll<IntegrationEventSubscriptionCatalog>();
        services.AddScoped<IIntegrationEventSubscriptionCatalog>(provider =>
            new IntegrationEventSubscriptionCatalog(
                provider.GetServices<IntegrationEventTopicDefinition>(),
                provider.GetServices<IIntegrationEventSubscription>()));
        services.AddScoped(provider =>
            (IntegrationEventSubscriptionCatalog)provider
                .GetRequiredService<IIntegrationEventSubscriptionCatalog>());
    }

    public static async Task VerifyAsync(
        FullNetApiFactory factory,
        CancellationToken cancellationToken = default)
    {
        await factory.InitializeAsync(cancellationToken);
        using var client = factory.CreateClientForHost("localhost");

        await VerifyListRequiresReadPermissionAsync(factory, client, cancellationToken);
        await VerifyKafkaRangeReplayRequiresDedicatedPermissionAsync(
            factory,
            client,
            cancellationToken);
        await VerifyKafkaRangeReplayIsFailClosedByDefaultAsync(
            client,
            cancellationToken);
        await VerifyKafkaRangeReplayUsesRealBrokerAndInboxAsync(
            factory,
            cancellationToken);
        await VerifyReplayLifecycleAndAuditAsync(factory, client, cancellationToken);
        await VerifyCutoverPreconditionsAsync(factory, client, cancellationToken);
        await VerifyDeliveryControlEndpointsAsync(factory, client, cancellationToken);
        var exportPath = Environment.GetEnvironmentVariable("FULLNET_CLIENT_OPENAPI_EXPORT_PATH");
        if (!string.IsNullOrWhiteSpace(exportPath))
            await File.WriteAllTextAsync(exportPath, await client.GetStringAsync("/openapi/v1.json", cancellationToken), cancellationToken);
    }

    private static async Task VerifyKafkaRangeReplayRequiresDedicatedPermissionAsync(
        FullNetApiFactory factory,
        HttpClient client,
        CancellationToken cancellationToken)
    {
        using var request = CreateBearerJsonRequest(
            HttpMethod.Post,
            "/api/v1/messaging/kafka/replay",
            await factory.CreateHostAccessTokenAsync(
                [MessagingPermissions.DeadLettersReplay],
                cancellationToken),
            new KafkaRangeReplayRequest(
                Guid.CreateVersion7(),
                MessagingInboxTestSupport.TopicCode,
                FromTimestampUtc: null,
                ToTimestampUtc: null,
                FromOffset: 0,
                ToOffset: 0,
                Partitions: [0],
                MessagingInboxTestSupport.ConsumerName,
                MaxMessages: 1,
                Reason: "verify dedicated replay permission"));
        using var response = await client.SendAsync(request, cancellationToken);
        Assert.AreEqual(HttpStatusCode.Forbidden, response.StatusCode);
    }

    private static async Task VerifyKafkaRangeReplayIsFailClosedByDefaultAsync(
        HttpClient client,
        CancellationToken cancellationToken)
    {
        var adminToken = await LoginAsHostAdminAsync(client, cancellationToken);
        using var request = CreateBearerJsonRequest(
            HttpMethod.Post,
            "/api/v1/messaging/kafka/replay",
            adminToken,
            new KafkaRangeReplayRequest(
                Guid.CreateVersion7(),
                MessagingInboxTestSupport.TopicCode,
                FromTimestampUtc: null,
                ToTimestampUtc: null,
                FromOffset: 0,
                ToOffset: 0,
                Partitions: [0],
                MessagingInboxTestSupport.ConsumerName,
                MaxMessages: 1,
                Reason: "verify replay remains disabled by default"));
        using var response = await client.SendAsync(request, cancellationToken);
        Assert.AreEqual(HttpStatusCode.UnprocessableEntity, response.StatusCode);
        using var problem = JsonDocument.Parse(
            await response.Content.ReadAsStringAsync(cancellationToken));
        Assert.AreEqual(
            MessagingErrorCodes.KafkaReplayUnavailable,
            problem.RootElement.GetProperty("code").GetString());
    }

    private static async Task VerifyKafkaRangeReplayUsesRealBrokerAndInboxAsync(
        FullNetApiFactory factory,
        CancellationToken cancellationToken)
    {
        var kafka = await KafkaFixture.GetOrStartAsync().ConfigureAwait(false);
        await kafka.EnsureTopicsAsync(MessagingInboxTestSupport.TopicCode)
            .ConfigureAwait(false);
        await EnsureCdcKafkaOwnershipAsync(factory, cancellationToken);

        var eventId = Guid.CreateVersion7();
        DeliveryResult<string, byte[]> delivery;
        using (var producer = kafka.CreateProducer(
                   $"fullnet.kafka.replay.inbox.{factory.Provider.ToString().ToLowerInvariant()}"))
        {
            delivery = await producer.ProduceAsync(
                    MessagingInboxTestSupport.TopicCode,
                    KafkaTestMessages.Create(
                        MessagingInboxTestSupport.TopicCode,
                        $"replay-inbox-{eventId:N}",
                        [0x01],
                        MessagingOutboxTestSupport.TestEventType,
                        eventId),
                    cancellationToken)
                .ConfigureAwait(false);
            producer.Flush(TimeSpan.FromSeconds(10));
        }

        await using var replayScope = factory.Services.CreateAsyncScope();
        var service = new KafkaReplayService(
            replayScope.ServiceProvider.GetRequiredService<IIntegrationEventSubscriptionCatalog>(),
            new KafkaReplayConsumerFactory(Options.Create(kafka.CreateOptions($"fullnet.kafka.replay.inbox.{factory.Provider.ToString().ToLowerInvariant()}"))),
            new KafkaReplayMessageProcessor(
                factory.Services.GetRequiredService<IServiceScopeFactory>(),
                new KafkaEnvelopeReader()),
            Options.Create(kafka.CreateOptions(
                $"fullnet.kafka.replay.inbox.{factory.Provider.ToString().ToLowerInvariant()}")));
        var request = new KafkaReplayRequest(
            MessagingInboxTestSupport.TopicCode,
            null,
            null,
            delivery.Offset.Value,
            delivery.Offset.Value,
            [delivery.Partition.Value],
            MessagingInboxTestSupport.ConsumerName,
            1,
            "verify real Kafka replay through dispatcher and provider inbox");

        var first = await service.ReplayAsync(request, cancellationToken)
            .ConfigureAwait(false);
        var duplicate = await service.ReplayAsync(request, cancellationToken)
            .ConfigureAwait(false);

        Assert.AreEqual(1, first.ProcessedMessages);
        Assert.AreEqual(0, first.AlreadyProcessedMessages);
        Assert.AreEqual(0, duplicate.ProcessedMessages);
        Assert.AreEqual(1, duplicate.AlreadyProcessedMessages);
    }

    private static async Task VerifyListRequiresReadPermissionAsync(
        FullNetApiFactory factory,
        HttpClient client,
        CancellationToken cancellationToken)
    {
        using var request = new HttpRequestMessage(
            HttpMethod.Get,
            "/api/v1/messaging/dead-letters?page=1&pageSize=20");
        request.Headers.Authorization = new AuthenticationHeaderValue(
            "Bearer",
            await factory.CreateHostAccessTokenAsync(
                ["platform.dashboard.read"],
                cancellationToken));
        using var response = await client.SendAsync(request, cancellationToken);
        Assert.AreEqual(HttpStatusCode.Forbidden, response.StatusCode);
    }

    private static async Task VerifyReplayLifecycleAndAuditAsync(
        FullNetApiFactory factory,
        HttpClient client,
        CancellationToken cancellationToken)
    {
        var adminToken = await LoginAsHostAdminAsync(client, cancellationToken);
        var eventId = await SeedFailedDeadLetterAsync(factory, cancellationToken);

        using var listRequest = new HttpRequestMessage(
            HttpMethod.Get,
            "/api/v1/messaging/dead-letters?page=1&pageSize=20");
        listRequest.Headers.Authorization = new AuthenticationHeaderValue("Bearer", adminToken);
        using var listResponse = await client.SendAsync(listRequest, cancellationToken);
        Assert.AreEqual(HttpStatusCode.OK, listResponse.StatusCode);
        var page = await listResponse.Content.ReadFromJsonAsync<PagedResult<DeadLetterResponse>>(
            cancellationToken);
        Assert.IsNotNull(page);
        Assert.IsTrue(page.Items.Any(item => item.MessageId == eventId));

        var auditBefore = await CountDomainAuditRowsAsync(factory, cancellationToken);
        using var replayRequest = CreateBearerJsonRequest(
            HttpMethod.Post,
            "/api/v1/messaging/dead-letters/replay",
            adminToken,
            new ReplayDeadLetterRequest(MessagingInboxTestSupport.ConsumerName, eventId, "repair verified projection"));
        using var replayResponse = await client.SendAsync(replayRequest, cancellationToken);
        Assert.AreEqual(HttpStatusCode.OK, replayResponse.StatusCode);
        var replayed = await replayResponse.Content.ReadFromJsonAsync<DeadLetterReplayResponse>(
            cancellationToken);
        Assert.IsNotNull(replayed);
        Assert.AreEqual(DeadLetterReplayOutcomes.Processed, replayed.Outcome);
        Assert.IsGreaterThan(
            auditBefore,
            await CountDomainAuditRowsAsync(factory, cancellationToken));

        using var duplicateReplay = CreateBearerJsonRequest(
            HttpMethod.Post,
            "/api/v1/messaging/dead-letters/replay",
            adminToken,
            new ReplayDeadLetterRequest(MessagingInboxTestSupport.ConsumerName, eventId, "repair verified projection"));
        using var duplicateResponse = await client.SendAsync(duplicateReplay, cancellationToken);
        Assert.AreEqual(HttpStatusCode.OK, duplicateResponse.StatusCode);
        var duplicate = await duplicateResponse.Content.ReadFromJsonAsync<DeadLetterReplayResponse>(
            cancellationToken);
        Assert.IsNotNull(duplicate);
        Assert.AreEqual(DeadLetterReplayOutcomes.AlreadyProcessed, duplicate.Outcome);

        using var unknownRouteReplay = CreateBearerJsonRequest(
            HttpMethod.Post,
            "/api/v1/messaging/dead-letters/replay",
            adminToken,
            new ReplayDeadLetterRequest("fullnet.messaging.unknown.consumer", eventId, "verify missing route"));
        using var unknownRouteResponse = await client.SendAsync(unknownRouteReplay, cancellationToken);
        Assert.AreEqual(HttpStatusCode.NotFound, unknownRouteResponse.StatusCode);
    }

    private static async Task VerifyCutoverPreconditionsAsync(
        FullNetApiFactory factory,
        HttpClient client,
        CancellationToken cancellationToken)
    {
        var adminToken = await LoginAsHostAdminAsync(client, cancellationToken);

        using var statusRequest = new HttpRequestMessage(
            HttpMethod.Get,
            "/api/v1/messaging/delivery-status");
        statusRequest.Headers.Authorization = new AuthenticationHeaderValue("Bearer", adminToken);
        using var statusResponse = await client.SendAsync(statusRequest, cancellationToken);
        Assert.AreEqual(HttpStatusCode.OK, statusResponse.StatusCode);

        using var invalidTarget = CreateBearerJsonRequest(
            HttpMethod.Post,
            "/api/v1/messaging/delivery/cutover",
            adminToken,
            new ChangeDeliveryOwnerRequest(
                LegacyEventType,
                MessagingOutboxTestSupport.TestSchemaVersion,
                EventDeliveryOwner.ShadowCdc,
                "invalid-target"));
        using var invalidTargetResponse = await client.SendAsync(invalidTarget, cancellationToken);
        Assert.AreEqual(HttpStatusCode.UnprocessableEntity, invalidTargetResponse.StatusCode);

        await SeedLegacyPendingOutboxAsync(factory, cancellationToken);
        using var backlogBlocked = CreateBearerJsonRequest(
            HttpMethod.Post,
            "/api/v1/messaging/delivery/cutover",
            adminToken,
            new ChangeDeliveryOwnerRequest(
                LegacyEventType,
                MessagingOutboxTestSupport.TestSchemaVersion,
                EventDeliveryOwner.CdcKafka,
                "blocked-by-backlog"));
        using var backlogResponse = await client.SendAsync(backlogBlocked, cancellationToken);
        Assert.AreEqual(HttpStatusCode.UnprocessableEntity, backlogResponse.StatusCode);

        using var problem = JsonDocument.Parse(
            await backlogResponse.Content.ReadAsStringAsync(cancellationToken));
        Assert.AreEqual(
            MessagingErrorCodes.CutoverPreconditionFailed,
            problem.RootElement.GetProperty("code").GetString());
    }

    private static async Task VerifyDeliveryControlEndpointsAsync(
        FullNetApiFactory factory, HttpClient client, CancellationToken cancellationToken)
    {
        var generation = Guid.CreateVersion7();
        var readToken = await factory.CreateHostAccessTokenAsync([MessagingPermissions.EventsRead], cancellationToken);
        var rollbackToken = await factory.CreateHostAccessTokenAsync([MessagingPermissions.DeliveryRollback], cancellationToken);
        var cutoverToken = await factory.CreateHostAccessTokenAsync([MessagingPermissions.DeliveryCutover], cancellationToken);
        var operations = "/api/v1/messaging/delivery/rollback-operations";
        foreach (var route in new[] { operations + $"?eventType={LegacyEventType}&schemaVersion=1", operations + $"/{generation}" })
        {
            using var forbidden = new HttpRequestMessage(HttpMethod.Get, route);
            forbidden.Headers.Authorization = new("Bearer", rollbackToken);
            using var forbiddenResponse = await client.SendAsync(forbidden, cancellationToken);
            Assert.AreEqual(HttpStatusCode.Forbidden, forbiddenResponse.StatusCode);
            using var allowed = new HttpRequestMessage(HttpMethod.Get, route);
            allowed.Headers.Authorization = new("Bearer", readToken);
            using var response = await client.SendAsync(allowed, cancellationToken);
            Assert.AreEqual(HttpStatusCode.NotFound, response.StatusCode);
            using var problem = JsonDocument.Parse(await response.Content.ReadAsStringAsync(cancellationToken));
            Assert.AreEqual(MessagingErrorCodes.RollbackOperationNotFound, problem.RootElement.GetProperty("code").GetString());
        }
        using var forbiddenRecover = CreateBearerJsonRequest(HttpMethod.Post, operations + $"/{generation}/recover",
            readToken, new RecoverRollbackRequest("verify exact recovery permission"));
        using var forbiddenRecoverResponse = await client.SendAsync(forbiddenRecover, cancellationToken);
        Assert.AreEqual(HttpStatusCode.Forbidden, forbiddenRecoverResponse.StatusCode);
        using var invalidRecover = CreateBearerJsonRequest(HttpMethod.Post, operations + $"/{generation}/recover",
            rollbackToken, new RecoverRollbackRequest(" "));
        using var invalidRecoverResponse = await client.SendAsync(invalidRecover, cancellationToken);
        Assert.AreEqual(HttpStatusCode.BadRequest, invalidRecoverResponse.StatusCode);
        using var invalidReason = JsonDocument.Parse(await invalidRecoverResponse.Content.ReadAsStringAsync(cancellationToken));
        Assert.AreEqual("messaging.operations.reason_invalid", invalidReason.RootElement.GetProperty("code").GetString());
        using var missingRecover = CreateBearerJsonRequest(HttpMethod.Post, operations + $"/{generation}/recover",
            rollbackToken, new RecoverRollbackRequest("verify missing generation"));
        using var missingRecoverResponse = await client.SendAsync(missingRecover, cancellationToken);
        Assert.AreEqual(HttpStatusCode.NotFound, missingRecoverResponse.StatusCode);
        var evidenceRoute = "/api/v1/messaging/delivery/cutover-evidence";
        using var forbiddenEvidence = CreateBearerJsonRequest(HttpMethod.Post, evidenceRoute, rollbackToken,
            new VerifyCutoverRequest(LegacyEventType, 1, "verify exact evidence permission"));
        using var forbiddenEvidenceResponse = await client.SendAsync(forbiddenEvidence, cancellationToken);
        Assert.AreEqual(HttpStatusCode.Forbidden, forbiddenEvidenceResponse.StatusCode);
        using var unavailableEvidence = CreateBearerJsonRequest(HttpMethod.Post, evidenceRoute, cutoverToken,
            new VerifyCutoverRequest(LegacyEventType, 1, "verify unavailable target"));
        using var unavailableEvidenceResponse = await client.SendAsync(unavailableEvidence, cancellationToken);
        Assert.AreEqual(HttpStatusCode.UnprocessableEntity, unavailableEvidenceResponse.StatusCode);
    }

    private static async Task<Guid> SeedFailedDeadLetterAsync(
        FullNetApiFactory factory,
        CancellationToken cancellationToken)
    {
        var eventId = Guid.CreateVersion7();
        await using var scope = factory.Services.CreateAsyncScope();
        var tenantAccessor = scope.ServiceProvider.GetRequiredService<CurrentTenantAccessor>();
        tenantAccessor.SetHost();
        var serializer = scope.ServiceProvider.GetRequiredService<IIntegrationEventSerializer>();
        var writer = scope.ServiceProvider.GetRequiredService<IOutboxWriter>();
        var transaction = scope.ServiceProvider.GetRequiredService<ICommandTransaction>();
        var payload = new MessagingOutboxTestSupport.MessagingOutboxTestPayload("ops-replay");
        var payloadBytes = serializer.Serialize(payload);
        var metadata = MessagingOutboxTestSupport.CreateMetadata($"ops-{eventId:N}");
        await EnsureCdcKafkaOwnershipAsync(factory, cancellationToken);
        await transaction.ExecuteAsync(
            async token =>
            {
                await writer.AddAsync(
                    MessagingOutboxTestSupport.TestEventType,
                    MessagingOutboxTestSupport.TestSchemaVersion,
                    payload,
                    metadata,
                    token);
                return 0;
            },
            cancellationToken);

        var hash = SHA256.HashData(payloadBytes);
        if (factory.Provider == DatabaseProvider.SqlServer)
        {
            await using var connection = new SqlConnection(
                factory.Services.GetRequiredService<IOptions<DatabaseOptions>>().Value.ConnectionString);
            await connection.ExecuteAsync(
                """
                INSERT INTO dbo.fn_messaging_inbox_message
                    (ConsumerName, MessageId, MessageType, SchemaVersion, TenantId,
                     PayloadHash, Status, Attempts, ReceivedAtUtc, LastErrorCode, LastError)
                VALUES
                    (@ConsumerName, @MessageId, @MessageType, @SchemaVersion, NULL,
                     @PayloadHash, 'failed', 1, SYSDATETIMEOFFSET(), @LastErrorCode, @LastError)
                """,
                new
                {
                    ConsumerName = MessagingInboxTestSupport.ConsumerName,
                    MessageId = eventId,
                    MessageType = MessagingOutboxTestSupport.TestEventType,
                    SchemaVersion = MessagingOutboxTestSupport.TestSchemaVersion,
                    PayloadHash = hash,
                    LastErrorCode = "messaging.transient.test",
                    LastError = "Injected dead letter for ops replay.",
                });
        }
        else
        {
            await using var connection = new MySqlConnection(
                MySqlConnectionStringPolicy.Create(
                    factory.Services.GetRequiredService<IOptions<DatabaseOptions>>().Value.ConnectionString,
                    MySqlGuidStorageMode.Binary16,
                    allowUserVariables: false));
            await connection.ExecuteAsync(
                """
                INSERT INTO fn_messaging_inbox_message
                    (ConsumerName, MessageId, MessageType, SchemaVersion, TenantId,
                     PayloadHash, Status, Attempts, ReceivedAtUtc, LastErrorCode, LastError)
                VALUES
                    (@ConsumerName, @MessageId, @MessageType, @SchemaVersion, NULL,
                     @PayloadHash, 'failed', 1, UTC_TIMESTAMP(6), @LastErrorCode, @LastError)
                """,
                new
                {
                    ConsumerName = MessagingInboxTestSupport.ConsumerName,
                    MessageId = eventId,
                    MessageType = MessagingOutboxTestSupport.TestEventType,
                    SchemaVersion = MessagingOutboxTestSupport.TestSchemaVersion,
                    PayloadHash = hash,
                    LastErrorCode = "messaging.transient.test",
                    LastError = "Injected dead letter for ops replay.",
                });
        }

        if (factory.Provider == DatabaseProvider.SqlServer)
        {
            await using var connection = new SqlConnection(
                factory.Services.GetRequiredService<IOptions<DatabaseOptions>>().Value.ConnectionString);
            await connection.ExecuteAsync(
                "UPDATE dbo.fn_messaging_outbox_event SET Id = @EventId WHERE PartitionKey = @PartitionKey",
                new { EventId = eventId, PartitionKey = $"ops-{eventId:N}" });
        }
        else
        {
            await using var connection = new MySqlConnection(
                MySqlConnectionStringPolicy.Create(
                    factory.Services.GetRequiredService<IOptions<DatabaseOptions>>().Value.ConnectionString,
                    MySqlGuidStorageMode.Binary16,
                    allowUserVariables: false));
            await connection.ExecuteAsync(
                "UPDATE fn_messaging_outbox_event SET Id = @EventId WHERE PartitionKey = @PartitionKey",
                new { EventId = eventId, PartitionKey = $"ops-{eventId:N}" });
        }

        return eventId;
    }

    private static async Task EnsureCdcKafkaOwnershipAsync(
        FullNetApiFactory factory,
        CancellationToken cancellationToken)
    {
        var parameters = new
        {
            MessageType = MessagingOutboxTestSupport.TestEventType,
            SchemaVersion = MessagingOutboxTestSupport.TestSchemaVersion,
            TopicCode = MessagingInboxTestSupport.TopicCode,
            Reason = "messaging operations replay test",
        };

        if (factory.Provider == DatabaseProvider.SqlServer)
        {
            await using var connection = new SqlConnection(
                factory.Services.GetRequiredService<IOptions<DatabaseOptions>>().Value.ConnectionString);
            await connection.ExecuteAsync(
                """
                IF NOT EXISTS (
                    SELECT 1
                    FROM dbo.fn_messaging_stream_ownership
                    WHERE MessageType = @MessageType AND SchemaVersion = @SchemaVersion)
                BEGIN
                    INSERT INTO dbo.fn_messaging_stream_ownership
                        (MessageType, SchemaVersion, TopicCode, CurrentOwner, PreviousOwner,
                         CutoffEventId, CutoffOccurredAtUtc, Reason, CreatedAtUtc, UpdatedAtUtc)
                    VALUES
                        (@MessageType, @SchemaVersion, @TopicCode, 2, 0,
                         '00000000-0000-0000-0000-000000000000', SYSDATETIMEOFFSET(),
                         @Reason, SYSDATETIMEOFFSET(), SYSDATETIMEOFFSET());
                END
                """,
                parameters);
            return;
        }

        await using var mySqlConnection = new MySqlConnection(
            MySqlConnectionStringPolicy.Create(
                factory.Services.GetRequiredService<IOptions<DatabaseOptions>>().Value.ConnectionString,
                MySqlGuidStorageMode.Binary16,
                allowUserVariables: false));
        await mySqlConnection.ExecuteAsync(
            """
            INSERT IGNORE INTO fn_messaging_stream_ownership
                (MessageType, SchemaVersion, TopicCode, CurrentOwner, PreviousOwner,
                 CutoffEventId, CutoffOccurredAtUtc, Reason, CreatedAtUtc, UpdatedAtUtc)
            VALUES
                (@MessageType, @SchemaVersion, @TopicCode, 2, 0,
                 0x00000000000000000000000000000000, UTC_TIMESTAMP(6),
                 @Reason, UTC_TIMESTAMP(6), UTC_TIMESTAMP(6))
            """,
            parameters);
    }

    private static async Task SeedLegacyPendingOutboxAsync(
        FullNetApiFactory factory,
        CancellationToken cancellationToken)
    {
        var id = Guid.CreateVersion7();
        if (factory.Provider == DatabaseProvider.SqlServer)
        {
            await using var connection = new SqlConnection(
                factory.Services.GetRequiredService<IOptions<DatabaseOptions>>().Value.ConnectionString);
            await connection.ExecuteAsync(
                """
                INSERT INTO dbo.fn_messaging_stream_ownership
                    (MessageType, SchemaVersion, TopicCode, CurrentOwner, PreviousOwner,
                     CutoffEventId, CutoffOccurredAtUtc, Reason, CreatedAtUtc, UpdatedAtUtc)
                VALUES
                    (@MessageType, @SchemaVersion, @TopicCode, 0, 0,
                     '00000000-0000-0000-0000-000000000000', SYSDATETIMEOFFSET(),
                     N'API cutover test baseline',
                     SYSDATETIMEOFFSET(), SYSDATETIMEOFFSET());
                INSERT INTO dbo.fn_outbox_message
                    (Id, MessageType, SchemaVersion, ContentType, TenantId, TraceId, Payload,
                     OccurredAtUtc, ProcessedAtUtc, NextAttemptAtUtc, Attempts, LockId, LockedUntilUtc, Error)
                VALUES
                    (@Id, @MessageType, @SchemaVersion, 'application/x-memorypack', NULL, NULL, 0x01,
                     SYSDATETIMEOFFSET(), NULL, SYSDATETIMEOFFSET(), 0, NULL, NULL, NULL)
                """,
                new
                {
                    Id = id,
                    MessageType = LegacyEventType,
                    TopicCode = LegacyTopicCode,
                    SchemaVersion = MessagingOutboxTestSupport.TestSchemaVersion,
                });
        }
        else
        {
            await using var connection = new MySqlConnection(
                MySqlConnectionStringPolicy.Create(
                    factory.Services.GetRequiredService<IOptions<DatabaseOptions>>().Value.ConnectionString,
                    MySqlGuidStorageMode.Binary16,
                    allowUserVariables: false));
            await connection.ExecuteAsync(
                """
                INSERT INTO fn_messaging_stream_ownership
                    (MessageType, SchemaVersion, TopicCode, CurrentOwner, PreviousOwner,
                     CutoffEventId, CutoffOccurredAtUtc, Reason, CreatedAtUtc, UpdatedAtUtc)
                VALUES
                    (@MessageType, @SchemaVersion, @TopicCode, 0, 0,
                     0x00000000000000000000000000000000, UTC_TIMESTAMP(6),
                     'API cutover test baseline',
                     UTC_TIMESTAMP(6), UTC_TIMESTAMP(6));
                INSERT INTO fn_outbox_message
                    (Id, MessageType, SchemaVersion, ContentType, TenantId, TraceId, Payload,
                     OccurredAtUtc, ProcessedAtUtc, NextAttemptAtUtc, Attempts, LockId, LockedUntilUtc, Error)
                VALUES
                    (@Id, @MessageType, @SchemaVersion, 'application/x-memorypack', NULL, NULL, 0x01,
                     UTC_TIMESTAMP(6), NULL, UTC_TIMESTAMP(6), 0, NULL, NULL, NULL)
                """,
                new
                {
                    Id = id,
                    MessageType = LegacyEventType,
                    TopicCode = LegacyTopicCode,
                    SchemaVersion = MessagingOutboxTestSupport.TestSchemaVersion,
                });
        }

        cancellationToken.ThrowIfCancellationRequested();
    }

    private static async Task<long> CountDomainAuditRowsAsync(
        FullNetApiFactory factory,
        CancellationToken cancellationToken)
    {
        await using var scope = factory.Services.CreateAsyncScope();
        var executor = scope.ServiceProvider.GetRequiredService<IQueryExecutor>();
        return await executor.QuerySingleOrDefaultAsync<long>(
            Full.NET.Modules.Messaging.Persistence.MessagingOperationsSql.CountDomainAuditRows,
            cancellationToken: cancellationToken);
    }

    private static async Task<string> LoginAsHostAdminAsync(
        HttpClient client,
        CancellationToken cancellationToken)
    {
        using var loginRequest = new HttpRequestMessage(
            HttpMethod.Post,
            "/api/v1/auth/login")
        {
            Content = JsonContent.Create(
                new LoginRequest("admin", FullNetApiFactory.TestPassword)),
        };
        loginRequest.Headers.Add("Origin", "http://localhost");
        using var loginResponse = await client.SendAsync(loginRequest, cancellationToken);
        Assert.AreEqual(HttpStatusCode.OK, loginResponse.StatusCode);
        var token = await loginResponse.Content.ReadFromJsonAsync<TokenResponse>(
            cancellationToken);
        Assert.IsNotNull(token);
        return token.AccessToken;
    }

    private static HttpRequestMessage CreateBearerJsonRequest<TRequest>(
        HttpMethod method,
        string path,
        string accessToken,
        TRequest body)
    {
        var request = new HttpRequestMessage(method, path)
        {
            Content = JsonContent.Create(body),
        };
        request.Headers.Authorization = new AuthenticationHeaderValue(
            "Bearer",
            accessToken);
        return request;
    }

    private sealed class OpsNoOpSubscription : IIntegrationEventSubscription
    {
        public string ConsumerName => MessagingInboxTestSupport.ConsumerName;

        public string EventType => MessagingOutboxTestSupport.TestEventType;

        public int SchemaVersion => MessagingOutboxTestSupport.TestSchemaVersion;

        public IntegrationEventIdempotencyStrategy IdempotencyStrategy =>
            IntegrationEventIdempotencyStrategy.MessageIdDeduplication;

        public Task HandleAsync(
            IntegrationEventContext context,
            ReadOnlyMemory<byte> payload,
            CancellationToken cancellationToken) =>
            Task.CompletedTask;
    }
}
