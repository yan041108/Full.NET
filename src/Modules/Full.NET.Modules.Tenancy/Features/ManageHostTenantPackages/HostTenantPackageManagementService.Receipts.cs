using Full.NET.Abstractions.Results;
using Full.NET.Data.Abstractions;
using Full.NET.Modules.Tenancy.Contracts;
using Full.NET.Modules.Tenancy.Persistence;

namespace Full.NET.Modules.Tenancy.Features.ManageHostTenantPackages;

internal sealed partial class HostTenantPackageManagementService
{
    /// <summary>客户端请求标识用于跨请求去重，服务端回执主键只证明本次物理提交。</summary>
    private async Task<Result<TenantPackageSummary>> ExecuteWithReceiptAsync(
        Guid actorId,
        Guid? requestId,
        string? createCode,
        Func<TenantPackageSummary, bool> matches,
        Func<CancellationToken, Task<Result<TenantPackageSummary>>> write,
        CancellationToken cancellationToken)
    {
        if (requestId == Guid.Empty || (requestId.HasValue && actorId == Guid.Empty))
            return ValidationFailure("A request ID requires a non-empty UUID and an authenticated actor.");

        async Task<Result<TenantPackageSummary>?> ReadReplayAsync()
        {
            if (!requestId.HasValue) return null;
            var row = await queryExecutor.QuerySingleOrDefaultAsync<TenantPackageRecord>(
                TenantPackageSql.FindReceipt,
                TenancySqlParameters.Create(("ActorId", actorId), ("RequestId", requestId.Value)),
                cancellationToken).ConfigureAwait(false);
            if (row is null) return null;

            // 只返回提交时的快照。后续版本及租户分配变化不能改变原请求的响应。
            var snapshot = HostTenantPackageQueryService.Map(row);
            return matches(snapshot)
                ? Result<TenantPackageSummary>.Success(snapshot)
                : Result<TenantPackageSummary>.Failure(new Error(TenancyErrorCodes.PackageRequestConflict,
                    "This request ID belongs to another tenant package operation.", ErrorType.Conflict));
        }

        if (await ReadReplayAsync().ConfigureAwait(false) is { } replay) return replay;
        var receiptId = idGenerator.NewId();
        var key = requestId ?? idGenerator.NewId();
        Result<TenantPackageSummary>? staged = null;
        var ownsTransaction = !transactionState.HasTransaction;
        Result<TenantPackageSummary> result;
        try
        {
            result = await transaction.ExecuteResultAsync(async token =>
            {
                var outcome = await write(token).ConfigureAwait(false);
                if (!outcome.IsSuccess) return outcome;
                var package = outcome.Value!;
                var rows = await commandExecutor.ExecuteAsync(TenantPackageSql.InsertReceipt,
                    TenancySqlParameters.Create(("Id", receiptId), ("ActorId", actorId == Guid.Empty ? (Guid?)null : actorId), ("RequestId", key),
                        ("PackageId", package.Id), ("Code", package.Code), ("Name", package.Name),
                        ("Description", package.Description), ("IsActive", package.IsActive), ("Version", package.Version),
                        ("AssignedTenantCount", (long)package.AssignedTenantCount), ("CreatedAtUtc", clock.UtcNow)),
                    token).ConfigureAwait(false);
                if (rows != 1) throw new InvalidOperationException("Tenant package receipt was not recorded.");
                staged = outcome;
                return outcome;
            }, cancellationToken).ConfigureAwait(false);
        }
        catch (DataCommandException error) when (ownsTransaction && staged is null
            && error.Kind == DataCommandFailureKind.UniqueConstraint)
        {
            // 同时首次提交可能在编码或回执唯一键处相遇。必须先回滚，再读取获胜事务。
            if (await ReadReplayAsync().ConfigureAwait(false) is { } winner) return winner;
            if (createCode is not null && await queryExecutor.QuerySingleOrDefaultAsync<TenantPackageIdentityRecord>(
                    TenantPackageSql.FindByCode, TenancySqlParameters.Create(("Code", createCode)),
                    cancellationToken).ConfigureAwait(false) is not null)
                return CodeExists();
            throw;
        }
        catch (Exception error) when (ownsTransaction && staged is not null && !transactionState.HasTransaction
            && !cancellationToken.IsCancellationRequested && IsCommitFailure(error))
        {
            // 事务已经结束，重新获取连接做一次有界核对。查不到回执不能推断回滚，更不能重放写入。
            using var deadline = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
            deadline.CancelAfter(TimeSpan.FromSeconds(5));
            try
            {
                var count = await queryExecutor.QuerySingleOrDefaultAsync<long>(TenantPackageSql.CountCommittedReceipt,
                    TenancySqlParameters.Create(("Id", receiptId), ("RequestId", key),
                        ("PackageId", staged.Value!.Id), ("Version", staged.Value.Version)),
                    deadline.Token).ConfigureAwait(false);
                if (count == 1) return staged;
            }
            catch (Exception verificationFailure)
            {
                throw new AggregateException(error, verificationFailure);
            }
            throw;
        }

        // 首次读取之后另一个请求可能已提交，旧版本更新会以业务冲突结束。
        if (ownsTransaction && result.Error?.Type == ErrorType.Conflict)
            return await ReadReplayAsync().ConfigureAwait(false) ?? result;
        return result;
    }

    private static bool IsCommitFailure(Exception error) =>
        DataCommandException.IsProviderException(error) || error is IOException or TimeoutException
        || error is AggregateException { InnerException: { } primary } && IsCommitFailure(primary);
}
