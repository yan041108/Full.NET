using Full.NET.Abstractions.Ids;
using Full.NET.Abstractions.Messaging;
using Full.NET.Abstractions.Results;
using Full.NET.Abstractions.Time;
using Full.NET.Data.Abstractions;
using Full.NET.Modules.Platform.Contracts;
using Full.NET.Modules.Platform.Persistence;

namespace Full.NET.Modules.Platform.Features.ManageMyReleaseNotes;

/// <summary>当前用户更新日志已读状态变更。</summary>
internal sealed class MyReleaseNoteManagementService(
    IQueryExecutor queryExecutor,
    ICommandExecutor commandExecutor,
    ICommandTransaction transaction,
    IClock clock,
    IIdGenerator idGenerator)
{
    /// <summary>
    /// 将当前用户对一条已发布更新日志标记为已读；重复调用幂等返回当前事实。
    /// </summary>
    /// <param name="userId">当前用户标识。</param>
    /// <param name="releaseNoteId">更新日志标识。</param>
    /// <param name="cancellationToken">取消令牌。</param>
    /// <returns>带已读状态的更新日志或稳定业务错误。</returns>
    public async Task<Result<MyReleaseNoteResponse>> MarkReadAsync(
        Guid userId,
        Guid releaseNoteId,
        CancellationToken cancellationToken = default)
    {
        try
        {
            return await transaction.ExecuteResultAsync(
                token => MarkReadCoreAsync(userId, releaseNoteId, token),
                cancellationToken).ConfigureAwait(false);
        }
        catch (DataCommandException exception) when (exception.Kind == DataCommandFailureKind.UniqueConstraint)
        {
            // PostgreSQL 唯一键冲突后原事务已失败。回滚后重新读取，只有同一用户已有已读记录才能幂等返回。
            var raced = await FindPublishedAsync(userId, releaseNoteId, cancellationToken).ConfigureAwait(false);
            if (raced is null) return NotFound();
            if (!raced.IsRead) throw;
            return Result<MyReleaseNoteResponse>.Success(MyReleaseNoteQueryService.Map(raced));
        }
    }

    private async Task<Result<MyReleaseNoteResponse>> MarkReadCoreAsync(
        Guid userId,
        Guid releaseNoteId,
        CancellationToken cancellationToken)
    {
        var published = await FindPublishedAsync(userId, releaseNoteId, cancellationToken).ConfigureAwait(false);
        if (published is null) return NotFound();
        if (published.IsRead)
            return Result<MyReleaseNoteResponse>.Success(MyReleaseNoteQueryService.Map(published));

        await commandExecutor.ExecuteAsync(
                ReleaseNoteSql.InsertRead,
                ReleaseNoteSqlParameters.Create(
                    ("Id", idGenerator.NewId()),
                    ("ReleaseNoteId", releaseNoteId),
                    ("UserId", userId),
                    ("ReadAtUtc", clock.UtcNow)),
                cancellationToken)
            .ConfigureAwait(false);
        var updated = await FindPublishedAsync(userId, releaseNoteId, cancellationToken).ConfigureAwait(false);
        return updated is null ? NotFound() : Result<MyReleaseNoteResponse>.Success(MyReleaseNoteQueryService.Map(updated));
    }

    private Task<MyReleaseNoteRecord?> FindPublishedAsync(Guid userId, Guid releaseNoteId, CancellationToken cancellationToken) =>
        queryExecutor.QuerySingleOrDefaultAsync<MyReleaseNoteRecord>(
            ReleaseNoteSql.FindPublishedByIdForUser,
            ReleaseNoteSqlParameters.Create(
                ("UserId", userId),
                ("PublishedStatus", ReleaseNoteStatuses.Published),
                ("ReleaseNoteId", releaseNoteId)),
            cancellationToken);

    private static Result<MyReleaseNoteResponse> NotFound() =>
        Result<MyReleaseNoteResponse>.Failure(new Error(
            PlatformErrorCodes.ReleaseNoteNotFound,
            "The release note was not found.",
            ErrorType.NotFound));
}
