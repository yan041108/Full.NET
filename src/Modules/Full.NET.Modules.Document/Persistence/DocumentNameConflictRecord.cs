namespace Full.NET.Modules.Document.Persistence;

/// <summary>同名文档冲突检查的最小投影，保留冲突记录的标识、名称和版本。</summary>
internal sealed class DocumentNameConflictRecord
{
    public Guid Id { get; init; }

    public string Name { get; init; } = string.Empty;

    public long Version { get; init; }
}
