namespace Full.NET.Modules.Document.Persistence;

/// <summary>Host 版本保留设置的数据库快照，策略字段与并发版本来自同一行。</summary>
internal sealed class DocumentVersionRetentionSettingRecord
{
    public Guid Id { get; init; }

    public int MinimumRetainedVersionsPerItem { get; init; }

    public int MaximumRetainedHistoryVersions { get; init; }

    public int PollSeconds { get; init; }

    public int BatchSize { get; init; }

    public long Version { get; init; }

    public DateTimeOffset UpdatedAtUtc { get; init; }
}
