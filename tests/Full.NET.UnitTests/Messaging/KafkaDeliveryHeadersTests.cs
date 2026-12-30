using Confluent.Kafka;
using Full.NET.Messaging.Abstractions;
using Full.NET.Messaging.Kafka;

namespace Full.NET.UnitTests.Messaging;

/// <summary>单元测试（消息/Kafka）：Kafka Delivery Headers。</summary>
[TestClass]
public sealed class KafkaDeliveryHeadersTests
{
    [TestMethod]
    [DataRow(-60, 5)]
    [DataRow(2, 3)]
    [DataRow(5, 0)]
    [DataRow(60, 0)]
    public void Retry_wait_is_bounded_by_the_stage_even_when_clocks_differ(int elapsed, int expected)
    {
        var headers = new Headers { { KafkaDeliveryHeaderNames.LastFailedAtUtc, "2026-01-01T00:00:00.0000000+00:00"u8.ToArray() } };
        var failedAt = new DateTimeOffset(2026, 1, 1, 0, 0, 0, TimeSpan.Zero);
        KafkaDeliveryHeaders.SetRetryNotBeforeUtc(headers, failedAt.AddSeconds(5));

        Assert.IsTrue(KafkaDeliveryHeaders.TryGetRetryDelay(headers, "5s", failedAt.AddSeconds(elapsed), out var delay));
        Assert.AreEqual(TimeSpan.FromSeconds(expected), delay);
    }

    [TestMethod]
    public void Retry_rejects_inconsistent_deadline_and_missing_or_duplicate_failure_time()
    {
        var headers = new Headers();
        var failedAt = new DateTimeOffset(2026, 1, 1, 0, 0, 0, TimeSpan.Zero);
        KafkaDeliveryHeaders.SetRetryNotBeforeUtc(headers, failedAt.AddDays(1));
        Assert.IsFalse(KafkaDeliveryHeaders.TryGetRetryDelay(headers, "5s", failedAt, out _));
        var timestamp = "2026-01-01T00:00:00.0000000+00:00"u8.ToArray();
        headers.Add(KafkaDeliveryHeaderNames.LastFailedAtUtc, timestamp);
        Assert.IsFalse(KafkaDeliveryHeaders.TryGetRetryDelay(headers, "5s", failedAt, out _));
        KafkaDeliveryHeaders.SetRetryNotBeforeUtc(headers, failedAt.AddSeconds(5));
        headers.Add(KafkaDeliveryHeaderNames.LastFailedAtUtc, timestamp);
        Assert.IsFalse(KafkaDeliveryHeaders.TryGetRetryDelay(headers, "5s", failedAt, out _));
    }

    [TestMethod]
    public void Ambiguous_retry_headers_cannot_select_a_group_stage_or_deadline()
    {
        var headers = new Headers();
        for (var i = 0; i < 2; i++)
        {
            headers.Add(KafkaDeliveryHeaderNames.ConsumerName, "fullnet.messaging.group"u8.ToArray());
            headers.Add(KafkaDeliveryHeaderNames.AttemptCount, "1"u8.ToArray());
            headers.Add(KafkaDeliveryHeaderNames.RetryNotBeforeUtc, "2026-01-01T00:00:00.0000000+00:00"u8.ToArray());
        }
        Assert.IsFalse(KafkaDeliveryHeaders.TryReadUniqueHeader(headers, KafkaDeliveryHeaderNames.ConsumerName, out _));
        Assert.AreEqual(0, KafkaDeliveryHeaders.ReadAttemptCount(headers));
        Assert.IsFalse(KafkaDeliveryHeaders.TryReadRetryNotBeforeUtc(headers, out _));
    }

    [TestMethod]
    public void Mutable_delivery_headers_replace_previous_retry_metadata()
    {
        var consumeResult = new ConsumeResult<string, byte[]>
        {
            Topic = "fullnet.test.events.v1.retry.5s",
            Partition = 0,
            Offset = 17,
            Message = new Message<string, byte[]>
            {
                Key = "aggregate-1",
                Value = [0x01],
                Headers = new Headers(),
            },
        };
        var failure = new IntegrationEventFailure(
            IntegrationEventFailureKind.Transient,
            IntegrationEventFailureCodes.TransientPrefix + "database",
            "Transient database failure.");
        var firstNotBefore = DateTimeOffset.UtcNow.AddSeconds(5);
        var secondNotBefore = firstNotBefore.AddMinutes(1);

        KafkaDeliveryHeaders.ApplyFailureMetadata(
            consumeResult.Message.Headers,
            "fullnet.test.consumer",
            consumeResult,
            failure,
            attemptCount: 1,
            DateTimeOffset.UtcNow);
        KafkaDeliveryHeaders.SetRetryNotBeforeUtc(
            consumeResult.Message.Headers,
            firstNotBefore);
        KafkaDeliveryHeaders.ApplyFailureMetadata(
            consumeResult.Message.Headers,
            "fullnet.test.consumer",
            consumeResult,
            failure,
            attemptCount: 2,
            DateTimeOffset.UtcNow);
        KafkaDeliveryHeaders.SetRetryNotBeforeUtc(
            consumeResult.Message.Headers,
            secondNotBefore);

        Assert.AreEqual(2, KafkaDeliveryHeaders.ReadAttemptCount(consumeResult.Message.Headers));
        Assert.IsTrue(KafkaDeliveryHeaders.TryReadRetryNotBeforeUtc(
            consumeResult.Message.Headers,
            out var actualNotBefore));
        Assert.AreEqual(secondNotBefore, actualNotBefore);
        Assert.AreEqual(
            1,
            consumeResult.Message.Headers.Count(
                header => header.Key == KafkaDeliveryHeaderNames.AttemptCount));
        Assert.AreEqual(
            1,
            consumeResult.Message.Headers.Count(
                header => header.Key == KafkaDeliveryHeaderNames.RetryNotBeforeUtc));
    }

    [TestMethod]
    public void Retry_hops_preserve_original_source_position_for_dead_letter_traceability()
    {
        var traceParent = "00-4bf92f3577b34da6a3ce929d0e0e4736-00f067aa0ba902b7-01";
        var headers = new Headers
        {
            new(KafkaEnvelopeHeaderNames.TraceParent, System.Text.Encoding.UTF8.GetBytes(traceParent)),
        };
        var failure = new IntegrationEventFailure(
            IntegrationEventFailureKind.Transient,
            IntegrationEventFailureCodes.TransientPrefix + "database",
            "Transient database failure.");
        var original = CreateConsumeResult(
            "fullnet.test.events.v1",
            partition: 3,
            offset: 41,
            headers);
        KafkaDeliveryHeaders.ApplyFailureMetadata(
            headers,
            "fullnet.test.consumer",
            original,
            failure,
            attemptCount: 1,
            DateTimeOffset.UtcNow);

        var retry = CreateConsumeResult(
            "fullnet.test.events.v1.retry.5s",
            partition: 1,
            offset: 9,
            headers);
        KafkaDeliveryHeaders.ApplyFailureMetadata(
            headers,
            "fullnet.test.consumer",
            retry,
            failure,
            attemptCount: 2,
            DateTimeOffset.UtcNow);

        Assert.IsTrue(KafkaDeliveryHeaders.TryReadHeader(
            headers,
            KafkaDeliveryHeaderNames.SourceTopic,
            out var sourceTopic));
        Assert.IsTrue(KafkaDeliveryHeaders.TryReadHeader(
            headers,
            KafkaDeliveryHeaderNames.SourcePartition,
            out var sourcePartition));
        Assert.IsTrue(KafkaDeliveryHeaders.TryReadHeader(
            headers,
            KafkaDeliveryHeaderNames.SourceOffset,
            out var sourceOffset));
        Assert.AreEqual("fullnet.test.events.v1", sourceTopic);
        Assert.AreEqual("3", sourcePartition);
        Assert.AreEqual("41", sourceOffset);
        Assert.IsTrue(KafkaDeliveryHeaders.TryReadHeader(
            headers,
            KafkaDeliveryHeaderNames.FirstFailedAtUtc,
            out var firstFailedAt));
        Assert.IsTrue(KafkaDeliveryHeaders.TryReadHeader(
            headers,
            KafkaDeliveryHeaderNames.LastFailedAtUtc,
            out var lastFailedAt));
        Assert.IsTrue(DateTimeOffset.TryParse(firstFailedAt, out _));
        Assert.IsTrue(DateTimeOffset.TryParse(lastFailedAt, out _));
        Assert.IsTrue(KafkaDeliveryHeaders.TryReadHeader(
            headers,
            KafkaEnvelopeHeaderNames.TraceParent,
            out var preservedTraceParent));
        Assert.AreEqual(traceParent, preservedTraceParent);
        Assert.IsTrue(KafkaDeliveryHeaders.TryReadHeader(
            headers,
            KafkaDeliveryHeaderNames.FailureCode,
            out var failureCode));
        Assert.AreEqual(failure.Code, failureCode);
    }

    private static ConsumeResult<string, byte[]> CreateConsumeResult(
        string topic,
        int partition,
        long offset,
        Headers headers) =>
        new()
        {
            Topic = topic,
            Partition = partition,
            Offset = offset,
            Message = new Message<string, byte[]>
            {
                Key = "aggregate-1",
                Value = [0x01],
                Headers = headers,
            },
        };
}
