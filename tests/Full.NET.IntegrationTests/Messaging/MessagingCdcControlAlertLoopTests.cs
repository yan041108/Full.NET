extern alias kafkabenchmarks;

using System.Net.Http.Json;
using System.Text.Json;
using Confluent.Kafka;
using Confluent.Kafka.Admin;
using Dapper;
using DotNet.Testcontainers.Builders;
using Full.NET.Abstractions.Messaging;
using Full.NET.Data.Abstractions;
using Full.NET.Messaging.Kafka;
using Full.NET.Modules.Messaging.Persistence;
using Microsoft.Data.SqlClient;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;
using ProbeCodec = kafkabenchmarks::Full.NET.Benchmarks.Kafka.KafkaCapacityEnvelopeCodec;
using Stream = kafkabenchmarks::Full.NET.Benchmarks.Kafka.KafkaCapacityWorkerContracts;

namespace Full.NET.IntegrationTests.Messaging;

/// <summary>独享已迁移数据库与专用 Connector，验证停运和持久回退保护分别触发、独立恢复。</summary>
[TestClass, DoNotParallelize]
public sealed class MessagingCdcControlAlertLoopTests
{
    [TestMethod]
    [DataRow(DatabaseProvider.MySql)]
    [DataRow(DatabaseProvider.SqlServer)]
    public async Task Paused_connector_and_persisted_fence_fire_and_resolve_independently(DatabaseProvider provider)
    {
        await using var scenario = await KafkaOutboxCdcCapacityRunnerTests.CreateOwnedSoakScenarioAsync(provider, enableMySqlTimeLag: true);
        var root = Environment.GetEnvironmentVariable("FULLNET_TEST_REPOSITORY_ROOT") ?? throw new InvalidOperationException("缺少仓库根目录。");
        // 只对本用例独享库执行部署侧心跳初始化。业务表静默时仍需独立捕获事务推动位点。
        await using var sql = provider == DatabaseProvider.SqlServer ? new SqlConnection(scenario.ConnectionString) : null;
        if (sql is not null)
        {
            await sql.OpenAsync();
            var script = await File.ReadAllTextAsync(Path.Combine(root, "deploy/messaging/sqlserver/enable-heartbeat-cdc.sql"));
            await sql.ExecuteAsync(script, commandTimeout: 90);
        }
        var pipeline = scenario.Pipeline;
        var suffix = Guid.NewGuid().ToString("N")[..12];
        var topic = "fullnet.dev.control.health." + suffix;
        var group = "fullnet.dev.control.group." + suffix;
        var connector = "fullnet-control-health-" + suffix;
        var kafka = CdcDebeziumE2ESupport.CreateKafkaOptions(pipeline, "fullnet.control.health");
        using var admin = new AdminClientBuilder(kafka.BuildClientConfig()).Build();
        await admin.CreateTopicsAsync([new TopicSpecification
        {
            Name = topic, NumPartitions = 1, ReplicationFactor = 1,
            Configs = new Dictionary<string, string> { ["message.timestamp.type"] = "LogAppendTime", ["cleanup.policy"] = "delete" },
        }]);
        var topicId = await ReadCreatedTopicIdAsync(admin, topic);
        // 只为新建的空 Topic 初始化专用观测组，不接触任何既有消费组的提交位置。
        using (var consumer = new ConsumerBuilder<string, byte[]>(kafka.BuildConsumerConfig(group)).Build())
        {
            var partition = new TopicPartition(topic, 0);
            consumer.Assign(partition);
            consumer.Commit([new TopicPartitionOffset(partition, 0)]);
            consumer.Close();
        }
        using var connect = pipeline.CreateConnectAdminClient();
        var config = await MessagingCutoverRollbackDebeziumTests.ConnectorAsync(scenario.Options, pipeline, useFormal: true);
        config["schema.history.internal.kafka.topic"] += "." + connector;
        var isolated = new Dictionary<string, string>(
            CdcDebeziumConnectorTestSupport.CreateIsolatedConnectorConfig(connector, config), StringComparer.Ordinal);
        MessagingMultiProcessRecoveryTests.ConfigureDedicatedStream(
            isolated, provider, scenario.DatabaseName, Stream.EventType, Stream.SchemaVersion, topic, formal: true);
        await connect.RegisterConnectorAsync(connector, isolated);
        Assert.IsTrue(await connect.WaitForConnectorHealthyAsync(connector, TimeSpan.FromMinutes(2)));

        await using var services = MessagingCdcHealthCollectionTests.Services(scenario.Options);
        await using var exporter = await MessagingMetricsTestExporter.StartAsync();
        using var worker = new KafkaCdcMonitoringWorker(services.GetRequiredService<IServiceScopeFactory>(),
            Options.Create(new KafkaCdcMonitoringOptions
            {
                Enabled = true, PollSeconds = 10, SampleTimeoutSeconds = 30,
                RetentionTimeTopicId = topicId,
            }),
            Options.Create(new KafkaConnectRollbackOptions { Enabled = true, Streams = [new() {
                ConnectorName = connector, SourceDatabaseName = scenario.DatabaseName, EventType = Stream.EventType,
                SchemaVersion = Stream.SchemaVersion, TopicName = topic, ConsumerGroupId = group }] }),
            Options.Create(kafka), connect, new KafkaConsumerLagObserver());
        await worker.StartAsync(default);
        var directory = Environment.GetEnvironmentVariable("FULLNET_MESSAGING_EVIDENCE_DIR") ?? throw new InvalidOperationException("缺少证据目录。");
        var path = Path.Combine(directory, $"control-{provider}");
        var scrape = path + ".yml";
        await File.WriteAllTextAsync(scrape, $"global:\n  scrape_interval: 2s\n  evaluation_interval: 2s\nrule_files:\n  - /etc/prometheus/fullnet-rules.yaml\nscrape_configs:\n  - job_name: fullnet-messaging-cdc\n    static_configs:\n      - targets: ['host.docker.internal:{exporter.Port}']\n");
        await using var prometheus = new ContainerBuilder("prom/prometheus:v3.15.0@sha256:efd719c99d83b060d9daefdcf00360461adf279f45ef5391f8d111892118753e")
            .WithExtraHost("host.docker.internal", "host-gateway").WithPortBinding(9090, true)
            .WithBindMount(scrape, "/etc/prometheus/prometheus.yml")
            .WithBindMount(Path.Combine(root, "deploy/observability/prometheus-rules.yaml"), "/etc/prometheus/fullnet-rules.yaml")
            .WithCreateParameterModifier(p => { var limits = p.HostConfig ??= new(); limits.Memory = 512L << 20; limits.MemorySwap = limits.Memory; limits.NanoCPUs = 1_000_000_000; })
            .WithWaitStrategy(Wait.ForUnixContainer().UntilHttpRequestIsSucceeded(r => r.ForPort(9090).ForPath("/-/ready"))).Build();
        await prometheus.StartAsync();
        using var http = new HttpClient { BaseAddress = new($"http://127.0.0.1:{prometheus.GetMappedPublicPort(9090)}"), Timeout = TimeSpan.FromSeconds(5) };
        const string running = "fullnet_messaging_connector_running{resource_code=\"pilot\"}";
        const string fenced = "fullnet_messaging_producer_fenced{resource_code=\"database\"}";
        const string pausedAlert = "ALERTS{alertname=\"FullNetMessagingConnectorNotRunning\",resource_code=\"pilot\",alertstate=\"firing\"}";
        const string fenceAlert = "ALERTS{alertname=\"FullNetMessagingProducerFenceActive\",resource_code=\"database\",alertstate=\"firing\"}";
        // Connect REST 已就绪时，可能尚未持久化首个位点。只接受可恢复且时间延迟可观测的基线。
        const string sourceReady = "fullnet_messaging_connector_offset_unrecoverable{connector_code=\"pilot\"} == 0"
            + " and on() fullnet_messaging_connector_lag_seconds{connector_code=\"pilot\"} >= 0"
            + " and on() fullnet_messaging_connector_lag_seconds{connector_code=\"pilot\"} <= 30";
        const string healthy = $"{running} == 1 and on() {fenced} == 0 and on() {sourceReady}"
            + " unless on() ALERTS{alertname=~\"FullNetMessaging.*\",alertstate=\"firing\"}";
        await ObserveAsync("baseline", healthy, 150);

        // 仅在独享库已登记的诊断流上使用真实 CAS。整个等待窗口内不持有数据库事务。
        var generation = Guid.CreateVersion7();
        Assert.IsTrue(await ChangeFenceAsync(generation, begin: true));
        await connect.PauseConnectorAsync(connector);
        await ObserveAsync("paused", $"{running} == 0 and on() {pausedAlert} and on() {fenced} == 1", 210);
        Assert.IsTrue(await connect.IsConnectorPausedAsync(connector));
        Assert.IsFalse(await ChangeFenceAsync(Guid.CreateVersion7(), begin: false), "其他代次不能解除保护。");
        const string countOutbox = "SELECT COUNT_BIG(*) FROM dbo.fn_messaging_outbox_event";
        var beforeCount = sql is null ? 0 : await sql.ExecuteScalarAsync<long>(countOutbox);
        var beforeHeartbeat = sql is null ? default : await sql.ExecuteScalarAsync<DateTime>(
            "SELECT UpdatedAtUtc FROM dbo.fn_messaging_cdc_heartbeat WHERE Id='01941f29-7c00-7000-8000-000000000001'");

        // 此处没有清理源窗口，也没有切回 Legacy，仅恢复同一个诊断 Connector。
        await connect.ResumeConnectorAsync(connector);
        Assert.IsTrue(await connect.WaitForConnectorHealthyAsync(connector, TimeSpan.FromMinutes(2)));
        await ObserveAsync("running-fenced", $"{running} == 1 and on() {fenced} == 1 unless on() {pausedAlert}", 90);
        await ObserveAsync("fence-firing", $"{fenced} == 1 and on() {fenceAlert} and on() {running} == 1 unless on() {pausedAlert}", 240);
        Assert.IsTrue(await ChangeFenceAsync(generation, begin: false));
        if (sql is not null)
        {
            // 先证明静默恢复，再写入探针。后续业务消息不能替代独立心跳的证据。
            await ObserveAsync("idle-recovered", healthy, 150);
            Assert.AreEqual(beforeCount, await sql.ExecuteScalarAsync<long>(countOutbox));
            var updates = await sql.ExecuteScalarAsync<long>(
                "SELECT COUNT_BIG(*) FROM cdc.fullnet_fn_messaging_cdc_heartbeat_CT WHERE Id='01941f29-7c00-7000-8000-000000000001' AND __$operation=4 AND UpdatedAtUtc>@Previous",
                new { Previous = beforeHeartbeat });
            Assert.IsTrue(updates > 0, "恢复后没有捕获新的心跳更新。");
            await File.WriteAllTextAsync(path + "-heartbeat.json", JsonSerializer.Serialize(new { beforeCount, updates }));

            var key = "control-recovery-" + suffix;
            await using var writers = MessagingOutboxTestSupport.BuildAppendOnlyServices(
                MessagingOutboxTestSupport.CreateConfiguration(scenario.Options));
            await using var scope = EventDeliveryPilotTestSupport.CreateHostScope(writers);
            await scope.ServiceProvider.GetRequiredService<ICommandTransaction>().ExecuteAsync(async token =>
            {
                var payload = ProbeCodec.Encode(128, 1, 1, 0, 0, 1, 1);
                await scope.ServiceProvider.GetRequiredService<IOutboxWriter>().AddAsync(Stream.EventType,
                    Stream.SchemaVersion, payload, MessagingOutboxTestSupport.CreateMetadata(key), token);
                return 0;
            }, CancellationToken.None);
            using var reader = new ConsumerBuilder<string, byte[]>(kafka.BuildConsumerConfig(group)).Build();
            reader.Subscribe(topic);
            using var deadline = new CancellationTokenSource(TimeSpan.FromSeconds(90));
            var record = reader.Consume(deadline.Token);
            Assert.IsTrue(new KafkaEnvelopeReader().TryRead(record, out var envelope, out _));
            Assert.AreEqual(key, envelope!.PartitionKey);
            Assert.AreEqual(Stream.EventType, envelope.MessageType);
            Assert.AreEqual(Stream.SchemaVersion, envelope.SchemaVersion);
            reader.Commit(record);
            reader.Close();
            await File.WriteAllTextAsync(path + "-probe.json", JsonSerializer.Serialize(new
            {
                envelope.EventId, envelope.MessageType, envelope.SchemaVersion, Offset = record.Offset.Value,
            }));
        }
        await ObserveAsync("recovered", healthy, 150);
        await worker.StopAsync(default);
        await connect.DeleteConnectorAsync(connector);

        async Task<bool> ChangeFenceAsync(Guid id, bool begin)
        {
            await using var scope = EventDeliveryPilotTestSupport.CreateHostScope(services);
            var store = ActivatorUtilities.CreateInstance<EventStreamOwnershipStore>(scope.ServiceProvider);
            return await scope.ServiceProvider.GetRequiredService<ICommandTransaction>().ExecuteAsync(token => begin
                ? store.TryBeginRollbackPreparationAsync(Stream.EventType, Stream.SchemaVersion, id, DateTimeOffset.UtcNow, token)
                : store.TryAbortRollbackPreparationAsync(Stream.EventType, Stream.SchemaVersion, id, DateTimeOffset.UtcNow, token),
                CancellationToken.None);
        }

        async Task ObserveAsync(string phase, string query, int seconds)
        {
            // 同一时刻同时要求有效样本和规则状态，缺失指标不能当作恢复。
            using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(seconds));
            while (!timeout.IsCancellationRequested)
            {
                var result = await http.GetStringAsync("/api/v1/query?query=" + Uri.EscapeDataString(query));
                using var json = JsonDocument.Parse(result);
                if (json.RootElement.GetProperty("data").GetProperty("result").GetArrayLength() == 1)
                {
                    await File.WriteAllTextAsync($"{path}-{phase}.json", JsonSerializer.Serialize(new
                    {
                        query, observation = json.RootElement, alerts = await http.GetFromJsonAsync<JsonElement>("/api/v1/alerts"),
                    }));
                    return;
                }
                await Task.Delay(1000);
            }
            Assert.Fail($"{provider} 告警阶段超时：{phase}，{query}");
        }
    }

    // CreateTopics 成功时 Broker 元数据可能还未可见。仅短暂重查刚创建的 Topic，权限和其他错误立即上抛。
    private static async Task<string> ReadCreatedTopicIdAsync(IAdminClient admin, string topic)
    {
        using var deadline = new CancellationTokenSource(TimeSpan.FromSeconds(30));
        while (true)
        {
            try
            {
                var result = await admin.DescribeTopicsAsync(TopicCollection.OfTopicNames([topic]),
                    new DescribeTopicsOptions { RequestTimeout = TimeSpan.FromSeconds(5) }).WaitAsync(deadline.Token);
                var description = result.TopicDescriptions.Single();
                Assert.AreEqual(topic, description.Name);
                return description.TopicId.ToString();
            }
            catch (DescribeTopicsException error) when (error.Results.TopicDescriptions is [var missing]
                && missing.Name == topic && missing.Error.Code == ErrorCode.UnknownTopicOrPart)
            {
                await Task.Delay(250, deadline.Token);
            }
        }
    }
}
