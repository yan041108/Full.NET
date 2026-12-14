using Full.NET.Data.Abstractions;
using Full.NET.Abstractions.Time;
using Full.NET.Modules.Document.Persistence;
using Full.NET.Modules.Files.Contracts;

namespace Full.NET.Modules.Document.Features.HostFileReferences;

/// <summary>为 Files 清理提供由 Document 持有的版本与预览引用事实。</summary>
internal sealed class DocumentHostFileRetentionContributor(IQueryExecutor queryExecutor, IClock clock)
    : IHostFileRetentionContributor
{
    /// <summary>检查是否存在仍需保留该文件的文档版本或预览引用。</summary>
    /// <param name="fileId">Files 正在评估的 Host 文件标识。</param>
    /// <param name="cancellationToken">查询取消令牌。</param>
    /// <returns>任一文档引用仍保护该文件时为真；为假仅表示未发现 Document 引用。</returns>
    /// <remarks>保留未到释放时间的预览引用，并兼顾未迁移到独立引用记录的旧任务。</remarks>
    public async Task<bool> IsFileReferencedAsync(
        Guid fileId,
        CancellationToken cancellationToken = default)
    {
        var referenced = await queryExecutor
            .QuerySingleOrDefaultAsync<int>(
                DocumentItemSql.IsFileReferenced,
                DocumentSqlParameters.Create(("FileId", fileId)),
                cancellationToken)
            .ConfigureAwait(false);
        if (referenced == 1) return true;
        return await queryExecutor.QuerySingleOrDefaultAsync<int>(DocumentPreviewReferenceSql.FileReferenced,
            DocumentSqlParameters.Create(("FileId", fileId), ("Now", clock.UtcNow)), cancellationToken).ConfigureAwait(false) == 1;
    }
}
