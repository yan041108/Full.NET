using System.Text;
using Confluent.Kafka;
using Full.NET.Messaging.Abstractions;
using Full.NET.Messaging.Kafka;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;

namespace Full.NET.IntegrationTests.Messaging;

/// <summary>集成测试：KafkaFailureRecovery。</summary>
[TestClass]
[DoNotParallelize]
public sealed class KafkaFailureRecoveryTests
{
    [TestMethod]
    public async Task Transient_failure_routes_message_to_first_retry_topic()
    {
        var environment = await KafkaFixture.GetOrStartAsync().ConfigureAwait(false);
        var topic = $"fullnet.test.recovery.transient.{Guid.NewGuid():N}.v1";
        var retryTopic = KafkaTopicNames.GetRetryTopic(topic, "5s");
        await environment.EnsureTopicsAsync(topic, retryTopic).ConfigureAwait(false);
        using var producer = environment.CreateProducer("fullnet.kafka.test.producer");
        var source = KafkaTestMessages.Create(topic, "retry-key", [0x21]);
        await producer.ProduceAsync(topic, source).ConfigureAwait(false);
        producer.Flush(TimeSpan.FromSeconds(10));

        using var consumer = environment.CreateConsumer("fullnet.kafka.test.retry-source", "fullnet.kafka.test.retry-source");
        consumer.Subscribe(topic);
        var consumed = await KafkaTestMessages.ConsumeOneAsync(consumer, TimeSpan.FromSeconds(30)).ConfigureAwait(false);

        var failure = new IntegrationEventFailure(
            IntegrationEventFailureKind.Transient,
            IntegrationEventFailureCodes.TransientPrefix + "broker_or_io",
            "Transient broker or I/O failure.");
        // 路由器不拥有生产者，测试必须在共享 Broker 关闭前释放底层连接。
        var options = Options.Create(environment.CreateOptions("fullnet.kafka.test.retry-router"));
        using var retryProducer = new KafkaMessagingProducer(options);
        var retryRouter = new KafkaRetryRouter(options, retryProducer, NullLogger<KafkaRetryRouter>.Instance);
        var beforePublish = DateTimeOffset.UtcNow;
        var routed = await retryRouter.TryRouteAsync(
                consumed,
                "fullnet.messaging.kafka.test",
                failure,
                attemptCount: 0,
                CancellationToken.None)
            .ConfigureAwait(false);
        Assert.IsTrue(routed);
        var afterPublish = DateTimeOffset.UtcNow;
        consumer.Commit(consumed);

        using var retryConsumer = environment.CreateConsumer("fullnet.kafka.test.retry-target", "fullnet.kafka.test.retry-target");
        retryConsumer.Subscribe(retryTopic);
        var retryResult = await KafkaTestMessages.ConsumeOneAsync(retryConsumer, TimeSpan.FromSeconds(30)).ConfigureAwait(false);

        Assert.AreEqual(source.Key, retryResult.Message.Key);
        CollectionAssert.AreEqual(source.Value, retryResult.Message.Value);
        Assert.IsTrue(KafkaDeliveryHeaders.TryReadHeader(
            retryResult.Message.Headers,
            KafkaDeliveryHeaderNames.FailureCode,
            out var failureCode));
        Assert.AreEqual(failure.Code, failureCode);
        Assert.IsTrue(KafkaDeliveryHeaders.TryReadRetryNotBeforeUtc(
            retryResult.Message.Headers,
            out var retryNotBeforeUtc));
        // 用发布窗口验证到期时间，消费组加入与 Broker 排队耗时不应影响断言。
        Assert.IsTrue(retryNotBeforeUtc >= beforePublish.AddSeconds(5)
            && retryNotBeforeUtc <= afterPublish.AddSeconds(5));
        Assert.IsTrue(KafkaDeliveryHeaders.TryGetRetryDelay(
            retryResult.Message.Headers, "5s", beforePublish, out var delay));
        Assert.AreEqual(TimeSpan.FromSeconds(5), delay);
    }

    [TestMethod]
    public async Task Permanent_failure_publishes_to_dlq_and_commits_source_offset()
    {
        var environment = await KafkaFixture.GetOrStartAsync().ConfigureAwait(false);
        var topic = $"fullnet.test.recovery.dlq.{Guid.NewGuid():N}.v1";
        var deadLetterTopic = KafkaTopicNames.GetDeadLetterTopic(topic);
        await environment.EnsureTopicsAsync(topic, deadLetterTopic).ConfigureAwait(false);
        using var producer = environment.CreateProducer("fullnet.kafka.test.producer");
        var source = KafkaTestMessages.Create(topic, "dlq-key", [0x42]);
        await producer.ProduceAsync(topic, source).ConfigureAwait(false);
        producer.Flush(TimeSpan.FromSeconds(10));

        using var consumer = environment.CreateConsumer("fullnet.kafka.test.dlq-source", "fullnet.kafka.test.dlq-source");
        consumer.Subscribe(topic);
        var consumed = await KafkaTestMessages.ConsumeOneAsync(consumer, TimeSpan.FromSeconds(30)).ConfigureAwait(false);

        var failure = new IntegrationEventFailure(
            IntegrationEventFailureKind.Contract,
            IntegrationEventFailureCodes.MessageIdPayloadMismatch,
            "Permanent contract failure.");
        var options = Options.Create(environment.CreateOptions("fullnet.kafka.test.dlq-publisher"));
        using var deadLetterProducer = new KafkaMessagingProducer(options);
        var publisher = new KafkaDeadLetterPublisher(options, deadLetterProducer, NullLogger<KafkaDeadLetterPublisher>.Instance);
        var published = await publisher.TryPublishAsync(
                consumed,
                "fullnet.messaging.kafka.test",
                failure,
                attemptCount: 1,
                CancellationToken.None)
            .ConfigureAwait(false);
        Assert.IsTrue(published);
        consumer.Commit(consumed);

        using var deadLetterConsumer = environment.CreateConsumer("fullnet.kafka.test.dlq-target", "fullnet.kafka.test.dlq-target");
        deadLetterConsumer.Subscribe(deadLetterTopic);
        var deadLetter = await KafkaTestMessages.ConsumeOneAsync(deadLetterConsumer, TimeSpan.FromSeconds(30)).ConfigureAwait(false);

        Assert.AreEqual(source.Key, deadLetter.Message.Key);
        CollectionAssert.AreEqual(source.Value, deadLetter.Message.Value);
        Assert.IsTrue(KafkaDeliveryHeaders.TryReadHeader(
            deadLetter.Message.Headers,
            KafkaDeliveryHeaderNames.ConsumerName,
            out var consumerName));
        Assert.AreEqual("fullnet.messaging.kafka.test", consumerName);
        Assert.IsTrue(KafkaDeliveryHeaders.TryReadHeader(
            deadLetter.Message.Headers,
            KafkaDeliveryHeaderNames.SourceTopic,
            out var sourceTopic));
        Assert.AreEqual(topic, sourceTopic);
    }

    /// <summary>
    /// 验证死信发布失败时源消息位点不提交，且回退 position 后可重投。
    /// </summary>
    /// <returns>表示异步 Kafka 故障恢复验证的任务。</returns>
    [TestMethod]
    public async Task Dead_letter_publish_failure_leaves_source_offset_uncommitted()
    {
        var environment = await KafkaFixture.GetOrStartAsync().ConfigureAwait(false);
        var topic = $"fullnet.test.recovery.dlq-fail.{Guid.NewGuid():N}.v1";
        await environment.EnsureTopicsAsync(topic).ConfigureAwait(false);
        using var producer = environment.CreateProducer("fullnet.kafka.test.producer");
        await producer.ProduceAsync(topic, KafkaTestMessages.Create(topic, "dlq-fail-key", [0x55])).ConfigureAwait(false);
        producer.Flush(TimeSpan.FromSeconds(10));

        using var consumer = environment.CreateConsumer("fullnet.kafka.test.dlq-fail", "fullnet.kafka.test.dlq-fail");
        consumer.Subscribe(topic);
        var consumed = await KafkaTestMessages.ConsumeOneAsync(consumer, TimeSpan.FromSeconds(30)).ConfigureAwait(false);

        var brokenOptions = Options.Create(new KafkaMessagingOptions
        {
            Enabled = true,
            BootstrapServers = "127.0.0.1:1",
            ClientId = "broken",
            SecurityProtocol = "Plaintext",
            RetryStages = ["5s"],
            DeliveryTimeoutMilliseconds = 1_000,
        });
        using var brokenProducer = new KafkaMessagingProducer(brokenOptions);
        var brokenPublisher = new KafkaDeadLetterPublisher(
            brokenOptions, brokenProducer, NullLogger<KafkaDeadLetterPublisher>.Instance);

        var failure = new IntegrationEventFailure(
            IntegrationEventFailureKind.Contract,
            IntegrationEventFailureCodes.PayloadRequired,
            "Permanent contract failure.");
        var published = await brokenPublisher.TryPublishAsync(
                consumed,
                "fullnet.messaging.kafka.test",
                failure,
                attemptCount: 0,
                CancellationToken.None)
            .ConfigureAwait(false);
        Assert.IsFalse(published);

        // Consume 会推进本地 position；未提交只保证组 offset 未前移，当前实例要立即重试仍需回退。
        consumer.Seek(consumed.TopicPartitionOffset);
        var redelivered = await KafkaTestMessages
            .ConsumeOneAsync(consumer, TimeSpan.FromSeconds(30))
            .ConfigureAwait(false);
        Assert.IsNotNull(redelivered);
        Assert.AreEqual(0x55, redelivered.Message.Value![0]);
    }

    [TestMethod]
    public async Task Shutdown_cancellation_stops_consumer_poll_loop()
    {
        var environment = await KafkaFixture.GetOrStartAsync().ConfigureAwait(false);
        var topic = $"fullnet.test.recovery.shutdown.{Guid.NewGuid():N}.v1";
        await environment.EnsureTopicsAsync(topic).ConfigureAwait(false);
        using var consumer = environment.CreateConsumer("fullnet.kafka.test.shutdown", "fullnet.kafka.test.shutdown");
        consumer.Subscribe(topic);

        using var cancellation = new CancellationTokenSource();
        var pollTask = Task.Run(() =>
        {
            while (!cancellation.Token.IsCancellationRequested)
            {
                try
                {
                    consumer.Consume(cancellation.Token);
                }
                catch (ConsumeException exception) when (!exception.Error.IsFatal)
                {
                    continue;
                }
                catch (OperationCanceledException) when (cancellation.Token.IsCancellationRequested)
                {
                    break;
                }
            }
        });

        cancellation.CancelAfter(TimeSpan.FromMilliseconds(200));
        await pollTask.WaitAsync(TimeSpan.FromSeconds(5)).ConfigureAwait(false);
        Assert.IsTrue(pollTask.IsCompletedSuccessfully);
    }

    [TestMethod]
    public async Task Consumer_recovers_after_broker_interruption()
    {
        await using var localEnvironment = await KafkaTestEnvironment.StartAsync().ConfigureAwait(false);
        var topic = $"fullnet.test.recovery.restart.{Guid.NewGuid():N}.v1";
        await localEnvironment.EnsureTopicsAsync(topic).ConfigureAwait(false);
        using var producer = localEnvironment.CreateProducer("fullnet.kafka.test.restart-producer");
        await producer.ProduceAsync(topic, KafkaTestMessages.Create(topic, "restart-key", [0x99])).ConfigureAwait(false);
        producer.Flush(TimeSpan.FromSeconds(10));

        using var consumer = localEnvironment.CreateConsumer("fullnet.kafka.test.restart", "fullnet.kafka.test.restart");
        consumer.Subscribe(topic);
        var first = await KafkaTestMessages.ConsumeOneAsync(consumer, TimeSpan.FromSeconds(30)).ConfigureAwait(false);
        Assert.AreEqual(0x99, first.Message.Value![0]);
        consumer.Commit(first);

        await localEnvironment.InterruptBrokerAsync().ConfigureAwait(false);

        using var producerAfterRestart = localEnvironment.CreateProducer("fullnet.kafka.test.restart-producer-2");
        await producerAfterRestart.ProduceAsync(topic, KafkaTestMessages.Create(topic, "restart-key", [0x9A])).ConfigureAwait(false);
        producerAfterRestart.Flush(TimeSpan.FromSeconds(30));

        var second = await KafkaTestMessages.ConsumeOneAsync(consumer, TimeSpan.FromSeconds(60)).ConfigureAwait(false);
        Assert.AreEqual(0x9A, second.Message.Value![0]);
    }
}
