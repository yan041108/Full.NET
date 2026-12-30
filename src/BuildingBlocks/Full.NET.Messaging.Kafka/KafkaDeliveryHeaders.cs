using System.Globalization;
using System.Text;
using Confluent.Kafka;
using Full.NET.Messaging.Abstractions;

namespace Full.NET.Messaging.Kafka;

/// <summary>
/// 读取与写入 Retry/DLQ 元数据头。
/// </summary>
internal static class KafkaDeliveryHeaders
{
    public static int ReadAttemptCount(Headers? headers)
    {
        if (!TryReadUniqueHeader(headers, KafkaDeliveryHeaderNames.AttemptCount, out var text)
            || !int.TryParse(text, NumberStyles.Integer, CultureInfo.InvariantCulture, out var count)
            || count < 0)
        {
            return 0;
        }

        return count;
    }

    public static Headers CloneHeaders(Headers? source)
    {
        var headers = new Headers();
        if (source is null)
        {
            return headers;
        }

        foreach (var header in source)
        {
            headers.Add(header.Key, header.GetValueBytes());
        }

        return headers;
    }

    public static void SetRetryNotBeforeUtc(Headers headers, DateTimeOffset value)
    {
        ArgumentNullException.ThrowIfNull(headers);
        SetHeader(
            headers,
            KafkaDeliveryHeaderNames.RetryNotBeforeUtc,
            value.ToString("O", CultureInfo.InvariantCulture));
    }

    public static bool TryReadRetryNotBeforeUtc(
        Headers? headers,
        out DateTimeOffset value) =>
        TryReadTimestamp(headers, KafkaDeliveryHeaderNames.RetryNotBeforeUtc, out value);

    internal static bool TryGetRetryDelay(
        Headers? headers, string stage, DateTimeOffset nowUtc, out TimeSpan delay)
    {
        delay = default;
        // 同一发布端用一次时钟采样生成两个时间头。先验证差值，再限制跨节点时钟偏差导致的额外等待。
        if (!KafkaRetryStageParser.TryParse(stage, out var duration)
            || !TryReadTimestamp(headers, KafkaDeliveryHeaderNames.LastFailedAtUtc, out var failedAt)
            || !TryReadRetryNotBeforeUtc(headers, out var deadline)
            || deadline - failedAt != duration)
        {
            return false;
        }

        if (deadline > nowUtc)
        {
            delay = failedAt > nowUtc ? duration : deadline - nowUtc;
        }
        return true;
    }

    private static bool TryReadTimestamp(Headers? headers, string key, out DateTimeOffset value)
    {
        value = default;
        return TryReadUniqueHeader(headers, key, out var text)
            && DateTimeOffset.TryParseExact(
                text,
                "O",
                CultureInfo.InvariantCulture,
                DateTimeStyles.RoundtripKind,
                out value);
    }

    public static void ApplyFailureMetadata(
        Headers headers,
        string consumerName,
        ConsumeResult<string, byte[]> consumeResult,
        IntegrationEventFailure failure,
        int attemptCount,
        DateTimeOffset failedAtUtc)
    {
        ArgumentNullException.ThrowIfNull(headers);
        ArgumentNullException.ThrowIfNull(consumeResult);

        SetHeader(headers, KafkaDeliveryHeaderNames.ConsumerName, consumerName);
        var isRetryHop = KafkaTopicNames.TryGetRetryStage(
            consumeResult.Topic,
            out _);
        SetSourceHeader(
            headers,
            KafkaDeliveryHeaderNames.SourceTopic,
            consumeResult.Topic,
            isRetryHop);
        SetSourceHeader(
            headers,
            KafkaDeliveryHeaderNames.SourcePartition,
            consumeResult.Partition.Value.ToString(CultureInfo.InvariantCulture),
            isRetryHop);
        SetSourceHeader(
            headers,
            KafkaDeliveryHeaderNames.SourceOffset,
            consumeResult.Offset.Value.ToString(CultureInfo.InvariantCulture),
            isRetryHop);
        SetHeader(headers, KafkaDeliveryHeaderNames.AttemptCount, attemptCount.ToString(CultureInfo.InvariantCulture));
        SetHeader(headers, KafkaDeliveryHeaderNames.FailureCode, failure.Code);
        SetHeader(headers, KafkaDeliveryHeaderNames.FailureKind, failure.Kind.ToString());
        SetHeader(headers, KafkaDeliveryHeaderNames.FailureSummary, failure.Summary);
        SetHeader(headers, KafkaDeliveryHeaderNames.LastFailedAtUtc, failedAtUtc.ToString("O", CultureInfo.InvariantCulture));

        if (!TryReadHeader(headers, KafkaDeliveryHeaderNames.FirstFailedAtUtc, out _))
        {
            SetHeader(headers, KafkaDeliveryHeaderNames.FirstFailedAtUtc, failedAtUtc.ToString("O", CultureInfo.InvariantCulture));
        }
    }

    // 原始坐标来自首次投递。重试与死信不能用当前跳的分区和位点作为原始凭据。
    internal static bool TryReadSourcePosition(Headers? headers, out int partition, out long offset)
    {
        partition = default;
        offset = default;
        return TryReadUniqueHeader(headers, KafkaDeliveryHeaderNames.SourcePartition, out var partitionText)
            && int.TryParse(partitionText, NumberStyles.None, CultureInfo.InvariantCulture, out partition)
            && TryReadUniqueHeader(headers, KafkaDeliveryHeaderNames.SourceOffset, out var offsetText)
            && long.TryParse(offsetText, NumberStyles.None, CultureInfo.InvariantCulture, out offset);
    }

    // Kafka 允许同名头，路由元数据有歧义时不能任选一个消费者或重试阶段。
    internal static bool TryReadUniqueHeader(Headers? headers, string key, out string value) =>
        TryReadHeader(headers, key, out value) && headers!.Count(header => header.Key == key) == 1;

    public static bool TryReadHeader(Headers? headers, string key, out string value)
    {
        value = string.Empty;
        if (headers is null)
        {
            return false;
        }

        var header = headers.FirstOrDefault(item => string.Equals(item.Key, key, StringComparison.Ordinal));
        if (header is null || header.GetValueBytes() is null)
        {
            return false;
        }

        value = Encoding.UTF8.GetString(header.GetValueBytes());
        return !string.IsNullOrWhiteSpace(value);
    }

    private static void SetHeader(Headers headers, string key, string value)
    {
        // Kafka 允许同名 Header 重复；重试链若只追加，会一直读到第一次尝试的旧值，
        // 从而重复进入同一 Retry Topic 并绕过后续退避阶段。
        headers.Remove(key);
        headers.Add(key, Encoding.UTF8.GetBytes(value));
    }

    private static void SetSourceHeader(
        Headers headers,
        string key,
        string value,
        bool isRetryHop)
    {
        // 正式 Topic 是可信追溯起点，必须覆盖外来同名 Header；进入 Retry 链后只在
        // 缺失时补齐，避免最终 DLQ 只剩最后一跳的 Topic/Partition/Offset。
        if (!isRetryHop || !TryReadHeader(headers, key, out _))
        {
            SetHeader(headers, key, value);
        }
    }
}
