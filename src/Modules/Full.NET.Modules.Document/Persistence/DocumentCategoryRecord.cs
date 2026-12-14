namespace Full.NET.Modules.Document.Persistence;

/// <summary>文档分类树节点的持久化投影；父标识为空时为根级分类。</summary>
internal sealed class DocumentCategoryRecord
{
    public Guid Id { get; init; }

    public Guid? ParentId { get; init; }

    public string Name { get; init; } = string.Empty;

    public int SortOrder { get; init; }

    public string? Code { get; init; }

    public string? Icon { get; init; }

    public string? Color { get; init; }

    public string? Description { get; init; }

    public DateTimeOffset CreatedAtUtc { get; init; }

    public DateTimeOffset? UpdatedAtUtc { get; init; }

    public long Version { get; init; }
}
