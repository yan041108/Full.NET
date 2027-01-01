using System.Data.Common;
using System.Diagnostics;
using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Confluent.Kafka;
using Confluent.Kafka.Admin;
using Dapper;
using Full.NET.Data.Abstractions;
using Full.NET.Data.MySql;
using Full.NET.IntegrationTests.Api;
using WorkflowScenario = Full.NET.IntegrationTests.Workflow.WorkflowCollaborationRequestApiTests;
using Full.NET.Messaging.Abstractions;
using Full.NET.Messaging.Kafka;
using Full.NET.Modules.Identity;
using Full.NET.Modules.Messaging.Contracts;
using Full.NET.Modules.Workflow.Execution;
using Microsoft.Data.SqlClient;
using MySqlConnector;
using Testcontainers.MsSql;
using Testcontainers.MySql;

namespace Full.NET.IntegrationTests.Messaging;

public sealed partial class MessagingMultiProcessRecoveryTests
{
    private sealed record KindStream(string EventType, string Topic, string ShadowTopic, string Formal, string Shadow);
    private const string KindDatabase = "fullnet_kind_window";

    /// <summary>使用独占的 ROW/FULL Binlog 实例，严禁修改共享 MySQL 的全局设置。</summary>
    [TestMethod]
    public async Task MySql_kind_window_delivers_and_rolls_back()
    {
        var password = "Fn9!" + Guid.NewGuid().ToString("N");
        await using var sql = new MySqlBuilder("mysql:8.0")
            .WithDatabase(KindDatabase).WithUsername("root").WithPassword(password)
            .WithCommand("--log-bin-trust-function-creators=1", "--log-bin=mysql-bin", "--binlog-format=ROW",
                "--binlog-row-image=FULL", "--server-id=1840172610")
            .WithCreateParameterModifier(parameters =>
            {
                var limits = parameters.HostConfig ??= new();
                limits.Memory = 1536L << 20; limits.MemorySwap = limits.Memory; limits.NanoCPUs = 1_000_000_000;
            }).Build();
        await sql.StartAsync();
        await VerifyKindWindowAsync(new DatabaseOptions
        {
            Provider = DatabaseProvider.MySql, ConnectionString = sql.GetConnectionString(),
            MySqlGuidStorageMode = MySqlGuidStorageMode.Binary16
        }, sql.Id, password);
    }

    /// <summary>SQL Server 单独启用 Agent，供源端捕获和清理作业使用。</summary>
    [TestMethod]
    public async Task SqlServer_kind_window_delivers_and_rolls_back()
    {
        await using var sql = new MsSqlBuilder("mcr.microsoft.com/mssql/server:2022-CU14-ubuntu-22.04")
            .WithPassword("Fn9!" + Guid.NewGuid().ToString("N")).WithEnvironment("MSSQL_AGENT_ENABLED", "true")
            .WithEnvironment("MSSQL_MEMORY_LIMIT_MB", "2048").WithCreateParameterModifier(parameters =>
            {
                var limits = parameters.HostConfig ??= new();
                limits.Memory = 3L << 30; limits.MemorySwap = limits.Memory; limits.NanoCPUs = 2_000_000_000;
            }).Build();
        await sql.StartAsync();
        var db = new SqlConnectionStringBuilder(sql.GetConnectionString());
        await using (var admin = new SqlConnection(db.ConnectionString))
            await admin.ExecuteAsync("CREATE DATABASE fullnet_kind_window");
        db.InitialCatalog = KindDatabase;
        await VerifyKindWindowAsync(new DatabaseOptions { Provider = DatabaseProvider.SqlServer, ConnectionString = db.ConnectionString }, sql.Id, db.Password);
    }

    /// <summary>只在本轮创建的 kind 中开启一次入口。通过独立 Broker 客户端和源库对账，禁止用开关状态代替投递。</summary>
    private async Task VerifyKindWindowAsync(DatabaseOptions database, string databaseId, string password)
    {
        var scenario = Environment.GetEnvironmentVariable("FULLNET_KIND_SCENARIO");
        var replaceWorker = scenario == "workflow-four-worker-replacement";
        var failoverBroker = scenario == "workflow-four-broker-failover";
        var fourStreams = replaceWorker || failoverBroker || scenario is "workflow-four" or "workflow-four-soak";
        var exerciseWorkflow = fourStreams || scenario is "workflow" or "workflow-soak";
        var soak = scenario is "workflow-soak" or "workflow-four-soak";
        var stream = WorkflowCollaborationKafkaRegistration.Streams.Single(item => item.Topic == "workflow.collaboration.requested.v1");
        var eventType = exerciseWorkflow ? stream.EventType : EventType;
        var topicName = exerciseWorkflow ? stream.Topic : Topic;
        var shadowTopic = exerciseWorkflow ? "fullnet.dev.shadow." + topicName : Shadow;
        var consumer = exerciseWorkflow ? WorkflowCollaborationKafkaRegistration.Consumer : Group;
        ChangeDeliveryOwnerRequest ChangeOwner(EventDeliveryOwner owner) => new(eventType, 1, owner, "kind window " + scenario);
        var root = FullNetApiFactory.FindRepositoryRoot();
        var evidence = Environment.GetEnvironmentVariable("FULLNET_MESSAGING_EVIDENCE_DIR")!;
        Assert.IsTrue(Directory.Exists(evidence));
        Assert.IsFalse(string.IsNullOrWhiteSpace(Environment.GetEnvironmentVariable("FULLNET_KAFKA_STREAM_FILTER_JAR")));
        Step(database, "isolated database bootstrap");
        await using var bootstrap = new FullNetApiFactory(database.Provider, database.ConnectionString,
            new Dictionary<string, string?> { ["Identity:SessionLoginPolicy"] = "AllowMultiple" });
        await bootstrap.InitializeAsync(useSchemaTemplate: false);
        var sqlServer = database.Provider == DatabaseProvider.SqlServer;
        await using DbConnection connection = sqlServer ? new SqlConnection(database.ConnectionString)
            : new MySqlConnection(MySqlConnectionStringPolicy.Create(database.ConnectionString, database.MySqlGuidStorageMode, false));
        await connection.OpenAsync();
        if (sqlServer)
        {
            var cdc = await SqlServerCdcTestSupport.TryEnableCdcAsync(database.ConnectionString);
            Assert.IsTrue(cdc.Succeeded, cdc.FailureReason);
            await connection.ExecuteAsync(await File.ReadAllTextAsync(Path.Combine(root, "deploy/messaging/sqlserver/enable-shadow-cdc.sql")));
        }
        else
        {
            var binlog = await connection.QuerySingleAsync<string>("SELECT CONCAT(@@log_bin, '/', @@binlog_format, '/', @@binlog_row_image)");
            Assert.AreEqual("1/ROW/FULL", binlog);
            Step(database, "binlog " + binlog);
        }
        await using var pipeline = await CdcDebeziumPipelineEnvironment.StartAsync(compactResources: true, replicatedBrokers: failoverBroker);
        using var connect = pipeline.CreateConnectAdminClient();
        var name = "fullnet-kind-" + Guid.NewGuid().ToString("N");
        var shadow = name + "-shadow";
        var streams = fourStreams
            ? WorkflowCollaborationKafkaRegistration.Streams.Select((item, i) => new KindStream(
                item.EventType, item.Topic, "fullnet.dev.shadow." + item.Topic, $"{name}-{i}", $"{shadow}-{i}")).ToArray()
            : [new KindStream(eventType, topicName, shadowTopic, name, shadow)];
        var settings = MessagingCutoverRollbackDebeziumTests.Settings(pipeline, KindDatabase, name, shadow, "cdc-worker-fullnet-worker");
        settings["Messaging:Kafka:BootstrapServers"] = pipeline.InternalKafkaBootstrapServers;
        settings["Messaging:KafkaConnectRollback:ConnectBaseUri"] = "http://cdc-connect:8083/";
        settings["Messaging:Kafka:SecurityProtocol"] = "Plaintext";
        if (exerciseWorkflow)
        {
            settings["Messaging:ShadowCapture:EventType"] = eventType;
            for (var i = 0; i < streams.Length; i++)
            {
                var item = streams[i];
                var mapping = $"Messaging:KafkaConnectRollback:Streams:{i}:";
                settings[mapping + "EventType"] = item.EventType;
                settings[mapping + "TopicName"] = item.Topic;
                settings[mapping + "ShadowTopicName"] = item.ShadowTopic;
                settings[mapping + "ConnectorName"] = item.Formal;
                settings[mapping + "ShadowConnectorName"] = item.Shadow;
                settings[mapping + "SchemaVersion"] = "1";
                settings[mapping + "SourceDatabaseName"] = KindDatabase;
                settings[mapping + "WorkerClientId"] = "cdc-worker-fullnet-worker";
                settings[mapping + "ConsumerGroupId"] = consumer;
            }
            settings["Identity:AccessTokenMinutes"] = "60";
            settings["Workflow:RecoveryWorker:PollMilliseconds"] = "100";
            settings["Workflow:RecoveryWorker:ScanIntervalSeconds"] = "1";
        }
        const string projectionGroup = "fullnet.kind.dlq";
        settings["Messaging:Kafka:DeadLetterProjectionGroupId"] = projectionGroup;
        var kafka = CdcDebeziumE2ESupport.CreateKafkaOptions(pipeline, "fullnet.kind.observer");
        kafka.RetryStages = ["1s", "2s", "3s"];
        for (var i = 0; i < kafka.RetryStages.Length; i++) settings[$"Messaging:Kafka:RetryStages:{i}"] = kafka.RetryStages[i];
        using var broker = new AdminClientBuilder(kafka.BuildClientConfig()).Build();
        // 完整 Worker 在启动时即订阅所有登记流。预建协作流的空 Topic 不授予其 CDC 发布权。
        var workflow = WorkflowCollaborationKafkaRegistration.Streams.Select(stream => stream.Topic).ToArray();
        var groups = new Dictionary<string, HashSet<TopicPartition>>(StringComparer.Ordinal)
        {
            [Group] = ConsumerPartitions([Topic]),
            [WorkflowCollaborationKafkaRegistration.Consumer] = ConsumerPartitions(workflow),
            [projectionGroup] = workflow.Append(Topic).Select(topic => new TopicPartition(KafkaTopicNames.GetDeadLetterTopic(topic), 0)).ToHashSet()
        };
        var topics = groups.Values.SelectMany(partitions => partitions).Select(partition => partition.Topic)
            .Concat(streams.Select(item => item.ShadowTopic)).Distinct(StringComparer.Ordinal).ToArray();
        await broker.CreateTopicsAsync(topics
            .Select(topic => new TopicSpecification
            {
                Name = topic,
                NumPartitions = 1,
                ReplicationFactor = failoverBroker ? (short)3 : (short)1,
                Configs = failoverBroker ? new Dictionary<string, string>
                {
                    ["min.insync.replicas"] = "2", ["unclean.leader.election.enable"] = "false"
                } : new Dictionary<string, string>()
            }));
        Step(database, $"provisioned {topics.Length} topics before Worker startup");

        HashSet<TopicPartition> ConsumerPartitions(IEnumerable<string> names) => names
            .SelectMany(topic => kafka.RetryStages.Select(stage => KafkaTopicNames.GetRetryTopic(topic, stage)).Prepend(topic))
            .Select(topic => new TopicPartition(topic, 0)).ToHashSet();
        foreach (var item in streams)
        foreach (var formal in new[] { true, false })
        {
            var connector = formal ? item.Formal : item.Shadow;
            var config = await MessagingCutoverRollbackDebeziumTests.ConnectorAsync(database, pipeline, formal);
            // 通用模板取共享夹具的 root 密码，独享 MySQL 必须绑定本轮随机密码。
            if (!sqlServer) config["database.password"] = password;
            if (failoverBroker)
            {
                config["schema.history.internal.kafka.topic.replication.factor"] = "3";
                config["producer.override.acks"] = "all";
            }
            config["schema.history.internal.kafka.topic"] += "." + connector;
            var isolated = new Dictionary<string, string>(CdcDebeziumConnectorTestSupport.CreateIsolatedConnectorConfig(connector, config), StringComparer.Ordinal);
            ConfigureDedicatedStream(isolated, database.Provider, KindDatabase, item.EventType, 1, formal ? item.Topic : item.ShadowTopic, formal);
            await connect.RegisterConnectorAsync(connector, isolated);
            Assert.IsTrue(await connect.WaitForConnectorHealthyAsync(connector, TimeSpan.FromSeconds(120)));
        }
        foreach (var item in streams)
        foreach (var connector in new[] { item.Formal, item.Shadow })
            Assert.IsTrue(await connect.WaitForConnectorHealthyAsync(connector, TimeSpan.FromSeconds(120)), connector);
        Step(database, $"{streams.Length * 2} connectors healthy; starting kind");
        // 数据库凭据只经子进程标准输入传递。协议仅返回本机转发端口，禁止连接当前 kubectl 上下文。
        var start = new ProcessStartInfo("pwsh")
        {
            WorkingDirectory = root, UseShellExecute = false, CreateNoWindow = true,
            RedirectStandardInput = true, RedirectStandardOutput = true
        };
        start.ArgumentList.Add("-NoProfile");
        start.ArgumentList.Add("-File");
        start.ArgumentList.Add(Path.Combine(root, "scripts/testing/messaging-kind-window.ps1"));
        using var cluster = Process.Start(start) ?? throw new InvalidOperationException("kind 夹具启动失败");
        try
        {
            await cluster.StandardInput.WriteLineAsync(JsonSerializer.Serialize(new
            {
                sql = databaseId, brokers = pipeline.KafkaContainers, connect = pipeline.ConnectContainerId,
                provider = database.Provider.ToString(), password, settings,
                shadowEvents = streams.Select(item => item.EventType).ToArray(), replaceWorker
            }));
            // 两库均为本用例独享实例，直接核对数据库累计计数，防止业务重试掩盖死锁。
            Task<long> DeadlocksAsync() => connection.QuerySingleAsync<long>(sqlServer
                ? "SELECT cntr_value FROM sys.dm_os_performance_counters WHERE counter_name='Number of Deadlocks/sec' AND instance_name='_Total'"
                : "SELECT `COUNT` FROM information_schema.INNODB_METRICS WHERE NAME='lock_deadlocks' AND STATUS='enabled'");
            var initialDeadlocks = await DeadlocksAsync();
            if (fourStreams)
            {
                await VerifyFourWorkflowStreamsAsync(database, connection, bootstrap, pipeline, connect, broker,
                    streams, groups, kafka.RetryStages, projectionGroup, cluster, ReceiveAsync, Client, LoginAsync, soak,
                    replaceWorker, failoverBroker);
            }
            else
            {
                await VerifySingleStreamAsync();
            }
            var deadlocks = await DeadlocksAsync();
            Step(database, $"database deadlocks {initialDeadlocks}->{deadlocks}");
            Assert.AreEqual(initialDeadlocks, deadlocks, "多 Worker 业务投递期间发生数据库死锁");
            await cluster.StandardInput.WriteLineAsync("complete");

            async Task VerifySingleStreamAsync()
            {
                var ports = await ReceiveAsync("resident");
                using var clientA = Client(ports[0]);
                using var clientB = Client(ports[1]);
                using var business = Client(ports[1]);
                await LoginAsync(clientA);
                await LoginAsync(clientB);
                Guid version = default;
                Guid tenantId = default;
                if (exerciseWorkflow)
                {
                    var member = await WorkflowScenario.InviteKafkaMemberAsync(bootstrap, clientA, business, externalHost: true, combinations: false);
                    business.DefaultRequestHeaders.Authorization = null;
                    var token = await IntegrationTestAuthHelper.LoginAsHostUserAsync(business, member.MemberName);
                    business.DefaultRequestHeaders.Authorization = new("Bearer", await IntegrationTestTenantContextHelper.SwitchToTenantAsync(business, token, member.TenantId));
                    version = await WorkflowScenario.PublishKafkaWorkflowAsync(clientA, business, member.TenantId, member.MemberId, name, soak);
                    Step(database, $"published workflow {version}");
                }
                else
                {
                    var token = await FullNetApiFactoryLogin.LoginAsHostAdminAsync(business, default);
                    var tenant = await FullNetApiFactoryLogin.EnterAcmeTenantAsync(business, token, default);
                    business.DefaultRequestHeaders.Authorization = new("Bearer", tenant.AccessToken);
                    tenantId = tenant.TenantId;
                }
                await CheckResidentsAsync(EventDeliveryOwner.LegacyPolling);
                await WaitAsync(async () =>
                {
                    var observed = (await broker.DescribeConsumerGroupsAsync(groups.Keys)).ConsumerGroupDescriptions;
                    return observed.Count == groups.Count && observed.All(group =>
                    {
                        var assigned = group.Members.SelectMany(member => member.Assignment.TopicPartitions).ToArray();
                        var expected = groups[group.GroupId];
                        return group.State == ConsumerGroupState.Stable && group.Members.Count == 2 &&
                            expected.SetEquals(assigned) && assigned.Length == expected.Count;
                    });
                }, "两个 Worker 的组织、协作、死信投影分区分配");
                foreach (var group in groups)
                    Step(database, $"stable {group.Key}: 2 members, {group.Value.Count} partitions");
                Step(database, "two closed APIs and two assigned Workers; starting shadow capture");
                await PostAsync<ShadowCaptureResponse>(clientB, "/api/v1/messaging/delivery/shadow-captures/",
                    new StartShadowCaptureRequest(Guid.CreateVersion7(), null, eventType, 1, 1, 300, "kind window shadow"));
                await WriteAsync("legacy");
                await WaitAsync(async () => await connection.ExecuteScalarAsync<int>("SELECT COUNT(*) FROM fn_messaging_shadow_capture WHERE State='closed'") == 1, "影子采集完成");
                var sample = await connection.QuerySingleAsync<Guid>("SELECT Id FROM fn_messaging_shadow_event WHERE MessageType=@EventType", new { EventType = eventType });
                Assert.IsNotNull(await CdcDebeziumE2ESupport.TryConsumeShadowEventAsync(pipeline, shadowTopic, sample, TimeSpan.FromSeconds(120)));
                var proof = await PostAsync<CutoverEvidenceResponse>(clientB, "/api/v1/messaging/delivery/cutover-evidence",
                    new VerifyCutoverRequest(eventType, 1, "kind real connector proof"));
                const string cutoverPath = "/api/v1/messaging/delivery/cutover";
                using (var denied = await clientB.PostAsJsonAsync(cutoverPath, ChangeOwner(EventDeliveryOwner.CdcKafka)))
                {
                    Assert.AreEqual(HttpStatusCode.UnprocessableEntity, denied.StatusCode);
                    using var problem = JsonDocument.Parse(await denied.Content.ReadAsStringAsync());
                    Assert.AreEqual(MessagingErrorCodes.CutoverPreconditionFailed, problem.RootElement.GetProperty("code").GetString());
                }
                Step(database, $"proof for {sample}; resident rejected HTTP 422");
                await cluster.StandardInput.WriteLineAsync("open");
                using (var window = Client((await ReceiveAsync("window")).Single()))
                {
                    await LoginAsync(window);
                    await AssertDeliveryStatusAsync(window, true, EventDeliveryOwner.LegacyPolling, eventType);
                    await CheckResidentsAsync(EventDeliveryOwner.LegacyPolling);
                    Assert.IsTrue(DateTimeOffset.UtcNow < proof.ExpiresAtUtc);
                    var result = await PostAsync<DeliveryCutoverResponse>(window, cutoverPath, ChangeOwner(EventDeliveryOwner.CdcKafka));
                    Assert.IsTrue(result.OwnershipPersisted);
                    Assert.AreEqual(sample, result.CutoffEventId);
                    Step(database, $"window HTTP 200 persisted CdcKafka; proof age {(DateTimeOffset.UtcNow - proof.VerifiedAtUtc).TotalSeconds:F2}s");
                }
                await cluster.StandardInput.WriteLineAsync("close");
                await ReceiveAsync("closed");
                await CheckResidentsAsync(EventDeliveryOwner.CdcKafka);
                var json = await connection.QuerySingleAsync<string>("SELECT CdcKafkaBindingJson FROM fn_messaging_stream_ownership WHERE MessageType=@EventType AND SchemaVersion=1", new { EventType = eventType });
                Assert.IsTrue(CdcKafkaDeliveryBinding.TryParse(json, out var binding));
                Assert.AreEqual(name, binding!.ConnectorName);
                Assert.AreEqual(topicName, binding.TopicName);
                Assert.AreEqual((await broker.DescribeClusterAsync()).ClusterId, binding.KafkaClusterId);
                var id = await DeliverAsync("cdc");
                if (exerciseWorkflow)
                {
                    id = await DeliverAsync("fault");
                    id = await DeliverAsync("cancel");
                    if (soak)
                    {
                        // 从正常业务重新开始计时，排除建库、切流、故障注入及回退时间。
                        var elapsed = Stopwatch.StartNew();
                        var samples = new List<double>();
                        do
                        {
                            var started = elapsed.Elapsed;
                            id = await DeliverAsync(samples.Count % 2 == 0 ? "approve" : "cancel");
                            samples.Add((elapsed.Elapsed - started).TotalMilliseconds);
                            if (elapsed.Elapsed >= TimeSpan.FromMinutes(30)) break;
                            await Task.Delay(TimeSpan.FromSeconds(30));
                        } while (true);
                        samples.Sort();
                        double Percentile(double fraction) => samples[(int)Math.Ceiling(samples.Count * fraction) - 1];
                        Step(database, $"soak seconds={elapsed.Elapsed.TotalSeconds:F1} workflows={samples.Count} ms p50={Percentile(.50):F0} p95={Percentile(.95):F0} p99={Percentile(.99):F0}");
                    }
                    Assert.AreEqual(1, await connection.ExecuteScalarAsync<int>("SELECT COUNT(*) FROM fn_messaging_dead_letter"));
                    Assert.AreEqual(1, await connection.ExecuteScalarAsync<int>("SELECT COUNT(*) FROM fn_messaging_dead_letter WHERE ReplayedAtUtc IS NOT NULL"));
                }
                var rollback = await PostAsync<DeliveryRollbackResponse>(clientA, "/api/v1/messaging/delivery/rollback", ChangeOwner(EventDeliveryOwner.LegacyPolling));
                Assert.IsTrue(rollback.OwnershipPersisted);
                Assert.AreEqual(id, rollback.RollbackBoundaryEventId);
                var operation = await clientB.GetFromJsonAsync<RollbackOperationResponse>($"/api/v1/messaging/delivery/rollback-operations?eventType={eventType}&schemaVersion=1");
                Assert.AreEqual(EventDeliveryRollbackPhase.Completed, operation!.Phase);
                Assert.IsTrue(await connect.IsConnectorPausedAsync(name));
                await CheckResidentsAsync(EventDeliveryOwner.LegacyPolling);
                var end = await EndAsync();
                await WriteAsync("legacy-after");
                Assert.AreEqual(end, await EndAsync());
                Assert.IsTrue(await connect.IsConnectorPausedAsync(name));
                Assert.AreEqual(0, await connection.ExecuteScalarAsync<int>("SELECT COUNT(*) FROM fn_messaging_stream_ownership WHERE CurrentOwner<>0 OR RollbackState<>0"));
                var audits = await connection.ExecuteScalarAsync<int>("SELECT COUNT(*) FROM fn_messaging_domain_audit WHERE ActorUserId IN (SELECT Id FROM fn_identity_user WHERE TenantId IS NULL AND NormalizedUsername='ADMIN')");
                Assert.IsTrue(audits > 0);
                Step(database, $"rollback HTTP 200 Completed {rollback.RollbackBoundaryEventId}; LegacyPolling; fence cleared; connector paused; Kafka end {end}; admin audits {audits}");
                async Task<Guid> LatestAsync() => await connection.QuerySingleAsync<Guid>(sqlServer
                    ? "SELECT TOP 1 Id FROM fn_messaging_outbox_event WHERE MessageType=@eventType ORDER BY OccurredAtUtc DESC, Id DESC"
                    : "SELECT Id FROM fn_messaging_outbox_event WHERE MessageType=@eventType ORDER BY OccurredAtUtc DESC, Id DESC LIMIT 1", new { eventType });

                async Task<Guid> DeliverAsync(string phase)
                {
                    var before = await EndAsync();
                    await WriteAsync(phase);
                    var message = await LatestAsync();
                    await WaitAsync(async () => await EndAsync() == before + 1 && await OffsetAsync() == before + 1, "正式 Topic 和消费组提交");
                    Assert.AreEqual(1, await connection.ExecuteScalarAsync<int>("SELECT COUNT(*) FROM fn_messaging_inbox_message WHERE ConsumerName=@consumer AND MessageId=@message AND Status='processed'", new { consumer, message }));
                    Assert.AreEqual(before + 1, await connection.ExecuteScalarAsync<long>("SELECT COUNT(*) FROM fn_messaging_outbox_event WHERE MessageType=@eventType", new { eventType }));
                    Step(database, $"{phase} cluster {binding.KafkaClusterId}; {message} Inbox processed once; Kafka {before}->{before + 1}, committed {await OffsetAsync()}");
                    return message;
                }

                async Task WriteAsync(string phase)
                {
                    if (exerciseWorkflow)
                    {
                        var key = Guid.NewGuid().ToString("N");
                        Task<JsonElement> StartAsync() => WorkflowScenario.StartKafkaWorkflowAsync(clientA, version, key);
                        var started = phase == "fault"
                            ? await InjectAndRecoverAsync(database, connection, clientB, broker, topicName, consumer, projectionGroup, kafka.RetryStages, StartAsync, LatestAsync)
                            : await StartAsync();
                        await WorkflowScenario.FinishKafkaWorkflowAsync(connection, clientA, business, started, key, phase == "cancel");
                        Step(database, $"{phase} source {started.GetProperty("id").GetGuid()} both instances terminal");
                        return;
                    }
                    var unit = await FullNetApiFactoryOrganization.CreateUnitAsync(business, business.DefaultRequestHeaders.Authorization!.Parameter!, "kind-" + Guid.NewGuid().ToString("N"), phase, default);
                    await WaitAsync(() => OrganizationUnitCdcKafkaEndToEndSupport.ProjectionExistsAsync(database, tenantId, unit.Id, unit.Name), phase);
                    Step(database, $"{phase} projection {unit.Id}");
                }
                async Task CheckResidentsAsync(EventDeliveryOwner owner)
                {
                    await AssertDeliveryStatusAsync(clientA, false, owner, eventType);
                    await AssertDeliveryStatusAsync(clientB, false, owner, eventType);
                }
            }
        }
        finally
        {
            cluster.StandardInput.Close();
            await cluster.WaitForExitAsync().WaitAsync(TimeSpan.FromMinutes(3));
        }
        Assert.AreEqual(0, cluster.ExitCode);
        foreach (var item in streams)
        {
            await connect.DeleteConnectorAsync(item.Formal);
            await connect.DeleteConnectorAsync(item.Shadow);
        }
        Step(database, $"kind removed and {streams.Length * 2} connectors deleted");

        async Task<string[]> ReceiveAsync(string phase)
        {
            while (await cluster.StandardOutput.ReadLineAsync().WaitAsync(TimeSpan.FromMinutes(5)) is { } line)
            {
                if (line.StartsWith(phase + " ", StringComparison.Ordinal)) return line.Split(' ')[1..];
            }
            throw new InvalidOperationException($"kind 未完成 {phase}，检查本轮 kind.log");
        }
        static HttpClient Client(string port)
        {
            var client = new HttpClient(new HttpClientHandler { AllowAutoRedirect = false })
            {
                BaseAddress = new Uri($"http://127.0.0.1:{ushort.Parse(port, System.Globalization.CultureInfo.InvariantCulture)}/"),
                Timeout = TimeSpan.FromMinutes(8)
            };
            client.DefaultRequestHeaders.Host = "localhost";
            return client;
        }
        static async Task LoginAsync(HttpClient client) => client.DefaultRequestHeaders.Authorization =
            new("Bearer", await FullNetApiFactoryLogin.LoginAsHostAdminAsync(client, default));
        async Task<long> EndAsync() => (await broker.ListOffsetsAsync([new TopicPartitionOffsetSpec { TopicPartition = new(topicName, 0), OffsetSpec = OffsetSpec.Latest() }])).ResultInfos.Single().TopicPartitionOffsetError.Offset.Value;
        async Task<long> OffsetAsync() => (await broker.ListConsumerGroupOffsetsAsync([new ConsumerGroupTopicPartitions(consumer, [new TopicPartition(topicName, 0)])])).Single().Partitions.Single().Offset.Value;
    }

    /// <summary>只干预独享库的收件写入，必须由真实订阅链生成死信，解除故障前禁止启动目标。</summary>
    private async Task<JsonElement> InjectAndRecoverAsync(DatabaseOptions database, DbConnection db,
        HttpClient api, IAdminClient broker, string topic, string consumer, string projectionGroup,
        string[] stages, Func<Task<JsonElement>> start, Func<Task<Guid>> latest, string? controlKind = null)
    {
        var sqlServer = database.Provider == DatabaseProvider.SqlServer;
        var dlq = KafkaTopicNames.GetDeadLetterTopic(topic);
        var message = Guid.Empty;
        Guid deadLetter;
        JsonElement started;
        var fault = sqlServer
            ? "CREATE TRIGGER dbo.fn_kind_fail_delivery ON dbo.fn_workflow_collaboration_delivery AFTER INSERT AS THROW 51001, 'Isolated delivery failure', 1"
            : "CREATE TRIGGER fn_kind_fail_delivery BEFORE INSERT ON fn_workflow_collaboration_delivery FOR EACH ROW SIGNAL SQLSTATE '45000' SET MESSAGE_TEXT='Isolated delivery failure'";
        if (controlKind is not null)
        {
            Assert.IsTrue(controlKind is "created" or "completed" or "cancelled");
            fault = sqlServer
                ? $"CREATE TRIGGER dbo.fn_kind_fail_delivery ON dbo.fn_workflow_collaboration_control AFTER UPDATE AS IF EXISTS (SELECT 1 FROM inserted WHERE KindKey='{controlKind}' AND StatusKey='received') THROW 51001, 'Isolated delivery failure', 1"
                : $"CREATE TRIGGER fn_kind_fail_delivery BEFORE UPDATE ON fn_workflow_collaboration_control FOR EACH ROW BEGIN IF NEW.KindKey='{controlKind}' AND NEW.StatusKey='received' THEN SIGNAL SQLSTATE '45000' SET MESSAGE_TEXT='Isolated delivery failure'; END IF; END";
        }
        await db.ExecuteAsync(fault);
        try
        {
            started = await start();
            var instance = started.GetProperty("id").GetGuid();
            message = await latest();
            Step(database, $"fault active for {message} source {instance}");
            var call = await db.QuerySingleAsync<Guid>("SELECT Id FROM fn_workflow_collaboration_call WHERE InstanceId=@instance", new { instance });
            await WaitAsync(async () => await db.ExecuteScalarAsync<int>(
                "SELECT COUNT(*) FROM fn_messaging_dead_letter WHERE MessageId=@message AND ConsumerName=@consumer AND DlqTopic=@dlq AND ReplayedAtUtc IS NULL",
                new { message, consumer, dlq }) == 1, "Workflow 死信持久化");
            deadLetter = await db.QuerySingleAsync<Guid>("SELECT Id FROM fn_messaging_dead_letter WHERE MessageId=@message AND DlqPartition=0 AND DlqOffset=0", new { message });
            if (controlKind is null)
            {
                Assert.AreEqual(0, await db.ExecuteScalarAsync<int>("SELECT COUNT(*) FROM fn_workflow_collaboration_delivery WHERE CallId=@call", new { call }));
                Assert.AreEqual(0, await db.ExecuteScalarAsync<int>("SELECT COUNT(*) FROM fn_workflow_collaboration_origin WHERE CallId=@call", new { call }));
            }
            else
            {
                Assert.AreEqual("published", await db.QuerySingleAsync<string>("SELECT StatusKey FROM fn_workflow_collaboration_control WHERE CallId=@call AND KindKey=@controlKind AND EnvelopeMessageId IS NULL", new { call, controlKind }));
            }
            Assert.AreEqual(0, await db.ExecuteScalarAsync<int>("SELECT COUNT(*) FROM fn_messaging_inbox_message WHERE MessageId=@message AND Status='processed'", new { message }));
            foreach (var name in stages.Select(stage => KafkaTopicNames.GetRetryTopic(topic, stage)).Append(dlq))
            {
                var partition = new TopicPartition(name, 0);
                var group = name == dlq ? projectionGroup : consumer;
                var end = (await broker.ListOffsetsAsync([new TopicPartitionOffsetSpec { TopicPartition = partition, OffsetSpec = OffsetSpec.Latest() }])).ResultInfos.Single().TopicPartitionOffsetError.Offset.Value;
                Assert.AreEqual(1L, end, name);
                await WaitAsync(async () => (await broker.ListConsumerGroupOffsetsAsync([new ConsumerGroupTopicPartitions(group, [partition])])).Single().Partitions.Single().Offset.Value == end, name);
                Step(database, $"{name} end=1 committed=1");
            }
        }
        finally
        {
            await db.ExecuteAsync(sqlServer ? "DROP TRIGGER dbo.fn_kind_fail_delivery" : "DROP TRIGGER fn_kind_fail_delivery");
        }

        var path = $"/api/v1/messaging/kafka/dead-letters/{deadLetter}/replay";
        foreach (var expected in new[] { "processed", "already_processed" })
        {
            var result = await PostAsync<RecoverDeadLetterResponse>(api, path, new RecoverDeadLetterRequest("kind workflow delivery recovery"));
            Assert.AreEqual(deadLetter, result.Id);
            Assert.AreEqual(expected, result.Outcome);
            Step(database, $"DLQ {deadLetter} replay {result.Outcome}");
        }
        Assert.AreEqual(1, await db.ExecuteScalarAsync<int>(controlKind is null
            ? "SELECT COUNT(*) FROM fn_workflow_collaboration_delivery WHERE EnvelopeMessageId=@message"
            : "SELECT COUNT(*) FROM fn_workflow_collaboration_control WHERE EnvelopeMessageId=@message AND KindKey=@controlKind",
            new { message, controlKind }));
        return started;
    }
}
