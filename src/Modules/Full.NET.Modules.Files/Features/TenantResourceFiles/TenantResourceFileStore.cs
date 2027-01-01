using System.Security.Cryptography;
using Full.NET.Abstractions.Ids;
using Full.NET.Abstractions.Results;
using Full.NET.Abstractions.Tenancy;
using Full.NET.Abstractions.Time;
using Full.NET.Data.Abstractions;
using Full.NET.Modules.Files.Contracts;
using Full.NET.Modules.Files.Persistence;
using Full.NET.Modules.Files.Storage;
using Full.NET.Modules.Files.Features;
using Full.NET.Modules.Identity.Contracts;
using Microsoft.Extensions.Options;

namespace Full.NET.Modules.Files.Features.TenantResourceFiles;

/// <summary>租户资源的显式文件所有权边界；独立持久化上传状态，不借用 Host 权限。</summary>
/// <param name="queries">受租户守卫保护的读执行器。</param>
/// <param name="commands">受租户守卫保护的写执行器。</param>
/// <param name="tenant">当前可信租户。</param>
/// <param name="transactionState">外部操作前检查事务边界。</param>
/// <param name="providers">受信存储路由。</param>
/// <param name="resourceOwners">注册模块的持久化引用确认端口。</param>
/// <param name="clock">时钟。</param>
/// <param name="ids">UUID 生成器。</param>
/// <param name="options">上传预算。</param>
/// <param name="storageQuotaPort">租户文件存储配额端口；由 Tenancy 在 SaaS 组合中替换默认空实现。</param>
/// <param name="activeTenants">活动租户目录；暂停租户拒绝上传。</param>
/// <param name="database">成对有界清理查询的数据库提供程序。</param>
internal sealed class TenantResourceFileStore(IQueryExecutor queries, ICommandExecutor commands,
    ICurrentTenantContextWriter tenant, IDataTransactionState transactionState, FileStorageProviderRegistry providers,
    IEnumerable<ITenantResourceFileOwner> resourceOwners, IClock clock, IIdGenerator ids,
    IOptions<LocalFileStorageOptions> options, ITenantFileStorageQuotaPort storageQuotaPort,
    IIdentityActiveTenantDirectory activeTenants, IOptions<DatabaseOptions> database) :
    ITenantResourceFileStore, ITenantResourceFileCleanup, ITenantResourcePendingUploadReader
{
    /// <inheritdoc />
    public async Task<Result<TenantResourceFileReference>> UploadAsync(string ownerModuleKey, Guid resourceId,
        Guid actorUserId, string originalFileName, string contentType, Stream content, long contentLength,
        CancellationToken cancellationToken = default)
    {
        var tenantId = RequireScope(ownerModuleKey, resourceId);
        RequireNoTransaction();
        if (!await activeTenants.IsActiveTenantAsync(tenantId, cancellationToken).ConfigureAwait(false))
        {
            return Failure<TenantResourceFileReference>(FilesErrorCodes.TenantInactive, ErrorType.Validation);
        }

        var fileName = Path.GetFileName((originalFileName ?? string.Empty).Replace('\\', '/')).Trim();
        if (fileName.Length is < 1 or > 255 || fileName.Any(char.IsControl)
            || string.IsNullOrWhiteSpace(contentType) || contentType.Length > 128 || contentType.Any(char.IsControl)
            || actorUserId == Guid.Empty || contentLength <= 0)
        {
            return Failure<TenantResourceFileReference>(FilesErrorCodes.InvalidUpload, ErrorType.Validation);
        }

        var limit = options.Value.MaxUploadBytes;
        if (contentLength > limit)
        {
            return Failure<TenantResourceFileReference>(FilesErrorCodes.FileTooLarge, ErrorType.Validation);
        }

        // 实际流长度不受调用方声明信任；每次写入前检查，避免先完整缓冲再拒绝。
        using var buffered = new MemoryStream();
        var buffer = new byte[81920];
        int read;
        while ((read = await content.ReadAsync(buffer, cancellationToken).ConfigureAwait(false)) != 0)
        {
            if (buffered.Length > limit - read)
            {
                return Failure<TenantResourceFileReference>(FilesErrorCodes.FileTooLarge, ErrorType.Validation);
            }
            buffered.Write(buffer, 0, read);
        }
        if (buffered.Length == 0)
        {
            return Failure<TenantResourceFileReference>(FilesErrorCodes.InvalidUpload, ErrorType.Validation);
        }

        buffered.Position = 0;
        var digest = Convert.ToHexString(await SHA256.HashDataAsync(buffered, cancellationToken).ConfigureAwait(false));
        buffered.Position = 0;
        // 大文件读取和摘要计算可能跨越停用或上下文切换；进入配额和持久化前重新核对可信租户。
        if (RequireScope(ownerModuleKey, resourceId) != tenantId
            || !await activeTenants.IsActiveTenantAsync(tenantId, cancellationToken).ConfigureAwait(false))
        {
            return Failure<TenantResourceFileReference>(FilesErrorCodes.TenantInactive, ErrorType.Validation);
        }

        var fileId = ids.NewId();
        var operationId = fileId.ToString("N");
        var reserveResult = await FilesHostExecutionScope.RunAsync(
                tenant,
                () => storageQuotaPort.TryReserveAsync(
                    tenantId,
                    operationId,
                    buffered.Length,
                    cancellationToken))
            .ConfigureAwait(false);
        if (!reserveResult.IsSuccess)
        {
            return MapQuotaFailure<TenantResourceFileReference>(reserveResult.Error!);
        }
        if (!reserveResult.Value)
            return Failure<TenantResourceFileReference>(FilesErrorCodes.StorageQuotaExceeded, ErrorType.Conflict);

        var provider = providers.DefaultProvider;
        try
        {
            var uploadOwner = resourceOwners.SingleOrDefault(item => item.OwnerModuleKey == ownerModuleKey) as ITenantResourceFileUploadOwner;
            if (uploadOwner is not null)
                await uploadOwner.BeginUploadAsync(new(resourceId, fileId, actorUserId, fileName, buffered.Length, clock.UtcNow), cancellationToken).ConfigureAwait(false);
        }
        catch
        {
            await ReleaseQuotaReservationAsync(tenantId, operationId, cancellationToken).ConfigureAwait(false);
            throw;
        }
        var storageKey = $"tenant-resources/{tenantId:N}/{fileId:N}";
        var parameters = Parameters(ownerModuleKey, resourceId, fileId);
        parameters["OriginalFileName"] = fileName;
        parameters["ContentType"] = contentType.Trim();
        parameters["SizeBytes"] = buffered.Length;
        parameters["ContentHash"] = digest;
        parameters["ProviderKey"] = provider.ProviderKey;
        parameters["StorageKey"] = storageKey;
        parameters["CreatedByUserId"] = actorUserId;
        parameters["CreatedAtUtc"] = clock.UtcNow;
        if (await commands.ExecuteAsync(TenantResourceFileSql.Insert, parameters, cancellationToken).ConfigureAwait(false) != 1)
        {
            await ReleaseQuotaReservationAsync(tenantId, operationId, cancellationToken).ConfigureAwait(false);
            throw new InvalidOperationException("Tenant resource upload intent was not persisted.");
        }

        try
        {
            await provider.SaveAsync(storageKey, buffered, cancellationToken).ConfigureAwait(false);
        }
        catch
        {
            await DeleteRevokedObjectAsync(ownerModuleKey, resourceId, fileId, provider, storageKey, parameters).ConfigureAwait(false);
            await ReleaseQuotaReservationAsync(tenantId, operationId, cancellationToken).ConfigureAwait(false);
            throw;
        }

        var cleanupPending = true;
        try
        {
            // 对象存在不代表配额已计量。未知确认结果保持 pending，由 Worker 使用原操作键幂等确认。
            var confirmResult = await FilesHostExecutionScope.RunAsync(
                    tenant,
                    () => storageQuotaPort.ConfirmAsync(tenantId, operationId, cancellationToken))
                .ConfigureAwait(false);
            if (!confirmResult.IsSuccess)
                return MapQuotaFailure<TenantResourceFileReference>(confirmResult.Error!);
            if (!confirmResult.Value)
            {
                // 只撤销 pending，避免旧确认结果覆盖并发赢家；清理已完成时自行删除晚到对象。
                await commands.ExecuteAsync(TenantResourceFileSql.ReleasePending,
                    Parameters(ownerModuleKey, resourceId, fileId), cancellationToken).ConfigureAwait(false);
                await ReleaseQuotaReservationAsync(tenantId, operationId, cancellationToken).ConfigureAwait(false);
                return Failure<TenantResourceFileReference>(FilesErrorCodes.StorageQuotaExceeded, ErrorType.Conflict);
            }

            if (await commands.ExecuteAsync(TenantResourceFileSql.MarkReady,
                Parameters(ownerModuleKey, resourceId, fileId), cancellationToken).ConfigureAwait(false) != 1)
            {
                // 先登记晚到对象的清理意图，配额释放失败或请求取消后仍可按原文件重试。
                await DeleteRevokedObjectAsync(ownerModuleKey, resourceId, fileId, provider, storageKey, parameters).ConfigureAwait(false);
                cleanupPending = false;
                cancellationToken.ThrowIfCancellationRequested();
                await ReleaseQuotaReservationAsync(tenantId, operationId, cancellationToken).ConfigureAwait(false);
                return Failure<TenantResourceFileReference>(FilesErrorCodes.RevisionConflict, ErrorType.Conflict);
            }

            cleanupPending = false;
            return Result<TenantResourceFileReference>.Success(new(fileId, buffered.Length, digest));
        }
        finally
        {
            // 响应失败、异常或取消都可能晚于租约清理；独立短令牌只删除权威已撤销的对象。
            if (cleanupPending)
                await DeleteRevokedObjectAsync(ownerModuleKey, resourceId, fileId, provider, storageKey, parameters).ConfigureAwait(false);
        }
    }

    /// <summary>旧上传退出时补偿已撤销对象，保留 pending/ready 的并发赢家及原始失败信息。</summary>
    /// <param name="ownerModuleKey">所属模块。</param>
    /// <param name="resourceId">所属资源。</param>
    /// <param name="fileId">本次上传标识。</param>
    /// <param name="provider">已选定存储。</param>
    /// <param name="storageKey">本次独立对象键。</param>
    private async Task DeleteRevokedObjectAsync(string ownerModuleKey, Guid resourceId, Guid fileId,
        IFileStorageProvider provider, string storageKey, Dictionary<string, object?> cleanupIntent)
    {
        using var cleanup = new CancellationTokenSource(TimeSpan.FromSeconds(3));
        try
        {
            var current = await queries.QuerySingleOrDefaultAsync<TenantResourceFileRecord>(TenantResourceFileSql.FindOwned,
                Parameters(ownerModuleKey, resourceId, fileId), cleanup.Token).ConfigureAwait(false);
            // 删除失败时仍让 Worker 能找到本次迟到对象，不丢失原始存储元数据。
            if (current is null)
                await commands.ExecuteAsync(TenantResourceFileSql.InsertReleasedIntent, cleanupIntent, cleanup.Token).ConfigureAwait(false);
            if (current is null || current.StatusKey == "released")
                await provider.DeleteAsync(storageKey, cleanup.Token).ConfigureAwait(false);
        }
        catch (Exception) { }
    }

    private async Task<Result<bool>> ReleaseQuotaReservationAsync(
        Guid tenantId,
        string operationId,
        CancellationToken cancellationToken)
    {
        return await FilesHostExecutionScope.RunAsync(
                tenant,
                () => storageQuotaPort.ReleaseAsync(tenantId, operationId, cancellationToken))
            .ConfigureAwait(false);
    }

    private static Result<T> MapQuotaFailure<T>(Error error) =>
        error.Code.StartsWith("tenancy.", StringComparison.Ordinal)
            ? Failure<T>(FilesErrorCodes.StorageQuotaExceeded, ErrorType.Conflict)
            : Result<T>.Failure(error);

    /// <inheritdoc />
    public async Task<Result<TenantResourceFileContent>> OpenReadyContentAsync(string ownerModuleKey,
        Guid resourceId, Guid fileId, CancellationToken cancellationToken = default)
    {
        var originalTenantId = RequireScope(ownerModuleKey, resourceId);
        RequireNoTransaction();
        if (!await CanReadOriginalTenantAsync().ConfigureAwait(false))
            return Failure<TenantResourceFileContent>(FilesErrorCodes.TenantInactive, ErrorType.Validation);
        var record = await queries.QuerySingleOrDefaultAsync<TenantResourceFileRecord>(TenantResourceFileSql.FindOwned,
            Parameters(ownerModuleKey, resourceId, fileId), cancellationToken).ConfigureAwait(false);
        if (record is null)
        {
            // 兼容旧任务：授权凭据来自所属模块对当前租户持久化资源的查询，绝不临时切换 Host。
            var owner = resourceOwners.SingleOrDefault(item => item.OwnerModuleKey == ownerModuleKey);
            if (owner is not null && await owner.IsReferencedAsync(resourceId, fileId, cancellationToken).ConfigureAwait(false))
            {
                record = await queries.QuerySingleOrDefaultAsync<TenantResourceFileRecord>(
                    TenantResourceFileSql.FindAuthorizedLegacyReference,
                    new Dictionary<string, object?> { ["Id"] = fileId }, cancellationToken).ConfigureAwait(false);
            }
        }
        if (record is null || record.StatusKey != "ready")
        {
            return Failure<TenantResourceFileContent>(FilesErrorCodes.FileNotFound, ErrorType.NotFound);
        }
        // 元数据和所属模块授权都可能跨越停用；接触外部对象前再次核对原租户。
        if (!await CanReadOriginalTenantAsync().ConfigureAwait(false))
            return Failure<TenantResourceFileContent>(FilesErrorCodes.TenantInactive, ErrorType.Validation);
        var content = await FileStorageContentReader.OpenAsync(
            providers.Resolve(record.ProviderKey), record.StorageKey, cancellationToken).ConfigureAwait(false);
        if (!content.IsSuccess) return Result<TenantResourceFileContent>.Failure(content.Error!);
        var transferred = false;
        try
        {
            cancellationToken.ThrowIfCancellationRequested();
            if (!await CanReadOriginalTenantAsync().ConfigureAwait(false))
                return Failure<TenantResourceFileContent>(FilesErrorCodes.TenantInactive, ErrorType.Validation);
            cancellationToken.ThrowIfCancellationRequested();
            transferred = true;
            return Result<TenantResourceFileContent>.Success(new(content.Value!, record.ContentType, record.OriginalFileName));
        }
        finally
        {
            // 成功交付前，拒绝、取消及活动目录异常均由 Files 释放已打开的流。
            if (!transferred) await content.Value!.DisposeAsync().ConfigureAwait(false);
        }

        async Task<bool> CanReadOriginalTenantAsync()
        {
            bool Matches() => tenant.IsAvailable && !tenant.IsHost && tenant.Id == originalTenantId;
            return Matches() && await activeTenants.IsActiveTenantAsync(originalTenantId, cancellationToken).ConfigureAwait(false) && Matches();
        }
    }

    /// <inheritdoc />
    public async Task<bool> HasPendingUploadAsync(string ownerModuleKey, Guid resourceId,
        CancellationToken cancellationToken = default)
    {
        var originalTenantId = RequireScope(ownerModuleKey, resourceId);
        RequireNoTransaction();
        await EnsureOriginalTenantAsync(originalTenantId, cancellationToken).ConfigureAwait(false);
        var found = await queries.QuerySingleOrDefaultAsync<int>(TenantResourceFileSql.HasPendingUpload,
            new Dictionary<string, object?> { ["OwnerModuleKey"] = ownerModuleKey, ["ResourceId"] = resourceId },
            cancellationToken).ConfigureAwait(false);
        await EnsureOriginalTenantAsync(originalTenantId, cancellationToken).ConfigureAwait(false);
        return found != 0;
    }

    /// <inheritdoc />
    public async Task<IReadOnlyList<TenantResourceFileReadyItem>> ListReadyAsync(string ownerModuleKey,
        Guid resourceId, CancellationToken cancellationToken = default)
    {
        var originalTenantId = RequireScope(ownerModuleKey, resourceId);
        RequireNoTransaction();
        await EnsureOriginalTenantAsync(originalTenantId, cancellationToken).ConfigureAwait(false);
        var rows = await queries.QueryAsync<TenantResourceFileReadyRecord>(
                TenantResourceFileSql.ListReady,
                new Dictionary<string, object?> { ["OwnerModuleKey"] = ownerModuleKey, ["ResourceId"] = resourceId },
                cancellationToken)
            .ConfigureAwait(false);
        // 恢复使用文件名和标识判断已上传对象，不能把停用或上下文切换当成空列表。
        await EnsureOriginalTenantAsync(originalTenantId, cancellationToken).ConfigureAwait(false);
        return rows.Select(row => new TenantResourceFileReadyItem(row.Id, row.OriginalFileName, row.CreatedAtUtc))
            .ToArray();
    }

    private async Task EnsureOriginalTenantAsync(Guid originalTenantId, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        bool Matches() => tenant.IsAvailable && !tenant.IsHost && tenant.Id == originalTenantId;
        if (!Matches()
            || !await activeTenants.IsActiveTenantAsync(originalTenantId, cancellationToken).ConfigureAwait(false)
            || !Matches())
        {
            cancellationToken.ThrowIfCancellationRequested();
            throw new TenantResourceFileUnavailableException();
        }
        cancellationToken.ThrowIfCancellationRequested();
    }

    /// <inheritdoc />
    public async Task ReleaseAsync(string ownerModuleKey, Guid resourceId, Guid fileId,
        CancellationToken cancellationToken = default)
    {
        RequireScope(ownerModuleKey, resourceId);
        RequireNoTransaction();
        var parameters = Parameters(ownerModuleKey, resourceId, fileId);
        var record = await queries.QuerySingleOrDefaultAsync<TenantResourceFileRecord>(TenantResourceFileSql.FindOwned,
            parameters, cancellationToken).ConfigureAwait(false);
        if (record is null)
        {
            return;
        }
        await commands.ExecuteAsync(TenantResourceFileSql.Release, parameters, cancellationToken).ConfigureAwait(false);
        await providers.Resolve(record.ProviderKey).DeleteAsync(record.StorageKey, cancellationToken).ConfigureAwait(false);
    }

    /// <inheritdoc />
    public async Task<bool> ReleaseOwnedAsync(string ownerModuleKey, Guid resourceId, CancellationToken cancellationToken = default)
    {
        var tenantId = RequireScope(ownerModuleKey, resourceId);
        RequireNoTransaction();
        var parameters = new Dictionary<string, object?> { ["OwnerModuleKey"] = ownerModuleKey, ["ResourceId"] = resourceId, ["PageSize"] = 25 };
        var statement = database.Value.Provider switch
        {
            DatabaseProvider.SqlServer => TenantResourceFileSql.ListOwnedSqlServer,
            DatabaseProvider.MySql or DatabaseProvider.PostgreSql or DatabaseProvider.Oracle or DatabaseProvider.TiDb or DatabaseProvider.OceanBase => TenantResourceFileSql.ListOwnedMySql,
            _ => throw new NotSupportedException("Unsupported resource file database provider."),
        };
        var files = await queries.QueryAsync<TenantResourceFileReadyRecord>(statement, parameters, cancellationToken).ConfigureAwait(false);
        foreach (var file in files)
        {
            // pending 也必须先撤销发布资格；已释放的墓碑允许再次物理删除。
            await ReleaseAsync(ownerModuleKey, resourceId, file.Id, cancellationToken).ConfigureAwait(false);
            var release = await ReleaseQuotaReservationAsync(tenantId, file.Id.ToString("N"), cancellationToken).ConfigureAwait(false);
            if (!release.IsSuccess) return false;
            await commands.ExecuteAsync(TenantResourceFileSql.PurgeReleased, Parameters(ownerModuleKey, resourceId, file.Id), cancellationToken).ConfigureAwait(false);
        }
        return await queries.QuerySingleOrDefaultAsync<long>(TenantResourceFileSql.CountOwned, parameters, cancellationToken).ConfigureAwait(false) == 0;
    }

    /// <summary>调用方只能提供所属资源键，租户必须来自当前已验证上下文。</summary>
    /// <param name="ownerModuleKey">所属模块键。</param>
    /// <param name="resourceId">所属资源。</param>
    private Guid RequireScope(string ownerModuleKey, Guid resourceId)
    {
        if (!tenant.IsAvailable || tenant.IsHost || tenant.Id is not { } tenantId)
        {
            throw new TenantContextMissingException("files.tenant_resource_file");
        }
        if (resourceId == Guid.Empty || string.IsNullOrWhiteSpace(ownerModuleKey) || ownerModuleKey.Length > 64
            || !ownerModuleKey.All(character => character is >= 'a' and <= 'z' or >= '0' and <= '9' or '_'))
        {
            throw new ArgumentException("A stable resource owner is required.");
        }
        return tenantId;
    }

    /// <summary>禁止文件 I/O 借用调用模块的本地事务，保证已保存意图独立可恢复。</summary>
    private void RequireNoTransaction()
    {
        if (transactionState.HasTransaction)
        {
            throw new InvalidOperationException("Tenant file operations require an independent transaction boundary.");
        }
    }

    /// <summary>固定查询所有权参数，不接受调用方指定 TenantId。</summary>
    /// <param name="ownerModuleKey">所属模块。</param>
    /// <param name="resourceId">所属资源。</param>
    /// <param name="fileId">文件标识。</param>
    private static Dictionary<string, object?> Parameters(string ownerModuleKey, Guid resourceId, Guid fileId) =>
        new(StringComparer.Ordinal) { ["Id"] = fileId, ["OwnerModuleKey"] = ownerModuleKey, ["ResourceId"] = resourceId };

    /// <summary>返回既有 Files 稳定错误码，不泄露其他所有者的文件存在性。</summary>
    /// <typeparam name="T">结果类型。</typeparam>
    /// <param name="code">稳定错误码。</param>
    /// <param name="type">错误类别。</param>
    private static Result<T> Failure<T>(string code, ErrorType type) =>
        Result<T>.Failure(new Error(code, "The tenant resource file operation could not be completed.", type));
}
