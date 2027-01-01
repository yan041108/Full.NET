using Full.NET.Data.Abstractions;
using Full.NET.Messaging.Abstractions;
using Full.NET.Messaging.Kafka;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Options;

namespace Full.NET.Host.Worker;

/// <summary>
/// Worker 消息交付模式与关联开关的单一配置入口。
/// </summary>
public sealed class MessagingWorkerOptions
{
    /// <summary>配置节名称。</summary>
    public const string SectionName = "Messaging:Worker";

    /// <summary>
    /// Worker 消息交付模式；默认 LegacyPolling，可选 ShadowCdc 与 HybridKafka。
    /// 启动时由校验器与 Messaging:Kafka、Messaging:ShadowComparison 开关协同校验。
    /// </summary>
    public MessagingWorkerMode Mode { get; set; } = MessagingWorkerMode.LegacyPolling;
}

internal sealed class MessagingWorkerOptionsValidator(IConfiguration configuration, IOptions<DatabaseOptions> database)
    : IValidateOptions<MessagingWorkerOptions>
{
    public ValidateOptionsResult Validate(string? name, MessagingWorkerOptions options)
    {
        var failures = new List<string>();
        var kafkaEnabled = configuration.GetValue<bool>(KafkaMessagingSection.EnabledPath);
        var shadowEnabled = configuration.GetValue<bool>(ShadowComparisonSection.EnabledPath);

        // 以已绑定的主库提供程序判定能力，不能从协议、连接串或 Kafka 开关推断可切流。
        if (database.Value.Provider is DatabaseProvider.TiDb or DatabaseProvider.OceanBase)
        {
            if (options.Mode != MessagingWorkerMode.LegacyPolling)
                failures.Add("Messaging:Worker:Mode must be LegacyPolling for TiDB and OceanBase.");
            foreach (var section in new[] { KafkaCdcMonitoringOptions.SectionName, ShadowCaptureOptions.SectionName,
                         "Messaging:DeliveryCutover" })
            {
                if (configuration.GetValue<bool>($"{section}:Enabled"))
                    failures.Add($"{section}:Enabled must be false for TiDB and OceanBase.");
            }
        }

        switch (options.Mode)
        {
            case MessagingWorkerMode.LegacyPolling:
                if (kafkaEnabled)
                {
                    failures.Add(
                        $"{MessagingWorkerOptions.SectionName}:Mode LegacyPolling "
                        + "cannot be combined with Messaging:Kafka:Enabled=true.");
                }

                if (shadowEnabled)
                {
                    failures.Add(
                        $"{MessagingWorkerOptions.SectionName}:Mode LegacyPolling "
                        + "cannot be combined with Messaging:ShadowComparison:Enabled=true.");
                }

                break;

            case MessagingWorkerMode.ShadowCdc:
                if (!shadowEnabled)
                {
                    failures.Add(
                        $"{MessagingWorkerOptions.SectionName}:Mode ShadowCdc "
                        + "requires Messaging:ShadowComparison:Enabled=true.");
                }

                if (kafkaEnabled)
                {
                    failures.Add(
                        $"{MessagingWorkerOptions.SectionName}:Mode ShadowCdc "
                        + "cannot be combined with Messaging:Kafka:Enabled=true.");
                }

                break;

            case MessagingWorkerMode.HybridKafka:
                // HybridKafka 允许 Legacy Poller 与 Kafka Consumer 并存。
                // 要求 Kafka:Enabled=true；Shadow 模式与 Hybrid 互斥。
                if (!kafkaEnabled)
                {
                    failures.Add(
                        $"{MessagingWorkerOptions.SectionName}:Mode HybridKafka "
                        + "requires Messaging:Kafka:Enabled=true.");
                }

                if (shadowEnabled)
                {
                    failures.Add(
                        $"{MessagingWorkerOptions.SectionName}:Mode HybridKafka "
                        + "cannot be combined with Messaging:ShadowComparison:Enabled=true.");
                }

                break;

            default:
                failures.Add(
                    $"{MessagingWorkerOptions.SectionName}:Mode '{options.Mode}' is not supported.");
                break;
        }

        return failures.Count == 0
            ? ValidateOptionsResult.Success
            : ValidateOptionsResult.Fail(failures);
    }

    private static class KafkaMessagingSection
    {
        public const string EnabledPath = "Messaging:Kafka:Enabled";
    }

    private static class ShadowComparisonSection
    {
        public const string EnabledPath = "Messaging:ShadowComparison:Enabled";
    }
}
