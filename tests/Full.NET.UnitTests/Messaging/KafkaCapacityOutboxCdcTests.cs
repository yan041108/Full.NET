using Full.NET.Benchmarks.Kafka;
using Full.NET.Data.Abstractions;
using Full.NET.Messaging.Abstractions;
using Full.NET.Messaging.Kafka;
using Full.NET.Serialization.MemoryPack;
using Microsoft.Extensions.DependencyInjection;
using System.Text.Json;

namespace Full.NET.UnitTests.Messaging;

/// <summary>单元测试（消息/Kafka）：Kafka Capacity Outbox Cdc。</summary>
[TestClass]
public sealed class KafkaCapacityOutboxCdcTests
{
    [TestMethod]
    public void Scope_code_transaction_outbox_cdc_is_valid()
    {
        KafkaCapacityScopeCodes.Validate(KafkaCapacityScopeCodes.TransactionOutboxCdc);
    }

    [TestMethod]
    public void Event_id_factory_is_deterministic_for_same_inputs()
    {
        const uint runHash = 0x12345678;
        const uint sampleHash = 0xABCDEF01;
        const long sequence = 42;
        var first = KafkaCapacityEventIdFactory.Create(runHash, sampleHash, sequence);
        var second = KafkaCapacityEventIdFactory.Create(runHash, sampleHash, sequence);
        Assert.AreEqual(first, second);
        Assert.AreNotEqual(
            KafkaCapacityEventIdFactory.Create(runHash, sampleHash, sequence + 1),
            first);
    }

    [TestMethod]
    public void Connector_template_resolves_capacity_cdc_topic_name()
    {
        var topic = KafkaCapacityConnectorTemplateFactory.ResolveCdcTopicName(
            KafkaCapacityWorkerContracts.EventType);
        Assert.AreEqual(
            "fullnet.capacity.cdc.fullnet.capacity.worker.message",
            topic);
    }

    [TestMethod]
    public async Task Worker_parity_mode_skips_fast_only_overrides_for_scope_C()
    {
        var configuration = new KafkaCapacityConfiguration
        {
            HostParityMode = KafkaCapacityHostParityMode.WorkerParity,
            Database = new KafkaCapacityDatabaseConfiguration
            {
                Provider = DatabaseProvider.MySql,
                ConnectionString = "Server=127.0.0.1;Database=capacity;User=root;Password=x;",
                ExpectedDatabaseName = "capacity",
            },
            Kafka = new KafkaMessagingOptions { Enabled = true, BootstrapServers = "127.0.0.1:9092" },
        };
        var provider = KafkaCapacityServiceFactory.BuildOutboxCdcServices(
            configuration,
            new KafkaCapacityWorkerObserver(1));
        await using var scope = provider.CreateAsyncScope();
        Assert.IsFalse(
            scope.ServiceProvider.GetServices<IEventStreamOwnershipGate>()
                .Any(gate => gate.GetType().Name.Contains("Permissive", StringComparison.Ordinal)));
        Assert.AreEqual(
            "EffectiveEventDeliveryOwnerResolver",
            scope.ServiceProvider.GetRequiredService<IEffectiveEventDeliveryOwnerResolver>()
                .GetType()
                .Name);
        await provider.DisposeAsync();
    }

    [TestMethod]
    public void Configuration_loads_connect_overrides_without_disclosing_endpoint()
    {
        var environment = new Dictionary<string, string?>(StringComparer.OrdinalIgnoreCase)
        {
            ["KafkaCapacity__Connect__BaseUri"] = "http://connect:8083/",
            ["KafkaCapacity__Connect__ConnectorNamePrefix"] = "fullnet-capacity-it",
            ["KafkaCapacity__Connect__InternalKafkaBootstrapServers"] = "kafka:9092",
        };

        var configuration = KafkaCapacityConfiguration.Load(
            KafkaCapacityOptions.Parse([
                "--scope", KafkaCapacityScopeCodes.TransactionOutboxCdc,
            ]),
            environment.GetValueOrDefault);

        Assert.AreEqual("http://connect:8083/", configuration.Connect.BaseUri);
        Assert.AreEqual("fullnet-capacity-it", configuration.Connect.ConnectorNamePrefix);
        Assert.AreEqual("kafka:9092", configuration.Connect.InternalKafkaBootstrapServers);
        Assert.IsFalse(configuration.ToString().Contains("connect:8083", StringComparison.Ordinal));
    }

    [TestMethod]
    public void Configuration_loads_host_parity_mode_from_environment()
    {
        var environment = new Dictionary<string, string?>(StringComparer.OrdinalIgnoreCase)
        {
            ["KafkaCapacity__HostParityMode"] = "WorkerParity",
        };

        var configuration = KafkaCapacityConfiguration.Load(
            KafkaCapacityOptions.Parse(["--scope", KafkaCapacityScopeCodes.WorkerInboxHandler]),
            environment.GetValueOrDefault);

        Assert.AreEqual(
            KafkaCapacityHostParityMode.WorkerParity,
            configuration.HostParityMode);
    }

    [TestMethod]
    public async Task Database_preflight_requires_outbox_table_for_scope_C()
    {
        var preflight = new KafkaCapacityDatabasePreflight(
            new KafkaCapacityDatabaseConfiguration
            {
                Provider = DatabaseProvider.SqlServer,
                ConnectionString = "Server=.;Database=missing;",
                ExpectedDatabaseName = "missing",
                CommandTimeoutSeconds = 1,
            },
            requireOutboxTable: true);

        var failure = await Assert.ThrowsExactlyAsync<KafkaCapacityControlPlaneException>(() =>
            preflight.ValidateAsync(CancellationToken.None));
        Assert.AreEqual("database_preflight_failed", failure.ReasonCode);
    }

    [TestMethod]
    public async Task Connect_preflight_rejects_invalid_configuration()
    {
        var preflight = new KafkaCapacityConnectPreflight(new KafkaCapacityConnectConfiguration());
        var failure = await Assert.ThrowsExactlyAsync<KafkaCapacityControlPlaneException>(() =>
            preflight.ValidateAsync(CancellationToken.None));
        Assert.AreEqual("connect_configuration_invalid", failure.ReasonCode);
    }

    [TestMethod]
    public void Driver_registry_registers_scope_C_factory()
    {
        var registry = KafkaCapacityDriverRegistry.CreateDefault();
        var factory = registry.GetRequired(KafkaCapacityScopeCodes.TransactionOutboxCdc);
        Assert.AreEqual(KafkaCapacityScopeCodes.TransactionOutboxCdc, factory.ScopeCode);
        Assert.IsFalse(KafkaCapacityDriverRegistry.UsesRunnerOwnedTopic(factory.ScopeCode));
    }

    [TestMethod]
    public void Raw_outbox_serializer_uses_messagepack_content_type_for_envelope_contract()
    {
        var serializer = new KafkaCapacityRawIntegrationEventSerializer();
        Assert.AreEqual(MessagingNames.ContentTypeMemoryPack, serializer.ContentType);
    }

    [TestMethod]
    public void Envelope_payload_decoder_reads_connect_json_base64_wrapper()
    {
        const uint runHash = 0xA1B2C3D4;
        const uint sampleHash = 0x11223344;
        var payload = KafkaCapacityEnvelopeCodec.Encode(
            128,
            runHash,
            sampleHash,
            42,
            7,
            1000,
            2000);
        var wrapped = JsonSerializer.SerializeToUtf8Bytes(payload);
        Assert.IsTrue(
            KafkaCapacityEnvelopePayloadDecoder.TryDecode(wrapped, out var envelope));
        Assert.AreEqual(42, envelope.GlobalSequence);
        Assert.AreEqual(runHash, envelope.RunHash);
    }

    [TestMethod]
    public void Envelope_payload_decoder_reads_production_memorypack_byte_array_wrapper()
    {
        const uint runHash = 0xA1B2C3D4;
        const uint sampleHash = 0x11223344;
        var payload = KafkaCapacityEnvelopeCodec.Encode(
            128,
            runHash,
            sampleHash,
            42,
            7,
            1000,
            2000);
        var wrapped = new MemoryPackIntegrationEventSerializer().Serialize(payload);

        Assert.IsTrue(
            KafkaCapacityEnvelopePayloadDecoder.TryDecode(wrapped, out var envelope));
        Assert.AreEqual(42, envelope.GlobalSequence);
        Assert.AreEqual(runHash, envelope.RunHash);
    }

    [TestMethod]
    public void Envelope_payload_decoder_reads_connect_json_around_production_memorypack_wrapper()
    {
        const uint runHash = 0xA1B2C3D4;
        const uint sampleHash = 0x11223344;
        var payload = KafkaCapacityEnvelopeCodec.Encode(
            128,
            runHash,
            sampleHash,
            42,
            7,
            1000,
            2000);
        var memoryPackWrapped = new MemoryPackIntegrationEventSerializer().Serialize(payload);
        var connectWrapped = JsonSerializer.SerializeToUtf8Bytes(memoryPackWrapped);

        Assert.IsTrue(
            KafkaCapacityEnvelopePayloadDecoder.TryDecode(connectWrapped, out var envelope));
        Assert.AreEqual(42, envelope.GlobalSequence);
        Assert.AreEqual(runHash, envelope.RunHash);
    }

    [TestMethod]
    [DataRow(DatabaseProvider.PostgreSql, "Host=db;Database=demo;Port=5433;Search Path=app", "app.fn_messaging_outbox_event", "5433")]
    [DataRow(DatabaseProvider.Oracle, "Data Source=db:1523/FREEPDB1;User Id=app", "APP.FN_MESSAGING_OUTBOX_EVENT", "1523")]
    public async Task Capture_connector_uses_separate_credentials_and_exact_schema(DatabaseProvider provider, string source, string table, string port)
    {
        var options = new KafkaCapacityConnectConfiguration
        {
            CaptureUser = "reader", CapturePassword = "test", OracleContainerDatabase = "FREE",
            PostgreSqlSlot = "capacity_slot", PostgreSqlPublication = "capacity_pub"
        };
        var config = await KafkaCapacityConnectorTemplateFactory.CreateConfigAsync(provider, source, options, "broker:9092");
        Assert.AreEqual(table, config["table.include.list"]);
        Assert.AreEqual(port, config["database.port"]);
        Assert.AreEqual("reader", config["database.user"]);
        Assert.IsFalse(config.Values.Any(value => value.Contains("FULLNET_", StringComparison.Ordinal)));
        options.CapturePassword = null;
        await Assert.ThrowsAsync<InvalidDataException>(() =>
            KafkaCapacityConnectorTemplateFactory.CreateConfigAsync(provider, source, options, "broker:9092"));
    }

    [TestMethod]
    public async Task Connector_template_loads_mysql_capacity_config()
    {
        var config = await KafkaCapacityConnectorTemplateFactory.CreateConfigAsync(
            DatabaseProvider.MySql,
            "Server=127.0.0.1;Port=3306;User ID=root;Password=secret;Database=fullnet_capacity",
            new KafkaCapacityConnectConfiguration
            {
                DatabaseHostGateway = "host.docker.internal",
                MySqlConnectorUser = "root",
                MySqlConnectorPassword = "secret",
            },
            "kafka:9092");

        Assert.AreEqual(
            "fullnet.capacity.cdc.${routedByValue}",
            config["transforms.outbox.route.topic.replacement"]);
        StringAssert.Contains(config["table.include.list"], "fn_messaging_outbox_event");
    }

    [TestMethod]
    public void Scope_C_scheduler_does_not_synchronously_block_async_outbox_commits()
    {
        var sourcePath = Path.Combine(
            FindRepositoryRoot(),
            "benchmarks",
            "Full.NET.Benchmarks",
            "Kafka",
            "KafkaCapacityOutboxCdcDriver.cs");
        var source = File.ReadAllText(sourcePath);

        Assert.IsFalse(source.Contains(".GetAwaiter()", StringComparison.Ordinal));
    }

    /// <summary>
    /// 验证 Scope C 在源位点后继续等待真实 CDC 探针，再启动正式 Consumer。
    /// </summary>
    [TestMethod]
    public void Scope_C_waits_for_connector_position_before_starting_consumer()
    {
        var sourcePath = Path.Combine(
            FindRepositoryRoot(),
            "benchmarks",
            "Full.NET.Benchmarks",
            "Kafka",
            "KafkaCapacityOutboxCdcDriver.cs");
        var source = File.ReadAllText(sourcePath);
        var positionGate = source.IndexOf(
            "WaitForConnectorPositionAsync(",
            StringComparison.Ordinal);
        var deliveryGate = source.IndexOf(
            "WaitForCdcDeliveryAsync(",
            StringComparison.Ordinal);
        var consumerStart = source.IndexOf(
            "BuildConsumerConfig(context)",
            StringComparison.Ordinal);

        Assert.IsGreaterThanOrEqualTo(0, positionGate);
        Assert.IsGreaterThan(positionGate, deliveryGate);
        Assert.IsGreaterThan(deliveryGate, consumerStart);
        Assert.IsFalse(source.Contains(
            "Task.Delay(TimeSpan.FromSeconds(2)",
            StringComparison.Ordinal));
        Assert.IsFalse(source.Contains(
            "serviceProvider.CreateScope()",
            StringComparison.Ordinal));
        Assert.IsTrue(source.Contains(
            "serviceProvider.CreateAsyncScope()",
            StringComparison.Ordinal));
    }

    private static string FindRepositoryRoot()
    {
        var directory = new DirectoryInfo(AppContext.BaseDirectory);
        while (directory is not null)
        {
            if (File.Exists(Path.Combine(directory.FullName, "Full.NET.slnx")))
            {
                return directory.FullName;
            }

            directory = directory.Parent;
        }

        throw new DirectoryNotFoundException("无法定位 Full.NET 仓库根目录。");
    }
}
