using Full.NET.Modules.Ai.Diagnostics;
using Full.NET.Abstractions.Results;
using Full.NET.Abstractions.Time;
using Full.NET.Abstractions.Tenancy;
using Full.NET.Data.Abstractions;
using Full.NET.Modules.Ai.Persistence;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace Full.NET.Modules.Ai.Knowledge;

/// <summary>每个候选独立恢复租户、竞争租约并调用原会话消费者。</summary>
internal sealed class AiKnowledgeIndexWorkerCoordinator(IQueryExecutor query, IDataTransactionState transactions,
    IServiceScopeFactory scopes, IClock clock, IOptions<DatabaseOptions> database, IOptions<AiKnowledgeIndexWorkerOptions> options,
    ILogger<AiKnowledgeIndexWorkerCoordinator> logger, IOptions<AiKnowledgePdfRuntimeOptions>? pdfOptions = null,
    IOptions<AiKnowledgeDocxRuntimeOptions>? docxOptions = null, IOptions<AiKnowledgeDocumentRuntimeOptions>? documentOptions = null)
{
    internal async Task<int> ProcessPendingAsync(CancellationToken token)
    {
        Guard(token);
        var configuration = options.Value;
        if (configuration.BatchSize is < 1 or > 32 || configuration.PollMilliseconds is < 250 or > 60000)
            throw new InvalidOperationException("Knowledge worker configuration is outside its bounds.");
        if (!configuration.Enabled) return 0;
        var pdf = pdfOptions?.Value ?? new AiKnowledgePdfRuntimeOptions();
        var docx = docxOptions?.Value ?? new AiKnowledgeDocxRuntimeOptions();
        var documents = documentOptions?.Value ?? new AiKnowledgeDocumentRuntimeOptions();
        var statement = database.Value.Provider switch
        {
            DatabaseProvider.SqlServer => AiKnowledgeIndexWorkerSql.ScanSqlServer,
            DatabaseProvider.MySql or DatabaseProvider.PostgreSql or DatabaseProvider.Oracle => AiKnowledgeIndexWorkerSql.ScanMySql,
            _ => throw new InvalidOperationException("Unsupported knowledge worker provider."),
        };
        var rows = await query.QueryAsync<AiKnowledgeIndexWorkerRecord>(statement,
            new Dictionary<string, object?> { ["BatchSize"] = configuration.BatchSize, ["Now"] = clock.UtcNow, ["PdfEnabled"] = pdf.Enabled ? 1 : 0, ["DocxEnabled"] = docx.Enabled ? 1 : 0, ["DocumentsEnabled"] = documents.Enabled ? 1 : 0 }, token).ConfigureAwait(false);
        Guard(token);
        if (rows.Count > configuration.BatchSize) throw new InvalidOperationException("Knowledge scan exceeded its bound.");
        var acquired = 0;
        foreach (var row in rows)
        {
            Guard(token);
            if (row.TaskId == Guid.Empty || row.KnowledgeBaseId == Guid.Empty || row.DocumentId == Guid.Empty || row.VersionId == Guid.Empty
                || row.OwnerUserId == Guid.Empty || row.TenantId == Guid.Empty || row.DocumentVersion <= 0 || row.KnowledgeBaseVersion <= 0
                || (row.FaqRevisionId.HasValue ? row.ContentType != "text/plain" || row.ParsingPolicyKey != Domain.AiKnowledgeFaqIndexContent.FormatKey
                    : AiKnowledgeDocumentFormats.Policy(row.ContentType, row.ParsingPolicyKey) is null)) continue;
            // 候选来自固定服务端扫描；每个任务重新创建上下文，不能污染父级或复用另一租户的 DbSession。
            await using var scope = scopes.CreateAsyncScope();
            var provider = scope.ServiceProvider;
            var tenant = provider.GetRequiredService<ICurrentTenantContextWriter>();
            if (row.TenantId is { } tenantId) tenant.SetTenant(new(tenantId, tenantId.ToString("N"), tenantId.ToString("N")));
            else tenant.SetHost();
            var childTransactions = provider.GetRequiredService<IDataTransactionState>();
            Guard(token, childTransactions);
            var tasks = provider.GetRequiredService<AiKnowledgeIndexTaskStore>();
            var binding = new AiKnowledgeIndexTaskBinding(row.KnowledgeBaseId, row.DocumentId, row.VersionId, row.DocumentVersion, row.KnowledgeBaseVersion, row.OwnerUserId);
            var held = await tasks.AcquireAsync(binding, row.TaskId, token, documents.Supports(row.ContentType) ? 180 : 30).ConfigureAwait(false);
            Guard(token, childTransactions);
            if (held?.LeaseToken is not { } leaseToken) continue;
            acquired++;
            // 同一任务作用域只接收消费者已经验证的快照，内层退出后仍覆盖本层失败记录。
            using var correlation = provider.GetRequiredService<AiBackgroundLogCorrelation>().BeginCapture();
            var dispatchRead = false;
            try
            {
                // 扫描只引导作用域；领取后从权威任务读取冻结身份，人工输入不能被 MIME 路由送回原文解析。
                var source = await tasks.ReadDispatchAsync(binding, row.TaskId, leaseToken, token).ConfigureAwait(false);
                dispatchRead = true;
                Guard(token, childTransactions);
                var completed = false;
                if (source is not null && source.ContentType == row.ContentType && source.ParsingPolicyKey == row.ParsingPolicyKey && source.FaqRevisionId == row.FaqRevisionId)
                    completed = source.CorrectionRevisionId.HasValue
                    ? await provider.GetRequiredService<AiKnowledgeCorrectionPersistenceService>().ExecuteGenerationAsync(binding, row.TaskId, leaseToken, token).ConfigureAwait(false)
                    : documents.Supports(source.ContentType)
                    ? await provider.GetRequiredService<AiKnowledgeIndexDocumentPersistenceService>().ExecuteGenerationAsync(binding, row.TaskId, leaseToken, token).ConfigureAwait(false)
                    : source.ContentType == "application/pdf"
                    ? await provider.GetRequiredService<AiKnowledgeIndexPdfPersistenceService>().ExecuteGenerationAsync(binding, row.TaskId, leaseToken, token).ConfigureAwait(false)
                    : source.ContentType == Domain.AiKnowledgeFilePolicy.DocxContentType
                    ? await provider.GetRequiredService<AiKnowledgeIndexDocumentPersistenceService>().ExecuteGenerationAsync(binding, row.TaskId, leaseToken, token).ConfigureAwait(false)
                    : await provider.GetRequiredService<AiKnowledgeIndexPersistenceService>().ExecuteTextGenerationAsync(binding, row.TaskId, leaseToken, token).ConfigureAwait(false);
                Guard(token, childTransactions);
                if (!completed) await FailAsync(tasks, binding, row.TaskId, leaseToken, token).ConfigureAwait(false);
            }
            catch (OperationCanceledException) when (token.IsCancellationRequested)
            {
                // 关闭时保留持租约状态；已派发费用由原消费者独立结算，不免费重发缺失向量。
                throw;
            }
            catch (AiKnowledgeDocumentParsingException exception)
            {
                Guard(token, childTransactions);
                await tasks.FailAsync(binding, row.TaskId, leaseToken, exception.Failure, token).ConfigureAwait(false);
            }
            catch (ServiceCapacityExceededException) when (!dispatchRead)
            {
                // 派发读取尚未完成，保留原租约，由宿主退避及到期接管路径恢复。
                throw;
            }
            catch (Exception exception)
            {
                Guard(token, childTransactions);
                await FailAsync(tasks, binding, row.TaskId, leaseToken, token).ConfigureAwait(false);
                // 只记录固定类别与稳定码，不把异常类型名、正文、SQL 或凭据写入日志。
                AiFailureLog.Write(logger, LogLevel.Warning, AiFailureStage.KnowledgeIndex, exception, row.TaskId);
            }
        }
        return acquired;
    }

    private static async Task FailAsync(AiKnowledgeIndexTaskStore tasks, AiKnowledgeIndexTaskBinding binding, Guid taskId, Guid leaseToken, CancellationToken token)
    {
        // 拒绝原因不能由消费者返回的 false 猜测；旧租约或旧来源不得写回覆盖新的代次。
        await tasks.FailAsync(binding, taskId, leaseToken, AiKnowledgeIndexFailure.IndexUnavailable, token).ConfigureAwait(false);
    }

    private void Guard(CancellationToken token, IDataTransactionState? child = null)
    {
        token.ThrowIfCancellationRequested();
        if (transactions.HasTransaction || child?.HasTransaction == true) throw new InvalidOperationException("Knowledge worker cannot run inside a transaction.");
    }
}
