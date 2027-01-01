using System.Data.Common;
using System.Diagnostics;
using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Confluent.Kafka;
using Confluent.Kafka.Admin;
using Dapper;
using Full.NET.Data.Abstractions;
using Full.NET.IntegrationTests.Api;
using Full.NET.Messaging.Abstractions;
using Full.NET.Messaging.Kafka;
using Full.NET.Modules.Messaging.Contracts;
using WorkflowScenario = Full.NET.IntegrationTests.Workflow.WorkflowCollaborationRequestApiTests;

namespace Full.NET.IntegrationTests.Messaging;

public sealed partial class MessagingMultiProcessRecoveryTests
{
    /// <summary>在单一业务库与 Broker 内顺序采集影子证据，随后保持四条独立发布链同时工作。</summary>
    private async Task VerifyFourWorkflowStreamsAsync(DatabaseOptions database, DbConnection db, FullNetApiFactory bootstrap,
        CdcDebeziumPipelineEnvironment pipeline, KafkaConnectAdminClient connect, IAdminClient broker,
        KindStream[] streams, Dictionary<string, HashSet<TopicPartition>> groups, string[] retryStages, string projection,
        Process cluster, Func<string, Task<string[]>> receive, Func<string, HttpClient> client, Func<HttpClient, Task> login,
        bool soak, bool replaceWorker, bool failoverBroker)
    {
        const string consumer = "fullnet.workflow.collaboration";
        const string cutoverPath = "/api/v1/messaging/delivery/cutover";
        var active = new HashSet<KindStream>();
        var member = (TenantId: Guid.Empty, MemberId: Guid.Empty, MemberName: "");
        var version = Guid.Empty;
        var ports = await receive("resident");
        var clusterId = (await broker.DescribeClusterAsync()).ClusterId;

        for (var i = 0; i < streams.Length; i++)
        {
            var stream = streams[i];
            if (i > 0)
            {
                await cluster.StandardInput.WriteLineAsync("shadow " + stream.EventType);
                ports = await receive("resident");
            }
            using var source = client(ports[0]);
            using var admin = client(ports[1]);
            using var target = client(ports[1]);
            await login(source);
            await login(admin);
            if (i == 0)
                member = await WorkflowScenario.InviteKafkaMemberAsync(bootstrap, source, target, externalHost: true, combinations: false);
            await LoginTargetAsync(target);
            if (i == 0)
                version = await WorkflowScenario.PublishKafkaWorkflowAsync(source, target, member.TenantId, member.MemberId, stream.Formal, soak);
            await WaitForWorkersAsync();
            await CheckOwnersAsync(source, admin);
            await PostAsync<ShadowCaptureResponse>(admin, "/api/v1/messaging/delivery/shadow-captures/",
                new StartShadowCaptureRequest(Guid.CreateVersion7(), null, stream.EventType, 1, 1, 300, "kind four stream shadow"));
            await RunAsync(source, admin, target, cancel: i == 3);
            await WaitAsync(async () => await db.ExecuteScalarAsync<int>(
                "SELECT COUNT(*) FROM fn_messaging_shadow_capture WHERE State='closed' AND MessageType=@EventType", stream) == 1,
                stream.Topic + " 影子采集完成");
            var sample = await db.QuerySingleAsync<Guid>("SELECT Id FROM fn_messaging_shadow_event WHERE MessageType=@EventType", stream);
            Assert.IsNotNull(await CdcDebeziumE2ESupport.TryConsumeShadowEventAsync(pipeline, stream.ShadowTopic, sample, TimeSpan.FromSeconds(120)));
            var proof = await PostAsync<CutoverEvidenceResponse>(admin, "/api/v1/messaging/delivery/cutover-evidence",
                new VerifyCutoverRequest(stream.EventType, 1, "kind four stream evidence"));
            var change = new ChangeDeliveryOwnerRequest(stream.EventType, 1, EventDeliveryOwner.CdcKafka, "kind workflow cutover");
            using (var denied = await admin.PostAsJsonAsync(cutoverPath, change))
            {
                Assert.AreEqual(HttpStatusCode.UnprocessableEntity, denied.StatusCode);
                using var problem = JsonDocument.Parse(await denied.Content.ReadAsStringAsync());
                Assert.AreEqual(MessagingErrorCodes.CutoverPreconditionFailed, problem.RootElement.GetProperty("code").GetString());
            }
            await cluster.StandardInput.WriteLineAsync("open");
            using (var window = client((await receive("window")).Single()))
            {
                await login(window);
                await AssertDeliveryStatusAsync(window, true, EventDeliveryOwner.LegacyPolling, stream.EventType);
                Assert.IsTrue(DateTimeOffset.UtcNow < proof.ExpiresAtUtc);
                var result = await PostAsync<DeliveryCutoverResponse>(window, cutoverPath, change);
                Assert.IsTrue(result.OwnershipPersisted);
                Assert.AreEqual(sample, result.CutoffEventId);
            }
            await cluster.StandardInput.WriteLineAsync("close");
            await receive("closed");
            active.Add(stream);
            await CheckOwnersAsync(source, admin);
            var json = await db.QuerySingleAsync<string>(
                "SELECT CdcKafkaBindingJson FROM fn_messaging_stream_ownership WHERE MessageType=@EventType AND SchemaVersion=1", stream);
            Assert.IsTrue(CdcKafkaDeliveryBinding.TryParse(json, out var binding));
            Assert.AreEqual(stream.Formal, binding!.ConnectorName);
            Assert.AreEqual(stream.Topic, binding.TopicName);
            Assert.AreEqual(clusterId, binding.KafkaClusterId);
            Step(database, $"{stream.Topic} cutover {sample:D}; closed resident rejected 422; window deleted");
        }

        using var residentSource = client(ports[0]);
        using var residentAdmin = client(ports[1]);
        using var residentTarget = client(ports[1]);
        await login(residentSource);
        await login(residentAdmin);
        await LoginTargetAsync(residentTarget);
        var expectedDeadLetters = replaceWorker || failoverBroker ? 0 : streams.Length;
        using var recoveredObserver = failoverBroker ? await VerifyBrokerFailoverAsync() : null;
        if (replaceWorker)
        {
            await WaitForWorkersAsync();
            await RunApprovalAndCancellationAsync();
            var switchover = Stopwatch.StartNew();
            await cluster.StandardInput.WriteLineAsync("worker-down");
            var survivor = Guid.Parse((await receive("worker-survivor")).Single());
            await WaitForWorkersAsync(1);
            Step(database, $"single Worker {survivor:D} owns all partitions after {switchover.Elapsed.TotalSeconds:F2}s");
            await CheckOwnersAsync(residentSource, residentAdmin);
            await RunApprovalAndCancellationAsync();
            await cluster.StandardInput.WriteLineAsync("worker-up");
            var replacement = Guid.Parse((await receive("worker-replacement")).Single());
            Assert.AreNotEqual(survivor, replacement);
            await WaitForWorkersAsync();
            Step(database, $"replacement Worker {replacement:D} joined, survivor {survivor:D} retained");
            await RunApprovalAndCancellationAsync();
        }
        else if (!failoverBroker)
        {
            foreach (var stream in streams)
                await RunAsync(residentSource, residentAdmin, residentTarget, cancel: stream == streams[3], fault: stream);
            Assert.AreEqual(expectedDeadLetters, await db.ExecuteScalarAsync<int>("SELECT COUNT(*) FROM fn_messaging_dead_letter WHERE ReplayedAtUtc IS NOT NULL"));
        }
        Assert.AreEqual(expectedDeadLetters, await db.ExecuteScalarAsync<int>("SELECT COUNT(*) FROM fn_messaging_dead_letter"));
        if (soak)
        {
            var elapsed = Stopwatch.StartNew();
            var samples = new List<double>();
            while (true)
            {
                var started = elapsed.Elapsed;
                await RunAsync(residentSource, residentAdmin, residentTarget, cancel: samples.Count % 2 == 1);
                samples.Add((elapsed.Elapsed - started).TotalMilliseconds);
                if (elapsed.Elapsed >= TimeSpan.FromMinutes(30)) break;
                await Task.Delay(TimeSpan.FromSeconds(30));
            }
            samples.Sort();
            double Percentile(double fraction) => samples[(int)Math.Ceiling(samples.Count * fraction) - 1];
            Step(database, $"four-stream soak seconds={elapsed.Elapsed.TotalSeconds:F1} workflows={samples.Count} ms p50={Percentile(.50):F0} p95={Percentile(.95):F0} p99={Percentile(.99):F0}");
        }
        Assert.AreEqual(expectedDeadLetters, await db.ExecuteScalarAsync<int>("SELECT COUNT(*) FROM fn_messaging_dead_letter"), "持续交付期间不得新增死信");

        // 回退期间继续交付审批和取消，要求未回退的链路仍承接各自事件。
        foreach (var stream in streams)
        {
            var message = await LatestAsync(stream);
            var response = await PostAsync<DeliveryRollbackResponse>(residentSource, "/api/v1/messaging/delivery/rollback",
                new ChangeDeliveryOwnerRequest(stream.EventType, 1, EventDeliveryOwner.LegacyPolling, "kind workflow rollback"));
            Assert.IsTrue(response.OwnershipPersisted);
            Assert.AreEqual(message, response.RollbackBoundaryEventId);
            var operation = await residentAdmin.GetFromJsonAsync<RollbackOperationResponse>(
                $"/api/v1/messaging/delivery/rollback-operations?eventType={stream.EventType}&schemaVersion=1");
            Assert.AreEqual(EventDeliveryRollbackPhase.Completed, operation!.Phase);
            Assert.IsTrue(await connect.IsConnectorPausedAsync(stream.Formal));
            active.Remove(stream);
            foreach (var remaining in active)
                Assert.IsTrue(await connect.WaitForConnectorHealthyAsync(remaining.Formal, TimeSpan.FromSeconds(30)), remaining.Topic);
            await CheckOwnersAsync(residentSource, residentAdmin);
            Step(database, $"{stream.Topic} rollback Completed boundary={message:D} end={await ReadEndAsync(stream, recoveredObserver)}");
            await RunApprovalAndCancellationAsync(recoveredObserver);
        }
        Assert.AreEqual(0, await db.ExecuteScalarAsync<int>("SELECT COUNT(*) FROM fn_messaging_stream_ownership WHERE CurrentOwner<>0 OR RollbackState<>0"));
        foreach (var stream in streams)
            Assert.IsTrue(await connect.IsConnectorPausedAsync(stream.Formal), stream.Topic);
        Assert.AreEqual(expectedDeadLetters, await db.ExecuteScalarAsync<int>("SELECT COUNT(*) FROM fn_messaging_dead_letter"));

        async Task<IAdminClient> VerifyBrokerFailoverAsync()
        {
            var topology = await broker.DescribeClusterAsync(new() { RequestTimeout = TimeSpan.FromSeconds(10) });
            CollectionAssert.AreEquivalent(new[] { 1, 2, 3 }, topology.Nodes.Select(node => node.Id).ToArray());
            var topics = groups.Values.SelectMany(partitions => partitions).Select(partition => partition.Topic)
                .Concat(streams.Select(stream => stream.ShadowTopic)).Distinct(StringComparer.Ordinal).ToArray();
            var requested = streams[0].Topic;
            await WaitAsync(() => HasReplicas(broker, excluded: null), "三 Broker 正式、影子、重试和死信 Topic 同步");
            await RunApprovalAndCancellationAsync();
            var requestedPartition = broker.GetMetadata(requested, TimeSpan.FromSeconds(5)).Topics.Single().Partitions.Single();
            var leader = requestedPartition.Leader;
            Assert.IsTrue(leader is >= 1 and <= 3);
            var alias = leader == 1 ? "kafka" : $"kafka{leader}";
            var survivorBootstrap = pipeline.ObserverBootstrapServersExcluding(alias);
            var outage = Stopwatch.StartNew();
            Step(database, $"pausing Requested leader {leader} at end={await EndAsync(streams[0])}");
            await pipeline.ObservePausedBrokerAsync(alias, async () =>
            {
                // 从存活的监听器建立新观察连接，避免暂停前的 Admin 连接阻塞分配查询。
                using var observer = CreateObserver(survivorBootstrap, "fullnet.kind.failover-observer");
                await WaitAsync(() => HasReplicas(observer, leader), "原领导 Broker 暂停后保留两个同步副本");
                var elected = observer.GetMetadata(requested, TimeSpan.FromSeconds(5)).Topics.Single().Partitions.Single().Leader;
                Assert.AreNotEqual(leader, elected, "Requested 必须在旧领导者暂停时选出新领导者");
                Step(database, $"Requested elected Broker {elected} with ISR=2 after {outage.Elapsed.TotalSeconds:F2}s");
                await WaitForWorkersAsync(observer: observer);
                Step(database, "both Worker members hold all assignments with the previous leader paused");
                await CheckOwnersAsync(residentSource, residentAdmin);
                await RunApprovalAndCancellationAsync(observer);
                Assert.IsTrue(await HasReplicas(observer, leader), "业务完成时旧领导 Broker 仍须离开同步副本");
                Step(database, $"approval and cancellation delivered with Broker {leader} paused; Requested end={await EndAsync(streams[0], observer)}");
            });
            var recovery = Stopwatch.StartNew();
            var recoveryObserver = CreateObserver(survivorBootstrap, "fullnet.kind.recovery-observer");
            try
            {
                await WaitAsync(() => HasReplicas(recoveryObserver, excluded: null), "原 Broker 恢复后三个同步副本重新就绪");
                Assert.AreEqual(clusterId, (await recoveryObserver.DescribeClusterAsync()).ClusterId);
                await WaitForWorkersAsync(observer: recoveryObserver);
                Step(database, $"Broker {leader} ISR=3 recovered in {recovery.Elapsed.TotalSeconds:F2}s");
                await RunApprovalAndCancellationAsync(recoveryObserver);
                // 逐流回退继续使用已核验的恢复观察端，避免切回暂停前的连接。
                return recoveryObserver;
            }
            catch
            {
                recoveryObserver.Dispose();
                throw;
            }

            IAdminClient CreateObserver(string bootstrapServers, string clientId)
            {
                var config = CdcDebeziumE2ESupport.CreateKafkaOptions(pipeline, clientId).BuildClientConfig();
                config.BootstrapServers = bootstrapServers;
                config.SocketTimeoutMs = 5000;
                return new AdminClientBuilder(config).Build();
            }

            Task<bool> HasReplicas(IAdminClient observer, int? excluded)
            {
                try
                {
                    var metadata = observer.GetMetadata(TimeSpan.FromSeconds(5));
                    var found = metadata.Topics.Where(topic => topics.Contains(topic.Topic, StringComparer.Ordinal)).ToArray();
                    return Task.FromResult(found.Length == topics.Length && found.All(topic =>
                    {
                        if (topic.Error.IsError || topic.Partitions.Count != 1) return false;
                        var partition = topic.Partitions[0];
                        return !partition.Error.IsError && partition.Replicas.Order().SequenceEqual([1, 2, 3])
                            && partition.InSyncReplicas.Contains(partition.Leader)
                            && partition.InSyncReplicas.Order().SequenceEqual(Enumerable.Range(1, 3).Where(node => node != excluded));
                    }));
                }
                catch (KafkaException exception) when (IsBrokerTransition(exception))
                {
                    return Task.FromResult(false);
                }
            }
        }

        static bool IsBrokerTransition(KafkaException exception)
        {
            // Admin 批量操作把各消费组或分区的错误放在结果中，外层错误码不能区分故障原因。
            var errors = exception switch
            {
                DescribeConsumerGroupsException groups =>
                    groups.Results.ConsumerGroupDescriptions.Select(group => group.Error),
                ListConsumerGroupOffsetsException offsets =>
                    offsets.Results.SelectMany(group => group.Partitions.Select(partition => partition.Error).Prepend(group.Error)),
                ListOffsetsException offsets => offsets.Result.ResultInfos.Select(result => result.TopicPartitionOffsetError.Error),
                _ => new[] { exception.Error }
            };
            var failures = errors.Where(error => error.IsError).ToArray();
            if (failures.Length == 0 && exception is ListOffsetsException listOffsets)
                failures = [listOffsets.Result.Error];
            return failures.Length > 0 && failures.All(error => error.Code is ErrorCode.Local_TimedOut
                or ErrorCode.Local_Transport or ErrorCode.NetworkException or ErrorCode.RequestTimedOut
                or ErrorCode.GroupLoadInProgress or ErrorCode.GroupCoordinatorNotAvailable or ErrorCode.NotCoordinatorForGroup
                or ErrorCode.LeaderNotAvailable or ErrorCode.NotLeaderForPartition or ErrorCode.ReplicaNotAvailable);
        }

        async Task LoginTargetAsync(HttpClient target)
        {
            target.DefaultRequestHeaders.Authorization = null;
            var token = await IntegrationTestAuthHelper.LoginAsHostUserAsync(target, member.MemberName);
            target.DefaultRequestHeaders.Authorization = new("Bearer",
                await IntegrationTestTenantContextHelper.SwitchToTenantAsync(target, token, member.TenantId));
        }

        async Task WaitForWorkersAsync(int memberCount = 2, IAdminClient? observer = null)
        {
            await WaitAsync(async () =>
            {
                IReadOnlyCollection<ConsumerGroupDescription> states;
                try
                {
                    states = (await (observer ?? broker).DescribeConsumerGroupsAsync(groups.Keys,
                        new DescribeConsumerGroupsOptions { RequestTimeout = TimeSpan.FromSeconds(5) })).ConsumerGroupDescriptions;
                }
                catch (KafkaException exception) when (failoverBroker && IsBrokerTransition(exception))
                {
                    // Kafka 可能正转移组协调者；只有重新拿到完整分区分配后才继续。
                    return false;
                }
                return states.Count == groups.Count && states.All(state =>
                {
                    var assigned = state.Members.SelectMany(member => member.Assignment.TopicPartitions).ToArray();
                    return state.State == ConsumerGroupState.Stable && state.Members.Count == memberCount &&
                        assigned.Length == groups[state.GroupId].Count && groups[state.GroupId].SetEquals(assigned);
                });
            }, $"{memberCount} 个 Worker 的完整分区分配");
        }

        async Task RunApprovalAndCancellationAsync(IAdminClient? observer = null)
        {
            await RunAsync(residentSource, residentAdmin, residentTarget, cancel: false, observer: observer);
            await RunAsync(residentSource, residentAdmin, residentTarget, cancel: true, observer: observer);
        }

        async Task CheckOwnersAsync(HttpClient source, HttpClient admin)
        {
            foreach (var stream in streams)
            {
                var owner = active.Contains(stream) ? EventDeliveryOwner.CdcKafka : EventDeliveryOwner.LegacyPolling;
                await AssertDeliveryStatusAsync(source, false, owner, stream.EventType);
                await AssertDeliveryStatusAsync(admin, false, owner, stream.EventType);
            }
        }

        async Task RunAsync(HttpClient source, HttpClient admin, HttpClient target, bool cancel, KindStream? fault = null,
            IAdminClient? observer = null)
        {
            var before = new Dictionary<KindStream, long>();
            foreach (var stream in streams) before[stream] = await ReadEndAsync(stream, observer);
            var key = Guid.NewGuid().ToString("N");
            Task<JsonElement> StartAsync() => WorkflowScenario.StartKafkaWorkflowAsync(source, version, key);
            Task<JsonElement> InjectAsync(KindStream stream, Func<Task<JsonElement>> emit, string? kind = null) =>
                InjectAndRecoverAsync(database, db, admin, broker, stream.Topic, consumer, projection, retryStages, emit,
                    async () =>
                    {
                        await WaitAsync(async () => await EndAsync(stream) == before[stream] + 1, stream.Topic + " 故障信封发布");
                        return await LatestAsync(stream);
                    }, kind);
            var started = fault == streams[0] ? await InjectAsync(fault, StartAsync)
                : fault == streams[1] ? await InjectAsync(fault, StartAsync, "created") : await StartAsync();
            // 结果触发器先于业务动作安装，重放在等待两端终态之前完成。
            Func<Func<Task>, Task>? deliverResult = null;
            if (fault is not null && (fault == streams[2] || fault == streams[3]))
                deliverResult = async act =>
                {
                    await InjectAsync(fault, async () =>
                    {
                        await act();
                        return started;
                    }, cancel ? "cancelled" : "completed");
                };
            await WorkflowScenario.FinishKafkaWorkflowAsync(db, source, target, started, key, cancel, deliverResult);

            foreach (var stream in streams)
            {
                var emitted = stream != (cancel ? streams[2] : streams[3]);
                var next = before[stream] + (emitted && active.Contains(stream) ? 1 : 0);
                await WaitAsync(async () =>
                {
                    try { return await EndAsync(stream, observer) == next && (next == 0 || await OffsetAsync(stream, observer) == next); }
                    catch (KafkaException exception) when (failoverBroker && IsBrokerTransition(exception)) { return false; }
                }, stream.Topic + " 正式位点");
                Assert.AreEqual(next, await db.ExecuteScalarAsync<long>(
                    "SELECT COUNT(*) FROM fn_messaging_outbox_event WHERE MessageType=@EventType", stream));
                Assert.AreEqual(next, await db.ExecuteScalarAsync<long>(
                    "SELECT COUNT(*) FROM fn_messaging_inbox_message WHERE ConsumerName=@consumer AND MessageType=@EventType AND Status='processed'",
                    new { consumer, stream.EventType }));
                if (next > before[stream])
                {
                    var message = await LatestAsync(stream);
                    Assert.AreEqual(1, await db.ExecuteScalarAsync<int>(
                        "SELECT COUNT(*) FROM fn_messaging_inbox_message WHERE ConsumerName=@consumer AND MessageId=@message AND Status='processed'",
                        new { consumer, message }));
                    Step(database, $"{stream.Topic} {message:D} processed once; end={next}");
                }
            }
            Step(database, $"{(cancel ? "cancel" : "approve")} source {started.GetProperty("id").GetGuid():D} both instances terminal");
        }

        Task<Guid> LatestAsync(KindStream stream) => db.QuerySingleAsync<Guid>(database.Provider == DatabaseProvider.SqlServer
            ? "SELECT TOP 1 Id FROM fn_messaging_outbox_event WHERE MessageType=@EventType ORDER BY OccurredAtUtc DESC, Id DESC"
            : "SELECT Id FROM fn_messaging_outbox_event WHERE MessageType=@EventType ORDER BY OccurredAtUtc DESC, Id DESC LIMIT 1", stream);

        async Task<long> ReadEndAsync(KindStream stream, IAdminClient? observer)
        {
            if (!failoverBroker) return await EndAsync(stream, observer);
            long offset = -1;
            await WaitAsync(async () =>
            {
                try { offset = await EndAsync(stream, observer); return true; }
                catch (KafkaException exception) when (IsBrokerTransition(exception)) { return false; }
            }, stream.Topic + " 读取正式位点");
            return offset;
        }

        async Task<long> EndAsync(KindStream stream, IAdminClient? observer = null) => (await (observer ?? broker).ListOffsetsAsync(
            [new TopicPartitionOffsetSpec { TopicPartition = new(stream.Topic, 0), OffsetSpec = OffsetSpec.Latest() }]))
            .ResultInfos.Single().TopicPartitionOffsetError.Offset.Value;

        async Task<long> OffsetAsync(KindStream stream, IAdminClient? observer = null) => (await (observer ?? broker).ListConsumerGroupOffsetsAsync(
            [new ConsumerGroupTopicPartitions(consumer, [new TopicPartition(stream.Topic, 0)])])).Single().Partitions.Single().Offset.Value;
    }
}
