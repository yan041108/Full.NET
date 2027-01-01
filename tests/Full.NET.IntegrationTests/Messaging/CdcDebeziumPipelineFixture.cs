using System.Net;
using System.Net.Sockets;
using DotNet.Testcontainers.Builders;
using DotNet.Testcontainers.Configurations;
using DotNet.Testcontainers.Containers;
using DotNet.Testcontainers.Networks;
using Full.NET.IntegrationTests.Api;
using Full.NET.Messaging.Kafka;

namespace Full.NET.IntegrationTests.Messaging;

/// <summary>
/// 固定版本 Kafka 4.1.2 + Debezium Connect 3.4.3.Final 测试栈。
/// 与 <see cref="KafkaFixture"/> 分离，避免现有 Kafka 测试被 Connect 网络拓扑影响。
/// </summary>
public sealed class CdcDebeziumPipelineEnvironment : IAsyncDisposable
{
    private const string KafkaImage = "apache/kafka:4.1.2";
    private const string DebeziumImage = "quay.io/debezium/connect:3.4.3.Final";
    private const string KafkaAlias = "kafka";
    private const ushort KafkaInternalPort = 9092;
    private const ushort KafkaExternalPort = 9094;
    private const ushort KafkaProxyUpstreamPort = 9095;

    private readonly INetwork _network;
    private readonly IReadOnlyDictionary<string, IContainer> _brokers;
    private readonly IContainer _connect;

    private CdcDebeziumPipelineEnvironment(
        INetwork network,
        IReadOnlyDictionary<string, IContainer> brokers,
        IContainer connect,
        string bootstrapServers,
        Uri connectBaseUri,
        string hostGateway,
        string internalKafkaBootstrapServers)
    {
        _network = network;
        _brokers = brokers;
        _connect = connect;
        BootstrapServers = bootstrapServers;
        ConnectBaseUri = connectBaseUri;
        HostGateway = hostGateway;
        InternalKafkaBootstrapServers = internalKafkaBootstrapServers;
    }

    public string BootstrapServers { get; }

    public Uri ConnectBaseUri { get; }

    /// <summary>供 Connect 容器访问宿主机映射数据库端口的网关主机名。</summary>
    public string HostGateway { get; }

    /// <summary>Connect 容器内访问 Kafka 的 bootstrap（schema history 等）。</summary>
    public string InternalKafkaBootstrapServers { get; }

    /// <summary>本测试环境独占的实际 Broker 映射端口，仅供回环故障代理转发。</summary>
    internal ushort KafkaMappedPort { get; private init; }
    // 本地 kind 只把本夹具创建的容器接入隔离网络，不按端口或镜像搜索其他任务的资源。
    internal IReadOnlyDictionary<string, string> KafkaContainers => _brokers.ToDictionary(broker => broker.Key, broker => broker.Value.Id);
    internal string ConnectContainerId => _connect.Id;
    internal string ContainerClientBootstrapServers { get; private init; } = "";
    internal IReadOnlyList<string> OwnedContainerIds => [.. _brokers.Values.Select(broker => broker.Id), _connect.Id];

    /// <summary>创建独立CDC链路；紧凑档只用于小样本功能验收，不能作为容量证据。</summary>
    /// <param name="compactResources">将每个组件限制为1GiB、最大堆512MiB，为堆外及插件扫描保留余量；默认使用标准档。</param>
    /// <param name="isolateHostObserver">宿主进程断网时，观察端仍通过独立监听器读取同一 Broker 的真实水位与消费组。</param>
    public static async Task<CdcDebeziumPipelineEnvironment> StartAsync(ushort? advertisedHostPort = null, bool dockerReachableProxy = false, bool automaticTtl = false,
        bool compactResources = false, ushort? connectProxyPort = null, Action<ushort>? onKafkaStarted = null, bool isolateHostObserver = false,
        bool replicatedBrokers = false)
    {
        if (replicatedBrokers && (advertisedHostPort is not null || dockerReachableProxy || isolateHostObserver || connectProxyPort is not null || onKafkaStarted is not null))
            throw new ArgumentException("三 Broker 夹具使用独立的直连监听器。");
        if (isolateHostObserver && (dockerReachableProxy || advertisedHostPort is null or 0))
            throw new ArgumentException("宿主观察端隔离需要有效的本机回环故障代理端口。");
        if (connectProxyPort is not null && (!dockerReachableProxy || advertisedHostPort != connectProxyPort || onKafkaStarted is null))
            throw new ArgumentException("Connect 故障代理必须使用该代理的容器可达监听地址。");
        var filterJar = Environment.GetEnvironmentVariable("FULLNET_KAFKA_STREAM_FILTER_JAR");
        var filterHash = Environment.GetEnvironmentVariable("FULLNET_KAFKA_STREAM_FILTER_SHA256");
        if (!string.IsNullOrEmpty(filterJar))
        {
            if (!Path.IsPathFullyQualified(filterJar) || !File.Exists(filterJar) ||
                (File.GetAttributes(filterJar) & FileAttributes.ReparsePoint) != 0 ||
                !string.Equals(Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(File.ReadAllBytes(filterJar))), filterHash, StringComparison.OrdinalIgnoreCase))
                throw new InvalidOperationException("Kafka流过滤插件路径或摘要无效。");
        }
        else if (!string.IsNullOrEmpty(filterHash)) throw new InvalidOperationException("Kafka流过滤插件路径缺失。");
        var networkBuilder = new NetworkBuilder();
        if (SharedDatabaseFixture.BoundedContainers)
        {
            // 外层会话也拥有网络，进程中断时不能只回收容器而遗留桥接资源。
            var labels = new Dictionary<string, string>();
            SharedDatabaseFixture.ApplyBoundedOwnership(labels);
            foreach (var (key, value) in labels) networkBuilder = networkBuilder.WithLabel(key, value);
        }
        var network = networkBuilder.Build();
        await network.CreateAsync().ConfigureAwait(false);
        var kafkaExternalHostPort = AllocateAvailableHostPort();
        // Broker 元数据也必须指向各自的监听器，仅改 bootstrap 地址会让观察端重连到故障代理。
        var separateListener = dockerReachableProxy || isolateHostObserver;
        var proxyUpstreamPort = separateListener ? AllocateAvailableHostPort() : kafkaExternalHostPort;
        var observerPort = separateListener ? kafkaExternalHostPort : advertisedHostPort ?? kafkaExternalHostPort;
        var listenerName = dockerReachableProxy ? "NATIVE" : "JIT";
        var proxyHost = dockerReachableProxy ? "host.docker.internal" : "127.0.0.1";
        var proxyListener = separateListener ? $",{listenerName}://0.0.0.0:{KafkaProxyUpstreamPort}" : "";
        var proxyAdvertised = separateListener ? $",{listenerName}://{proxyHost}:{advertisedHostPort ?? proxyUpstreamPort}" : "";
        string[] aliases = replicatedBrokers ? [KafkaAlias, "kafka2", "kafka3"] : [KafkaAlias];
        var ports = new List<ushort> { kafkaExternalHostPort };
        while (ports.Count < aliases.Length)
        {
            var port = AllocateAvailableHostPort();
            if (!ports.Contains(port)) ports.Add(port);
        }
        var bootstrap = string.Join(',', aliases.Select(alias => $"{alias}:{KafkaInternalPort}"));
        var quorum = string.Join(',', aliases.Select((alias, index) => $"{index + 1}@{alias}:9093"));
        var replication = replicatedBrokers ? "3" : "1";
        var minimumIsr = replicatedBrokers ? "2" : "1";

        IContainer BuildBroker(string alias, int index)
        {
            var external = replicatedBrokers ? ports[index] : observerPort;
            var kafkaBuilder = new ContainerBuilder(KafkaImage)
                .WithCreateParameterModifier(parameters =>
                {
                    SharedDatabaseFixture.ApplyMessagingContainerResources(parameters, "kafka");
                    if (compactResources)
                    {
                        parameters.HostConfig!.Memory = (replicatedBrokers ? 1536L : 1024L) << 20;
                        parameters.HostConfig.MemorySwap = parameters.HostConfig.Memory;
                    }
                })
                .WithLabel("fullnet.cdc.resource-profile", compactResources ? "functional-compact" : "standard")
                .WithEnvironment("KAFKA_HEAP_OPTS", "-Xms256M -Xmx512M")
                .WithNetwork(network)
                .WithNetworkAliases(alias)
                .WithPortBinding(ports[index], KafkaExternalPort)
                .WithEnvironment("KAFKA_NODE_ID", (index + 1).ToString(System.Globalization.CultureInfo.InvariantCulture))
                .WithEnvironment("KAFKA_PROCESS_ROLES", "broker,controller")
                .WithEnvironment(
                    "KAFKA_LISTENERS",
                    $"PLAINTEXT://0.0.0.0:{KafkaInternalPort},EXTERNAL://0.0.0.0:{KafkaExternalPort},CONTROLLER://0.0.0.0:9093{proxyListener}")
                .WithEnvironment(
                    "KAFKA_ADVERTISED_LISTENERS",
                    $"PLAINTEXT://{alias}:{KafkaInternalPort},EXTERNAL://127.0.0.1:{external}{proxyAdvertised}")
                .WithEnvironment("KAFKA_CONTROLLER_LISTENER_NAMES", "CONTROLLER")
                .WithEnvironment(
                    "KAFKA_LISTENER_SECURITY_PROTOCOL_MAP",
                    "CONTROLLER:PLAINTEXT,PLAINTEXT:PLAINTEXT,EXTERNAL:PLAINTEXT" + (separateListener ? $",{listenerName}:PLAINTEXT" : ""))
                .WithEnvironment("KAFKA_CONTROLLER_QUORUM_VOTERS", quorum)
                .WithEnvironment("KAFKA_OFFSETS_TOPIC_REPLICATION_FACTOR", replication)
                .WithEnvironment("KAFKA_TRANSACTION_STATE_LOG_REPLICATION_FACTOR", replication)
                .WithEnvironment("KAFKA_TRANSACTION_STATE_LOG_MIN_ISR", minimumIsr)
                .WithEnvironment("KAFKA_GROUP_INITIAL_REBALANCE_DELAY_MS", "0")
                .WithEnvironment("KAFKA_AUTO_CREATE_TOPICS_ENABLE", "true")
                .WithEnvironment("CLUSTER_ID", "fullnet-cdc-e2e-kafka-cluster")
                .WithWaitStrategy(Wait.ForUnixContainer()
                    .UntilMessageIsLogged("Kafka Server started"));
            if (separateListener) kafkaBuilder = kafkaBuilder.WithPortBinding(proxyUpstreamPort, KafkaProxyUpstreamPort);
            if (replicatedBrokers)
                kafkaBuilder = kafkaBuilder.WithEnvironment("KAFKA_DEFAULT_REPLICATION_FACTOR", replication)
                    .WithEnvironment("KAFKA_MIN_INSYNC_REPLICAS", minimumIsr)
                    .WithEnvironment("KAFKA_UNCLEAN_LEADER_ELECTION_ENABLE", "false")
                    .WithEnvironment("KAFKA_REPLICA_LAG_TIME_MAX_MS", "5000");
            // 仅独立 TTL 验收加速真实后台清理，普通场景保留镜像默认周期。
            if (automaticTtl) kafkaBuilder = kafkaBuilder.WithEnvironment("KAFKA_LOG_RETENTION_CHECK_INTERVAL_MS", "1000");
            return kafkaBuilder.Build();
        }
        var brokers = aliases.Select((name, index) => (name, broker: BuildBroker(name, index)))
            .ToDictionary(item => item.name, item => item.broker, StringComparer.Ordinal);

        var javaCryptoPolicy = ResolveJavaCryptoPolicyPath();
        var connectBuilder = new ContainerBuilder(DebeziumImage)
            .WithCreateParameterModifier(parameters =>
            {
                SharedDatabaseFixture.ApplyMessagingContainerResources(parameters, "connect");
                if (compactResources) { parameters.HostConfig!.Memory = 1L << 30; parameters.HostConfig.MemorySwap = parameters.HostConfig.Memory; }
            })
            .WithLabel("fullnet.cdc.resource-profile", compactResources ? "functional-compact" : "standard")
            // 镜像默认 Xmx2G 与容器 2 GiB 上限冲突；为元空间、线程栈和插件扫描保留真实余量。
            .WithEnvironment("HEAP_OPTS", compactResources ? "-Xms256M -Xmx512M" : "-Xms256M -Xmx768M")
            .WithNetwork(network)
            .WithExtraHost("host.docker.internal", "host-gateway")
            .WithPortBinding(8083, true)
            .WithBindMount(
                javaCryptoPolicy,
                "/etc/crypto-policies/back-ends/java.config")
            .WithEnvironment("BOOTSTRAP_SERVERS", connectProxyPort is null ? bootstrap : $"host.docker.internal:{connectProxyPort}")
            .WithEnvironment("GROUP_ID", "fullnet-debezium-connect-test")
            .WithEnvironment("CONFIG_STORAGE_TOPIC", "fullnet.dev.shadow.internal.connect-config")
            .WithEnvironment("OFFSET_STORAGE_TOPIC", "fullnet.dev.shadow.internal.connect-offsets")
            .WithEnvironment("STATUS_STORAGE_TOPIC", "fullnet.dev.shadow.internal.connect-status")
            .WithEnvironment("CONFIG_STORAGE_REPLICATION_FACTOR", replication)
            .WithEnvironment("OFFSET_STORAGE_REPLICATION_FACTOR", replication)
            .WithEnvironment("STATUS_STORAGE_REPLICATION_FACTOR", replication)
            .WithEnvironment("KEY_CONVERTER", "org.apache.kafka.connect.json.JsonConverter")
            .WithEnvironment("VALUE_CONVERTER", "org.apache.kafka.connect.json.JsonConverter")
            .WithEnvironment("KEY_CONVERTER_SCHEMAS_ENABLE", "false")
            .WithEnvironment("VALUE_CONVERTER_SCHEMAS_ENABLE", "false")
            .WithWaitStrategy(Wait.ForUnixContainer()
                .UntilMessageIsLogged("Kafka Connect started"));
        // 紧凑功能档仍提交真实Offset，缩短无数据快照就绪时的串行等待，不替代来源证明。
        if (compactResources) connectBuilder = connectBuilder.WithEnvironment("OFFSET_FLUSH_INTERVAL_MS", "1000");
        if (!string.IsNullOrEmpty(filterJar))
            connectBuilder = connectBuilder.WithBindMount(filterJar, "/kafka/connect/fullnet-stream-filter/fullnet-outbox-stream-filter.jar", AccessMode.ReadOnly);
        var connect = connectBuilder.Build();

        try
        {
            await Task.WhenAll(brokers.Values.Select(broker => broker.StartAsync())).ConfigureAwait(false);
            onKafkaStarted?.Invoke(proxyUpstreamPort);
            await connect.StartAsync().ConfigureAwait(false);
        }
        catch
        {
            await connect.DisposeAsync().ConfigureAwait(false);
            foreach (var broker in brokers.Values) await broker.DisposeAsync().ConfigureAwait(false);
            await network.DeleteAsync().ConfigureAwait(false);
            throw;
        }

        return new CdcDebeziumPipelineEnvironment(
            network,
            brokers,
            connect,
            bootstrapServers: replicatedBrokers ? string.Join(',', ports.Select(port => $"127.0.0.1:{port}")) : $"127.0.0.1:{observerPort}",
            connectBaseUri: new Uri($"http://127.0.0.1:{connect.GetMappedPublicPort(8083)}/"),
            hostGateway: "host.docker.internal",
            internalKafkaBootstrapServers: bootstrap)
        {
            KafkaMappedPort = proxyUpstreamPort,
            ContainerClientBootstrapServers = $"host.docker.internal:{advertisedHostPort ?? proxyUpstreamPort}",
        };
    }

    public KafkaConnectAdminClient CreateConnectAdminClient() =>
        new(ConnectBaseUri);

    internal string ObserverBootstrapServersExcluding(string alias) =>
        string.Join(',', _brokers.Where(broker => broker.Key != alias)
            .Select(broker => $"127.0.0.1:{broker.Value.GetMappedPublicPort(KafkaExternalPort)}"));

    public async Task InterruptBrokerAsync(TimeSpan? duration = null, CancellationToken cancellationToken = default,
        Func<CancellationToken, Task>? observeWhilePaused = null)
    {
        var pause = duration ?? TimeSpan.FromSeconds(1);
        if (pause <= TimeSpan.Zero || pause > TimeSpan.FromSeconds(60)) throw new ArgumentOutOfRangeException(nameof(duration));
        await ObservePausedBrokerAsync(KafkaAlias, async () =>
        {
            if (observeWhilePaused is null) await Task.Delay(pause, cancellationToken).ConfigureAwait(false);
            else
            {
                await Task.Delay(pause / 2, cancellationToken).ConfigureAwait(false);
                await observeWhilePaused(cancellationToken).ConfigureAwait(false);
                await Task.Delay(pause / 2, cancellationToken).ConfigureAwait(false);
            }
        }, cancellationToken).ConfigureAwait(false);
    }

    /// <summary>只暂停本夹具指定 Broker，任一断言失败后仍恢复其进程以便正常清理。</summary>
    internal async Task ObservePausedBrokerAsync(string alias, Func<Task> observe, CancellationToken cancellationToken = default)
    {
        var broker = _brokers[alias];
        await broker.PauseAsync(cancellationToken).ConfigureAwait(false);
        try { await observe().ConfigureAwait(false); }
        finally { await broker.UnpauseAsync(CancellationToken.None).ConfigureAwait(false); }
    }

    public async ValueTask DisposeAsync()
    {
        await _connect.DisposeAsync().ConfigureAwait(false);
        foreach (var broker in _brokers.Values) await broker.DisposeAsync().ConfigureAwait(false);
        await _network.DeleteAsync().ConfigureAwait(false);
    }

    private static ushort AllocateAvailableHostPort()
    {
        using var listener = new TcpListener(IPAddress.Loopback, 0);
        listener.Start();
        var port = (ushort)((IPEndPoint)listener.LocalEndpoint).Port;
        listener.Stop();
        return port;
    }

    private static string ResolveJavaCryptoPolicyPath()
    {
        var repositoryRoot = FullNetApiFactory.FindRepositoryRoot();
        return Path.Combine(
            repositoryRoot,
            "tests",
            "Full.NET.IntegrationTests",
            "Messaging",
            "Assets",
            "debezium-connect-java.config");
    }
}

/// <summary>
/// 按需启动并复用 CDC 测试栈；生命周期由 <see cref="SharedDatabaseFixture"/> 统一清理。
/// </summary>
public static class CdcDebeziumPipelineFixture
{
    private static CdcDebeziumPipelineEnvironment? _environment;
    private static readonly SemaphoreSlim StartLock = new(1, 1);

    public static async Task<CdcDebeziumPipelineEnvironment> GetOrStartAsync()
    {
        if (_environment is not null)
        {
            return _environment;
        }

        await StartLock.WaitAsync().ConfigureAwait(false);
        try
        {
            if (_environment is not null)
            {
                return _environment;
            }

            _environment = await CdcDebeziumPipelineEnvironment.StartAsync().ConfigureAwait(false);
            return _environment;
        }
        finally
        {
            StartLock.Release();
        }
    }

    internal static async Task DisposeAsync()
    {
        if (_environment is null)
        {
            return;
        }

        await StartLock.WaitAsync().ConfigureAwait(false);
        try
        {
            if (_environment is not null)
            {
                await _environment.DisposeAsync().ConfigureAwait(false);
                _environment = null;
            }
        }
        finally
        {
            StartLock.Release();
        }
    }
}
