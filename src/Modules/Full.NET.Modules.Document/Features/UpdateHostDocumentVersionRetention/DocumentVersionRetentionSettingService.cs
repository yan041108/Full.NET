using Full.NET.Abstractions.Results;
using Full.NET.Modules.Document.Configuration;
using Full.NET.Modules.Document.Contracts;
using Full.NET.Modules.Document.Persistence;
using Microsoft.Extensions.Options;

namespace Full.NET.Modules.Document.Features.UpdateHostDocumentVersionRetention;

/// <summary>读取或更新 Host 文档版本保留设置，确保返回的字段和并发版本来自同一份快照。</summary>
internal sealed class DocumentVersionRetentionSettingService(
    DocumentVersionRetentionSettingRepository repository,
    DocumentVersionRetentionSettingsBootstrap bootstrap,
    IOptionsMonitor<DocumentVersionRetentionOptions> optionsMonitor)
{
    /// <summary>读取已保存的保留设置，尚未保存时返回当前配置。</summary>
    /// <param name="cancellationToken">查询取消令牌。</param>
    /// <returns>数据库记录对应的版本化快照；无记录时返回版本为零的配置快照。</returns>
    public async Task<HostDocumentVersionRetentionSettingsResponse> GetEffectiveAsync(CancellationToken cancellationToken)
    {
        // 版本凭据与字段必须来自同一次权威读取，不能拼接进程缓存与数据库版本。
        var record = await repository.GetHostAsync(cancellationToken).ConfigureAwait(false);
        return record is null ? Map(optionsMonitor.CurrentValue) : new(
            record.MinimumRetainedVersionsPerItem,
            record.MaximumRetainedHistoryVersions,
            record.PollSeconds,
            record.BatchSize) { Version = record.Version };
    }

    /// <summary>校验并按期望版本保存设置，随后重新加载本进程配置。</summary>
    /// <param name="request">保留设置及调用方读取的版本。</param>
    /// <param name="cancellationToken">操作取消令牌。</param>
    /// <returns>本次保存的快照；设置非法或版本冲突时返回失败。</returns>
    /// <remarks>重新加载发生在保存之后；重新加载失败或取消不表示写入已撤销，重试前应重新读取。</remarks>
    public async Task<Result<HostDocumentVersionRetentionSettingsResponse>> UpdateAsync(
        UpdateHostDocumentVersionRetentionRequest request,
        CancellationToken cancellationToken)
    {
        var validation = Validate(request);
        if (!validation.IsSuccess)
        {
            return Result<HostDocumentVersionRetentionSettingsResponse>.Failure(validation.Error!);
        }

        var saved = await repository
            .TrySaveHostAsync(
                request.MinimumRetainedVersionsPerItem,
                request.MaximumRetainedHistoryVersions,
                request.PollSeconds,
                request.BatchSize,
                request.Version,
                cancellationToken)
            .ConfigureAwait(false);

        if (!saved)
        {
            return Result<HostDocumentVersionRetentionSettingsResponse>.Failure(new Error(
                DocumentErrorCodes.VersionRetentionConflict,
                "The document version retention settings have changed. Refresh before saving again.",
                ErrorType.Conflict));
        }

        await bootstrap.ReloadAsync(cancellationToken).ConfigureAwait(false);

        // 返回本次提交快照，避免并发管理员的后续写入混入成功响应。
        return Result<HostDocumentVersionRetentionSettingsResponse>.Success(new(
            request.MinimumRetainedVersionsPerItem,
            request.MaximumRetainedHistoryVersions,
            request.PollSeconds,
            request.BatchSize) { Version = request.Version + 1 });
    }

    private static Result<bool> Validate(UpdateHostDocumentVersionRetentionRequest request)
    {
        if (request.Version < 0 || request.Version == long.MaxValue)
        {
            return Result<bool>.Failure(new Error(
                DocumentErrorCodes.VersionRetentionInvalid, "The settings version is invalid.", ErrorType.Validation));
        }

        var options = new DocumentVersionRetentionOptions
        {
            MinimumRetainedVersionsPerItem = request.MinimumRetainedVersionsPerItem,
            MaximumRetainedHistoryVersions = request.MaximumRetainedHistoryVersions,
            PollSeconds = request.PollSeconds,
            BatchSize = request.BatchSize,
        };

        var validator = new DocumentVersionRetentionOptionsValidator();
        var result = validator.Validate(null, options);
        if (result.Failed)
        {
            return Result<bool>.Failure(
                new Error(
                    DocumentErrorCodes.VersionRetentionInvalid,
                    string.Join(' ', result.Failures),
                    ErrorType.Validation));
        }

        return Result<bool>.Success(true);
    }

    private static HostDocumentVersionRetentionSettingsResponse Map(DocumentVersionRetentionOptions options) =>
        new(
            options.MinimumRetainedVersionsPerItem,
            options.MaximumRetainedHistoryVersions,
            options.PollSeconds,
            options.BatchSize);
}
