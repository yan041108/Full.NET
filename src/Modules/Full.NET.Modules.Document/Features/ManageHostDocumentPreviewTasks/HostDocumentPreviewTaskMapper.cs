using Full.NET.Modules.Document.Contracts;
using Full.NET.Modules.Document.Persistence;

namespace Full.NET.Modules.Document.Features.ManageHostDocumentPreviewTasks;

/// <summary>将预览任务持久化记录映射为公开响应契约。</summary>
internal static class HostDocumentPreviewTaskMapper
{
    /// <summary>映射已保存的任务执行事实，不生成匿名预览凭据或推断输出可用性。</summary>
    /// <param name="record">数据库读取到的单条任务快照。</param>
    /// <returns>基础响应；凭据、轮询截止时间和输出可用性由各入口按需补充。</returns>
    public static HostDocumentPreviewTaskResponse Map(DocumentPreviewTaskRecord record) =>
        new(
            record.Id,
            record.DocumentItemId,
            record.DocumentTitle,
            record.VersionId,
            record.SourceFileId,
            record.OutputFileId,
            record.StatusKey,
            record.ProviderKey,
            record.ErrorCode,
            record.RequestedByUserId,
            record.CreatedAtUtc,
            record.StartedAtUtc,
            record.CompletedAtUtc,
            record.Version) { AttemptCount = record.AttemptCount, NextAttemptAtUtc = record.NextAttemptAtUtc };
}
