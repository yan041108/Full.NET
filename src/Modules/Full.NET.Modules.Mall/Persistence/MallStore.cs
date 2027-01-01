using Full.NET.Data.Abstractions;
using Microsoft.Extensions.Options;

namespace Full.NET.Modules.Mall.Persistence;

internal sealed record SkuRow(
    Guid Id,
    Guid TenantId,
    string ProductCode,
    Guid RequestId,
    Guid CreatedById,
    string Category,
    string Title,
    long Price,
    long Capacity,
    long Reserved,
    long Sold,
    int IsListed,
    int Version,
    DateTimeOffset CreatedAtUtc);

internal sealed record RevocationRow(Guid Id);

internal sealed record OrderRow(
    Guid Id,
    Guid TenantId,
    string ProductCode,
    Guid ProgramId,
    Guid UserId,
    Guid RequestId,
    Guid SkuId,
    Guid SlotId,
    int Version,
    int AdmissionVersion,
    long Price,
    string Status,
    Guid EvidenceId,
    DateTimeOffset CreatedAtUtc,
    string Title);

/// <summary>所有写入都在调用者的商城事务内执行。条件竞争失败时回滚整笔预占。</summary>
internal sealed class MallStore(IQueryExecutor queries, ICommandExecutor commands, IOptions<DatabaseOptions> options)
{
    internal bool Fetch => options.Value.Provider is DatabaseProvider.SqlServer or DatabaseProvider.Oracle;

    internal static Dictionary<string, object?> Args(string product, params (string Key, object? Value)[] fields)
    {
        var values = new Dictionary<string, object?> { ["ProductCode"] = product };
        foreach (var (key, value) in fields)
            values.Add(key, value);
        return values;
    }

    internal Task<T?> OneAsync<T>(SqlStatement sql, Dictionary<string, object?> args, CancellationToken token) =>
        queries.QuerySingleOrDefaultAsync<T>(sql, args, token);

    internal Task<IReadOnlyList<T>> ListAsync<T>(SqlStatement sql, Dictionary<string, object?> args, CancellationToken token) =>
        queries.QueryAsync<T>(sql, args, token);

    internal async Task WriteAsync(SqlStatement sql, Dictionary<string, object?> args, CancellationToken token)
    {
        if (await commands.ExecuteAsync(sql, args, token).ConfigureAwait(false) != 1)
            throw new MallConflictException();
    }

    internal Task<SkuRow?> SkuAsync(string product, Guid id, CancellationToken token) =>
        OneAsync<SkuRow>(MallSql.BySku, Args(product, ("Id", id)), token);

    internal Task<OrderRow?> OrderAsync(string product, Guid id, CancellationToken token) =>
        OneAsync<OrderRow>(MallSql.ByOrder, Args(product, ("Id", id)), token);

    internal Task InsertAsync(SkuRow row, string body, CancellationToken token) =>
        WriteAsync(MallSql.AddSku, Args(row.ProductCode,
            ("Id", row.Id),
            ("RequestId", row.RequestId),
            ("CreatedById", row.CreatedById),
            ("Category", row.Category),
            ("Title", row.Title),
            ("BodyText", body),
            ("Price", row.Price),
            ("Capacity", row.Capacity),
            ("Reserved", row.Reserved),
            ("Sold", row.Sold),
            ("IsListed", row.IsListed),
            ("Version", row.Version),
            ("CreatedAtUtc", row.CreatedAtUtc)), token);

    internal Task InsertAsync(OrderRow row, CancellationToken token) =>
        WriteAsync(MallSql.AddOrder, Args(row.ProductCode,
            ("Id", row.Id),
            ("ProgramId", row.ProgramId),
            ("UserId", row.UserId),
            ("RequestId", row.RequestId),
            ("SkuId", row.SkuId),
            ("SlotId", row.SlotId),
            ("Version", row.Version),
            ("AdmissionVersion", row.AdmissionVersion),
            ("Price", row.Price),
            ("Status", row.Status),
            ("EvidenceId", row.EvidenceId),
            ("CreatedAtUtc", row.CreatedAtUtc)), token);
}

internal sealed class MallConflictException : Exception;
