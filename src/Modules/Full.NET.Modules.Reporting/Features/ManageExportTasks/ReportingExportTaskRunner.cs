using Full.NET.Hosting.Background;
using Microsoft.Extensions.DependencyInjection;
using System.Security.Claims;
using System.Text.Json;
using Full.NET.Abstractions.Ids;
using Full.NET.Abstractions.Messaging;
using Full.NET.Abstractions.Results;
using Full.NET.Abstractions.Tenancy;
using Full.NET.Abstractions.Time;
using Full.NET.Data.Abstractions;
using Full.NET.Data.Dapper;
using Full.NET.Modules.Files.Contracts;
using Full.NET.Modules.Identity.Contracts;
using Full.NET.Modules.Reporting.Configuration;
using Full.NET.Modules.Reporting.Contracts;
using Full.NET.Modules.Reporting.Persistence;
using Microsoft.Extensions.Options;

namespace Full.NET.Modules.Reporting.Features.ManageExportTasks;

/// <summary>领取报表导出任务、绑定已上传文件并完成或失败，支持请求内执行与 Worker 崩溃恢复。</summary>
/// <param name="queryExecutor">受租户守卫保护的读执行器。</param>
/// <param name="commandExecutor">受租户守卫保护的写执行器。</param>
/// <param name="transaction">领取短事务。</param>
/// <param name="resourceFiles">租户资源文件存储。</param>
/// <param name="pendingUploads">Files 持久化的待确认上传探测。</param>
/// <param name="workbookSource">工作簿生成。</param>
/// <param name="tenantResolver">活动租户解析。</param>
/// <param name="currentTenant">当前租户写入器。</param>
/// <param name="clock">时钟。</param>
/// <param name="idGenerator">租约 UUID。</param>
/// <param name="databaseOptions">数据库提供程序。</param>
/// <param name="options">导出 Worker 配置。</param>
/// <param name="workload">限制普通批处理连接占用，独立的关键续租保留原有预算。</param>
internal sealed class ReportingExportTaskRunner(
    IQueryExecutor queryExecutor,
    ICommandExecutor commandExecutor,
    ICommandTransaction transaction,
    ITenantResourceFileStore resourceFiles,
    ITenantResourcePendingUploadReader pendingUploads,
    IReportingExportWorkbookSource workbookSource,
    IReportingExportTaskAuthority authority,
    IActiveTenantContextResolver tenantResolver,
    ICurrentTenantContextWriter currentTenant,
    IClock clock,
    IIdGenerator idGenerator,
    IOptions<DatabaseOptions> databaseOptions,
    IOptionsMonitor<ReportingExportOptions> options,
    PendingTenantScanState scanState,
    IServiceScopeFactory scopeFactory,
    IDatabaseBulkWorkload workload)
{
    private const string WorkbookContentType =
        "application/vnd.openxmlformats-officedocument.spreadsheetml.sheet";

    /// <summary>领取并执行当前租户中指定任务，供创建请求保持同步完成语义。</summary>
    /// <param name="taskId">刚插入的排队任务。</param>
    /// <param name="principal">创建请求的授权主体。</param>
    /// <param name="cancellationToken">取消令牌。</param>
    public async Task RunOwnedAsync(
        Guid taskId,
        ClaimsPrincipal principal,
        CancellationToken cancellationToken)
    {
        using var batch = workload.EnterBulk();
        var claimed = await ClaimByIdAsync(taskId, cancellationToken).ConfigureAwait(false);
        if (claimed is null)
        {
            return;
        }

        // 即使同一请求恢复执行，也只使用持久化的列权限快照，不能借新权限扩大旧任务输出。
        try
        {
            await ExecuteClaimedAsync(claimed, RebuildPrincipal(claimed), cancellationToken).ConfigureAwait(false);
        }
        catch (ServiceCapacityExceededException)
        {
            // 创建方已持久化任务，领取后的准入拒绝交由 Worker 在租约到期后恢复。
        }
    }

    /// <summary>按租户目录领取过期或排队的导出任务并恢复执行。</summary>
    /// <param name="cancellationToken">取消令牌。</param>
    public async Task<int> ProcessPendingAsync(CancellationToken cancellationToken)
    {
        using var batch = workload.EnterBulk();
        var batchSize = Math.Clamp(options.CurrentValue.BatchSize, 1, 200);
        var now = clock.UtcNow;
        var statement = databaseOptions.Value.Provider == DatabaseProvider.SqlServer
            ? ReportingExportTaskSql.ListPendingTenantIdsSqlServer : ReportingExportTaskSql.ListPendingTenantIdsMySql;
        var (afterTenantId, position) = scanState.Read();
        var pendingTenantIds = await queryExecutor.QueryAsync<Guid>(statement,
            ReportingSqlParameters.Create(("BatchSize", batchSize), ("Now", now), ("AfterTenantId", afterTenantId)),
            cancellationToken).ConfigureAwait(false);
        // 先继续上轮遇到满屏锁冲突的租户；其余租户仍沿目录顺序推进。
        if (position is not null && afterTenantId is { } suspendedTenantId)
        {
            pendingTenantIds = [suspendedTenantId, .. pendingTenantIds];
        }
        else if (pendingTenantIds.Count == 0 && afterTenantId.HasValue)
        {
            scanState.Advance(null);
            pendingTenantIds = await queryExecutor.QueryAsync<Guid>(statement,
                ReportingSqlParameters.Create(("BatchSize", batchSize), ("Now", now), ("AfterTenantId", null)),
                cancellationToken).ConfigureAwait(false);
        }
        var processed = 0;
        foreach (var tenantId in pendingTenantIds)
        {
            cancellationToken.ThrowIfCancellationRequested();
            if (processed >= batchSize)
            {
                break;
            }

            var resume = tenantId == afterTenantId ? position : null;
            scanState.Advance(tenantId, resume);
            try
            {
                while (processed < batchSize)
                {
                    cancellationToken.ThrowIfCancellationRequested();
                    if (!await TrySetTenantScopeAsync(tenantId, cancellationToken).ConfigureAwait(false))
                    {
                        scanState.Advance(tenantId);
                        break;
                    }

                    var (claimed, next) = await ClaimCoreAsync(null, resume, cancellationToken).ConfigureAwait(false);
                    // 领取事务提交后才推进；不可执行的租户和空尾页均会释放续扫位置。
                    scanState.Advance(tenantId, next);
                    if (claimed is null)
                    {
                        if (next is not null) return processed;
                        break;
                    }

                    resume = null;
                    var principal = RebuildPrincipal(claimed);
                    await ExecuteClaimedAsync(claimed, principal, cancellationToken).ConfigureAwait(false);
                    processed++;
                }
            }
            finally
            {
                currentTenant.Clear();
            }
        }

        return processed;
    }

    /// <summary>先绑定已上传文件，必要时再生成；取消与未知异常不得写成失败。</summary>
    /// <param name="task">已领取快照。</param>
    /// <param name="principal">列权限主体。</param>
    /// <param name="cancellationToken">取消令牌。</param>
    private async Task ExecuteClaimedAsync(ReportingExportTaskRecord task, ClaimsPrincipal principal, CancellationToken cancellationToken)
    {
        var duration = TimeSpan.FromSeconds(options.CurrentValue.LeaseSeconds);
        await using var lease = new ExecutionLeaseMonitor(task.LeaseExpiresAtUtc ?? DateTimeOffset.MinValue,
            TimeSpan.FromTicks(duration.Ticks / 3), TimeSpan.FromSeconds(options.CurrentValue.ExecutionTimeoutSeconds), clock,
            (previousExpiry, token) => RenewLeaseAsync(task, duration, previousExpiry, token), cancellationToken);
        await ExecuteClaimedCoreAsync(task, principal, lease).ConfigureAwait(false);
    }

    private async Task<DateTimeOffset?> RenewLeaseAsync(ReportingExportTaskRecord task, TimeSpan duration, DateTimeOffset previousExpiry, CancellationToken token)
    {
        await using var scope = scopeFactory.CreateAsyncScope();
        var resolver = scope.ServiceProvider.GetRequiredService<IActiveTenantContextResolver>();
        var tenant = await resolver.ResolveActiveByIdAsync(task.TenantId, token).ConfigureAwait(false);
        if (tenant is null) return null;
        var writer = scope.ServiceProvider.GetRequiredService<ICurrentTenantContextWriter>();
        writer.SetTenant(tenant);
        try
        {
            var now = clock.UtcNow;
            var expires = now.Add(duration);
            return await scope.ServiceProvider.GetRequiredService<ICommandTransaction>().ExecuteAsync<DateTimeOffset?>(async commitToken =>
            {
                var affected = await scope.ServiceProvider.GetRequiredService<ICommandExecutor>().ExecuteAsync(
                ReportingExportTaskSql.RenewExecutionLease,
                new Dictionary<string, object?> { ["Id"] = task.Id, ["LeaseId"] = task.LeaseId,
                    ["NowUtc"] = now, ["LeaseExpiresAtUtc"] = expires }, commitToken).ConfigureAwait(false);
                commitToken.ThrowIfCancellationRequested();
                if (clock.UtcNow >= previousExpiry) throw new OperationCanceledException("Execution lease expired during renewal.");
                return affected == 1 ? expires : null;
            }, token).ConfigureAwait(false);
        }
        finally { writer.Clear(); }
    }

    private async Task ExecuteClaimedCoreAsync(
        ReportingExportTaskRecord task,
        ClaimsPrincipal principal,
        ExecutionLeaseMonitor lease)
    {
        var cancellationToken = lease.Token;
        try
        {
            if (!await EnsureAuthorityAsync(task, lease, cancellationToken).ConfigureAwait(false)) return;
            if (await TryHandleExistingOutputAsync(task, lease, cancellationToken).ConfigureAwait(false))
            {
                return;
            }

            var generated = await workbookSource.GenerateAsync(task, principal, cancellationToken)
                .ConfigureAwait(false);
            if (!generated.IsSuccess)
            {
                await CompleteFailedAsync(
                        task,
                    lease,
                        0,
                        generated.Error!.Code,
                        generated.Error.Message,
                        cancellationToken)
                    .ConfigureAwait(false);
                return;
            }

            var file = generated.Value!;
            if (!await EnsureAuthorityAsync(task, lease, cancellationToken).ConfigureAwait(false)) return;
            var storageFileName = ReportingExportOutputIdentity.BuildStorageFileName(file.FileName, file.RowCount);
            await using var uploadStream = new MemoryStream(file.Content, writable: false);
            var uploadResult = await resourceFiles
                .UploadAsync(
                    "reporting",
                    task.Id,
                    task.RequestedByUserId,
                    storageFileName,
                    WorkbookContentType,
                    uploadStream,
                    file.Content.LongLength,
                    cancellationToken)
                .ConfigureAwait(false);
            if (!uploadResult.IsSuccess)
            {
                // 上传返回错误时 Files 仍可能已持久化意图或对象，使用同一恢复判断。
                if (await TryHandleExistingOutputAsync(task, lease, cancellationToken).ConfigureAwait(false)) return;
                await CompleteFailedAsync(
                        task,
                    lease,
                        file.RowCount,
                        ReportingErrorCodes.ExportFailed,
                        uploadResult.Error?.Message ?? "Failed to store export file.",
                        cancellationToken)
                    .ConfigureAwait(false);
                return;
            }

            await CompleteSucceededAsync(
                    task,
                    lease,
                    uploadResult.Value!.FileId,
                    file.FileName,
                    file.RowCount,
                    cancellationToken)
                .ConfigureAwait(false);
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            // 请求或宿主取消后保留 processing，租约到期后由 Worker 恢复。
        }
        catch (Exception exception) when (exception is not ServiceCapacityExceededException)
        {
            // 生成或上传可能已产生对象；保留 processing 以便绑定已有文件或重试生成。
        }
    }

    /// <summary>保留待确认上传或归属不明确的任务；使用原绑定或唯一可识别的就绪文件完成任务。</summary>
    /// <param name="task">领取快照。</param>
    /// <param name="cancellationToken">取消令牌。</param>
    private async Task<bool> TryHandleExistingOutputAsync(
        ReportingExportTaskRecord task,
        ExecutionLeaseMonitor lease,
        CancellationToken cancellationToken)
    {
        if (task.OutputFileId is not null)
        {
            await CompleteSucceededAsync(
                    task,
                lease,
                    task.OutputFileId.Value,
                    task.OutputFileName ?? "reporting-export.xlsx",
                    task.RowCount,
                    cancellationToken)
                .ConfigureAwait(false);
            return true;
        }

        // 先查 pending，再查 ready，避免在两次读取间发生 pending → ready 时误判为没有原文件。
        if (await pendingUploads.HasPendingUploadAsync("reporting", task.Id, cancellationToken).ConfigureAwait(false)) return true;
        var ready = await resourceFiles.ListReadyAsync("reporting", task.Id, cancellationToken)
            .ConfigureAwait(false);
        if (ready.Count == 0) return false;
        // 多个就绪对象缺少权威选择依据。保留全部证据并等待处置，不按时间猜测或重新生成。
        if (ready.Count > 1) return true;

        var existing = ready[0];
        // 行数属于具体上传对象，不能使用其他尝试留下的任务快照。
        if (!ReportingExportOutputIdentity.TryRead(existing.OriginalFileName, out var fileName, out var rowCount))
            throw new InvalidDataException("The reporting output identity is unavailable.");
        await CompleteSucceededAsync(task, lease, existing.FileId, fileName, rowCount, cancellationToken)
            .ConfigureAwait(false);
        // 写入条件未命中也只结束本轮，旧领取者不能把已有文件降级成重新生成。
        return true;
    }

    /// <summary>按当前租约尝试完成成功；条件未命中时交给权威状态或后续恢复。</summary>
    /// <param name="task">领取快照。</param>
    /// <param name="outputFileId">输出文件。</param>
    /// <param name="outputFileName">下载名。</param>
    /// <param name="rowCount">行数。</param>
    /// <param name="cancellationToken">取消令牌。</param>
    private async Task CompleteSucceededAsync(
        ReportingExportTaskRecord task,
        ExecutionLeaseMonitor lease,
        Guid outputFileId,
        string outputFileName,
        int rowCount,
        CancellationToken cancellationToken)
    {
        if (!await EnsureAuthorityAsync(task, lease, cancellationToken).ConfigureAwait(false)) return;
        await ExecuteHeldLeaseAsync(lease,
                databaseOptions.Value.Provider == DatabaseProvider.SqlServer
                    ? ReportingExportTaskSql.CompleteSucceededSqlServer
                    : ReportingExportTaskSql.CompleteSucceeded,
                ReportingSqlParameters.Create(
                    ("Id", task.Id),
                    ("LeaseId", task.LeaseId),
                    ("NowUtc", clock.UtcNow),
                    ("StatusKey", ReportingExportTaskStatusKeys.Succeeded),
                    ("OutputFileId", outputFileId),
                    ("OutputFileName", outputFileName),
                    ("RowCount", rowCount),
                    ("CompletedAtUtc", clock.UtcNow)),
                cancellationToken)
            .ConfigureAwait(false);
    }

    /// <summary>按当前租约写入失败；已被抢走租约时停止。</summary>
    /// <param name="task">领取快照。</param>
    /// <param name="rowCount">已收集行数。</param>
    /// <param name="errorCode">稳定错误码。</param>
    /// <param name="errorMessage">失败说明。</param>
    /// <param name="cancellationToken">取消令牌。</param>
    private async Task CompleteFailedAsync(
        ReportingExportTaskRecord task,
        ExecutionLeaseMonitor lease,
        int rowCount,
        string errorCode,
        string errorMessage,
        CancellationToken cancellationToken)
    {
        await ExecuteHeldLeaseAsync(lease,
                databaseOptions.Value.Provider == DatabaseProvider.SqlServer
                    ? ReportingExportTaskSql.CompleteFailedSqlServer
                    : ReportingExportTaskSql.CompleteFailed,
                ReportingSqlParameters.Create(
                    ("Id", task.Id),
                    ("LeaseId", task.LeaseId),
                    ("NowUtc", clock.UtcNow),
                    ("StatusKey", ReportingExportTaskStatusKeys.Failed),
                    ("RowCount", rowCount),
                    ("ErrorCode", errorCode),
                    ("ErrorMessage", errorMessage),
                    ("CompletedAtUtc", clock.UtcNow)),
                cancellationToken)
            .ConfigureAwait(false);
    }

    /// <summary>撤权是业务终态，不能留在租约队列中反复恢复并重新取数。</summary>
    private async Task<bool> EnsureAuthorityAsync(ReportingExportTaskRecord task, ExecutionLeaseMonitor lease, CancellationToken token)
    {
        var error = await authority.ValidateAsync(task, token).ConfigureAwait(false);
        if (error is null) return true;
        await CompleteFailedAsync(task, lease, 0, error.Code, error.Message, token).ConfigureAwait(false);
        return false;
    }

    /// <summary>领取指定排队任务，供创建请求避免与 Worker 双跑。</summary>
    /// <param name="taskId">任务标识。</param>
    /// <param name="cancellationToken">取消令牌。</param>
    private async Task<ReportingExportTaskRecord?> ClaimByIdAsync(Guid taskId, CancellationToken cancellationToken)
    {
        var (claimed, _) = await ClaimCoreAsync(taskId, null, cancellationToken).ConfigureAwait(false);
        return claimed;
    }

    /// <summary>在当前租户内写入新租约，分布式库按主键跳过锁冲突。</summary>
    /// <param name="taskId">指定任务；空表示领取队列头部。</param>
    /// <param name="position">分布式 Worker 上轮提交的候选位置。</param>
    /// <param name="cancellationToken">取消令牌。</param>
    private async Task<(ReportingExportTaskRecord? Task, DistributedQueuePosition? NextPosition)> ClaimCoreAsync(
        Guid? taskId,
        DistributedQueuePosition? position,
        CancellationToken cancellationToken)
    {
        var provider = databaseOptions.Value.Provider;
        var now = clock.UtcNow;
        var leaseId = idGenerator.NewId();
        var leaseDuration = TimeSpan.FromSeconds(Math.Clamp(options.CurrentValue.LeaseSeconds, 30, 3600));
        if (provider == DatabaseProvider.SqlServer)
        {
            var statement = taskId is null
                ? ReportingExportTaskSql.ClaimQueuedSqlServer
                : ReportingExportTaskSql.ClaimByIdSqlServer;
            var claimed = await queryExecutor.QueryAsync<ReportingExportTaskRecord>(
                    statement,
                    ReportingSqlParameters.Create(
                        ("Id", taskId),
                        ("Now", now),
                        ("LeaseId", leaseId),
                        ("LeaseExpiresAtUtc", now + leaseDuration)),
                    cancellationToken)
                .ConfigureAwait(false);
            return (claimed.Count == 0 ? null : claimed[0], null);
        }

        return await transaction.ExecuteAsync<(ReportingExportTaskRecord?, DistributedQueuePosition?)>(
                async token =>
                {
                    var distributed = provider is DatabaseProvider.TiDb or DatabaseProvider.OceanBase;
                    IReadOnlyList<Guid> ids;
                    if (distributed)
                    {
                        var (id, next) = await LockDistributedAsync(provider, taskId, position, now, token).ConfigureAwait(false);
                        if (id is null) return (null, next);
                        ids = [id.Value];
                    }
                    else
                    {
                        var select = taskId is null
                            ? ReportingExportTaskSql.SelectClaimableIdsMySql
                            : ReportingExportTaskSql.SelectClaimableIdByIdMySql;
                        ids = await queryExecutor.QueryAsync<Guid>(select,
                            ReportingSqlParameters.Create(("Id", taskId), ("Now", now)), token).ConfigureAwait(false);
                    }
                    if (ids.Count == 0)
                    {
                        return (null, null);
                    }

                    var selected = ids.ToArray();
                    // NOWAIT 成功后才起算新租约，读取候选的时间不占用处理预算。
                    var claimedAt = distributed ? clock.UtcNow : now;
                    var affected = await commandExecutor.ExecuteAsync(
                            ReportingExportTaskSql.ClaimByIdsMySql,
                            ReportingSqlParameters.Create(
                                ("Ids", selected),
                                ("Now", claimedAt),
                                ("LeaseId", leaseId),
                                ("LeaseExpiresAtUtc", claimedAt + leaseDuration)),
                            token)
                        .ConfigureAwait(false);
                    var rows = await queryExecutor.QueryAsync<ReportingExportTaskRecord>(
                            ReportingExportTaskSql.SelectByIdsFor(provider),
                            ReportingSqlParameters.Create(("Ids", selected)),
                            token)
                        .ConfigureAwait(false);
                    if (distributed && (affected != 1 || rows.Count != 1 || rows[0].LeaseId != leaseId))
                        throw new InvalidOperationException("The locked reporting export did not receive the requested lease.");
                    return (rows.Count == 0 ? null : rows[0], null);
                },
                cancellationToken)
            .ConfigureAwait(false);
    }

    private async Task<(Guid? Id, DistributedQueuePosition? Position)> LockDistributedAsync(
        DatabaseProvider provider, Guid? taskId, DistributedQueuePosition? position,
        DateTimeOffset now, CancellationToken token)
    {
        Task<Guid?> LockAsync(Guid id) => DistributedQueueLocks.TryLockAsync(provider, queryExecutor,
            ReportingExportTaskSql.LockClaimableDistributed, ReportingSqlParameters.Create(("Id", id), ("Now", now)), token);

        if (taskId is { } id) return (await LockAsync(id).ConfigureAwait(false), null);

        const int limit = 16;
        var candidates = await queryExecutor.QueryAsync<DistributedQueuePosition>(
            ReportingExportTaskSql.SelectClaimableDistributed, ReportingSqlParameters.Create(
                ("Now", now), ("Limit", limit), ("AfterId", position?.Id), ("AfterCreatedAtUtc", position?.CreatedAtUtc)),
            token).ConfigureAwait(false);
        foreach (var candidate in candidates)
        {
            var locked = await LockAsync(candidate.Id).ConfigureAwait(false);
            if (locked == candidate.Id) return (locked, null);
        }

        return (null, candidates.Count == limit ? candidates[^1] : null);
    }

    /// <summary>使用创建时权限快照重建主体，避免 Worker 以空权限重跑改变导出列。</summary>
    /// <param name="task">任务快照。</param>
    private static ClaimsPrincipal RebuildPrincipal(ReportingExportTaskRecord task)
    {
        var identity = new ClaimsIdentity("reporting-export-recovery");
        // 恢复主体仅携带已验证任务的租户作用域及冻结列权限，不能继承超级管理员能力。
        identity.AddClaim(new Claim(FullNetIdentityClaimTypes.Scope, $"tenant:{task.TenantId:N}"));
        identity.AddClaim(new Claim(FullNetIdentityClaimTypes.TenantId, task.TenantId.ToString("D")));
        identity.AddClaim(new Claim(FullNetIdentityClaimTypes.Subject, task.RequestedByUserId.ToString("D")));
        IReadOnlyList<string> permissions;
        try { permissions = ReportingExportTaskMapper.DeserializePermissionCodes(task.ActorPermissionCodesJson); }
        catch (JsonException) { permissions = []; }
        foreach (var code in permissions)
        {
            if (!string.IsNullOrWhiteSpace(code))
            {
                identity.AddClaim(new Claim(FullNetIdentityClaimTypes.Permission, code));
            }
        }

        return new ClaimsPrincipal(identity);
    }

    /// <summary>绑定活动租户。</summary>
    /// <param name="tenantId">任务所属租户。</param>
    /// <param name="cancellationToken">取消令牌。</param>
    private async Task<bool> TrySetTenantScopeAsync(Guid tenantId, CancellationToken cancellationToken)
    {
        var tenant = await tenantResolver.ResolveActiveByIdAsync(tenantId, cancellationToken)
            .ConfigureAwait(false);
        if (tenant is null)
        {
            return false;
        }

        currentTenant.SetTenant(tenant);
        return true;
    }
    private async Task<int> ExecuteHeldLeaseAsync(ExecutionLeaseMonitor lease, SqlStatement statement,
        object parameters, CancellationToken cancellationToken)
    {
        await lease.StopRenewalAsync().ConfigureAwait(false);
        cancellationToken.ThrowIfCancellationRequested();
        if (parameters is IDictionary<string, object?> values) values["NowUtc"] = clock.UtcNow;
        return await transaction.ExecuteAsync(async token =>
        {
            var affected = await commandExecutor.ExecuteAsync(statement, parameters, token).ConfigureAwait(false);
            // 驱动可能在锁等待后才响应；写后复核并由本地事务回滚，不能只依赖发出前冻结的 Now。
            token.ThrowIfCancellationRequested();
            if (clock.UtcNow >= lease.ExpiresAtUtc) throw new OperationCanceledException("Execution lease expired during completion.");
            return affected;
        }, cancellationToken).ConfigureAwait(false);
    }

}
