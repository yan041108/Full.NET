using Full.NET.Abstractions.Time;
using Full.NET.Data.Abstractions;
using Microsoft.Extensions.Options;

namespace Full.NET.Modules.Document.Persistence;

/// <summary>访问 Host 版本保留设置的单例记录，通过固定主键和版本约束协调写入。</summary>
internal sealed class DocumentVersionRetentionSettingRepository(
    IQueryExecutor queryExecutor,
    ICommandExecutor commandExecutor,
    IClock clock,
    IOptions<DatabaseOptions> databaseOptions)
{
    /// <summary>读取数据库中的 Host 保留设置，不回退到进程配置。</summary>
    /// <param name="cancellationToken">查询取消令牌。</param>
    /// <returns>已保存的设置；尚未初始化时为 <see langword="null"/>。</returns>
    public Task<DocumentVersionRetentionSettingRecord?> GetHostAsync(CancellationToken cancellationToken) =>
        queryExecutor.QuerySingleOrDefaultAsync<DocumentVersionRetentionSettingRecord>(
            DocumentVersionRetentionSettingSql.SelectHost,
            DocumentSqlParameters.Create(),
            cancellationToken);

    /// <summary>仅在数据库状态与调用方观察的版本一致时写入设置。</summary>
    /// <param name="minimumRetainedVersionsPerItem">每个文档保留的最少版本数。</param>
    /// <param name="maximumRetainedHistoryVersions">保留的历史版本上限。</param>
    /// <param name="pollSeconds">后台清理轮询间隔（秒）。</param>
    /// <param name="batchSize">单轮清理批量上限。</param>
    /// <param name="version">期望版本；零只允许初始化，不能覆盖已保存的设置。</param>
    /// <param name="cancellationToken">写入取消令牌。</param>
    /// <returns>恰好写入一行时为真；并发初始化或版本不匹配时为假。</returns>
    public async Task<bool> TrySaveHostAsync(
        int minimumRetainedVersionsPerItem,
        int maximumRetainedHistoryVersions,
        int pollSeconds,
        int batchSize,
        long version,
        CancellationToken cancellationToken)
    {
        // 旧请求只能初始化。固定主键使两个首次写入由数据库唯一约束裁决，禁止覆盖胜出者。
        if (version == 0 && await GetHostAsync(cancellationToken).ConfigureAwait(false) is not null)
        {
            return false;
        }

        var statement = databaseOptions.Value.Provider switch
        {
            DatabaseProvider.SqlServer => version == 0
                ? DocumentVersionRetentionSettingSql.InsertSqlServer
                : DocumentVersionRetentionSettingSql.UpdateSqlServer,
            DatabaseProvider.MySql or DatabaseProvider.PostgreSql or DatabaseProvider.Oracle => version == 0
                ? DocumentVersionRetentionSettingSql.InsertMySql
                : DocumentVersionRetentionSettingSql.UpdateMySql,
            _ => throw new InvalidOperationException("The configured database provider is not supported."),
        };

        try
        {
            return await commandExecutor.ExecuteAsync(
                statement,
                DocumentSqlParameters.Create(
                    ("Id", DocumentVersionRetentionSettingSql.HostRowId),
                    ("MinimumRetainedVersionsPerItem", minimumRetainedVersionsPerItem),
                    ("MaximumRetainedHistoryVersions", maximumRetainedHistoryVersions),
                    ("PollSeconds", pollSeconds),
                    ("BatchSize", batchSize),
                    ("Version", version),
                    ("UpdatedAtUtc", clock.UtcNow)),
                cancellationToken).ConfigureAwait(false) == 1;
        }
        catch (DataCommandException exception) when (version == 0 && exception.Kind == DataCommandFailureKind.UniqueConstraint)
        {
            return false;
        }
    }
}
