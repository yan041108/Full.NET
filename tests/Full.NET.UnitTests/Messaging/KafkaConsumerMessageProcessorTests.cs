using Confluent.Kafka;
using Full.NET.Messaging.Abstractions;
using Full.NET.Messaging.Kafka;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using NSubstitute;

namespace Full.NET.UnitTests.Messaging;

/// <summary>消费组内的事件主题绑定与跨组重试隔离。</summary>
[TestClass]
public sealed class KafkaConsumerMessageProcessorTests
{
    [TestMethod]
    public void Shared_consumer_requires_the_registered_topic_for_each_event_and_version()
    {
        var plan = new KafkaConsumerWorker.ConsumerGroupPlan("fullnet.messaging.orders");
        foreach (var name in new[] { "created", "cancelled" })
        {
            var subscription = Substitute.For<IIntegrationEventSubscription>();
            subscription.EventType.Returns("fullnet.messaging.order." + name);
            subscription.SchemaVersion.Returns(1);
            plan.AddRoute(subscription, "messaging.orders." + name + ".v1");
        }
        const string topic = "messaging.orders.created.v1";
        Assert.AreEqual(plan.ResolveTopicCode(topic + ".retry.5s"), plan.FindRouteTopic("fullnet.messaging.order.created", 1));
        Assert.AreEqual("messaging.orders.cancelled.v1", plan.FindRouteTopic("fullnet.messaging.order.cancelled", 1));
        Assert.IsNull(plan.FindRouteTopic("fullnet.messaging.order.created", 2));
    }

    [TestMethod]
    public async Task Foreign_group_retry_is_acknowledged_before_delay_or_dispatch()
    {
        var options = Options.Create(new KafkaMessagingOptions { BootstrapServers = "localhost:9092" });
        using var producer = new KafkaMessagingProducer(options);
        var scopes = Substitute.For<IServiceScopeFactory>();
        var processor = new KafkaConsumerMessageProcessor(options, scopes, new(), new(), new(),
            new(options, producer, NullLogger<KafkaRetryRouter>.Instance),
            new(options, producer, NullLogger<KafkaDeadLetterPublisher>.Instance),
            NullLogger<KafkaConsumerMessageProcessor>.Instance);
        var retry = new ConsumeResult<string, byte[]>
        {
            Topic = "messaging.orders.v1.retry.5s", Partition = 0, Offset = 12,
            Message = new Message<string, byte[]> { Key = "order-1", Value = [1] },
        };
        retry.Message.Headers = new Headers { { KafkaDeliveryHeaderNames.ConsumerName, "fullnet.messaging.group_a"u8.ToArray() } };
        KafkaDeliveryHeaders.SetRetryNotBeforeUtc(retry.Message.Headers, DateTimeOffset.UtcNow.AddMinutes(1));
        using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(2));
        Assert.IsTrue(await processor.ProcessScheduledMessageAsync(
            new KafkaConsumerWorker.ConsumerGroupPlan("fullnet.messaging.group_b"), retry, timeout.Token));
        scopes.DidNotReceive().CreateScope();
    }
}
