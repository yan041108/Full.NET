using Full.NET.Modules.Points.Contracts;
using Full.NET.Data.Abstractions;
using Microsoft.Extensions.Options;

namespace Full.NET.Modules.Points.Persistence;

// 各提供程序的 SUM 可能返回 Int32、Int64 或 Decimal。通过列映射转成整数，避免依赖构造器精确类型匹配。
internal sealed class CampaignSpendRow
{
    public long Reserved { get; init; }
    public long Issued { get; init; }
    public long Conflicts { get; init; }
}

/// <summary>只允许传入已经解析的产品，所有条件写入必须命中唯一目标。</summary>
internal sealed class PointsStore(IQueryExecutor queries, ICommandExecutor commands, IOptions<DatabaseOptions> database) : ICampaignSpendReader
{
    internal bool UsesFetch => database.Value.Provider is DatabaseProvider.SqlServer or DatabaseProvider.Oracle;

    internal static Dictionary<string, object?> Parameters(string product, params (string Key, object? Value)[] values)
    {
        var result = new Dictionary<string, object?>(StringComparer.Ordinal) { ["ProductCode"] = product };
        foreach (var (key, value) in values)
            result.Add(key, value);
        return result;
    }

    internal Task<T?> OneAsync<T>(SqlStatement statement, Dictionary<string, object?> parameters, CancellationToken token) =>
        queries.QuerySingleOrDefaultAsync<T>(statement, parameters, token);

    internal Task<IReadOnlyList<T>> ListAsync<T>(SqlStatement statement, Dictionary<string, object?> parameters, CancellationToken token) =>
        queries.QueryAsync<T>(statement, parameters, token);

    internal async Task WriteAsync(SqlStatement statement, Dictionary<string, object?> parameters, CancellationToken token)
    {
        if (await commands.ExecuteAsync(statement, parameters, token).ConfigureAwait(false) != 1)
            throw new PointsConcurrencyException();
    }

    internal Task InsertAsync(ProgramRow item, CancellationToken token) =>
        WriteAsync(PointsSql.InsertProgram, Parameters(item.ProductCode,
            ("Id", item.Id),
            ("SlotId", item.SlotId),
            ("RequestId", item.RequestId),
            ("CreatedById", item.CreatedById),
            ("ApprovedById", item.ApprovedById),
            ("BudgetLimit", item.BudgetLimit),
            ("Reserved", item.Reserved),
            ("Issued", item.Issued),
            ("ValidDays", item.ValidDays),
            ("Status", item.Status),
            ("AdmissionVersion", item.AdmissionVersion),
            ("Version", item.Version),
            ("CreatedAtUtc", item.CreatedAtUtc)), token);

    internal Task InsertAsync(AccountRow item, CancellationToken token) =>
        WriteAsync(PointsSql.InsertAccount, Parameters(item.ProductCode,
            ("Id", item.Id),
            ("ProgramId", item.ProgramId),
            ("UserId", item.UserId),
            ("Available", item.Available),
            ("Frozen", item.Frozen),
            ("Pending", item.Pending),
            ("SequenceNo", item.SequenceNo),
            ("IsBlocked", item.IsBlocked),
            ("Version", item.Version)), token);

    public async Task<CampaignSpend> ReadAsync(string productCode, Guid programId, CampaignApproval campaign, CancellationToken token)
    {
        var row = await OneAsync<CampaignSpendRow>(PointsSql.CampaignSpend, Parameters(productCode, ("ProgramId", programId),
            ("CampaignId", campaign.CampaignId), ("CampaignLimit", campaign.BudgetLimit)), token).ConfigureAwait(false)
            ?? throw new InvalidOperationException("points.campaign.usage_missing");
        return new(row.Reserved, row.Issued, row.Conflicts);
    }

    internal Task InsertAsync(RequestRow item, CancellationToken token, int? activityDate = null, CampaignApproval? campaign = null) =>
        WriteAsync(PointsSql.InsertRequest, Parameters(item.ProductCode,
            ("Id", item.Id),
            ("ProgramId", item.ProgramId),
            ("UserId", item.UserId),
            ("RequestId", item.RequestId),
            ("ActivityDate", activityDate),
            ("CampaignId", campaign?.CampaignId),
            ("CampaignLimit", campaign?.BudgetLimit),
            ("OperationKind", item.OperationKind),
            ("OriginalId", item.OriginalId),
            ("Amount", item.Amount),
            ("Reason", item.Reason),
            ("CreatedById", item.CreatedById),
            ("ApprovedById", item.ApprovedById),
            ("Status", item.Status),
            ("AdmissionVersion", item.AdmissionVersion),
            ("CreatedAtUtc", item.CreatedAtUtc),
            ("DecisionAtUtc", item.DecisionAtUtc)), token);

    internal Task InsertAsync(BatchRow item, CancellationToken token) =>
        WriteAsync(PointsSql.InsertBatch, Parameters(item.ProductCode,
            ("Id", item.Id),
            ("ProgramId", item.ProgramId),
            ("UserId", item.UserId),
            ("GrantId", item.GrantId),
            ("Remaining", item.Remaining),
            ("ExpiresAtUtc", item.ExpiresAtUtc)), token);

    internal Task InsertAsync(LedgerRow item, CancellationToken token) =>
        WriteAsync(PointsSql.InsertLedger, Parameters(item.ProductCode,
            ("Id", item.Id),
            ("ProgramId", item.ProgramId),
            ("UserId", item.UserId),
            ("AccountId", item.AccountId),
            ("SequenceNo", item.SequenceNo),
            ("ActionId", item.ActionId),
            ("ActorId", item.ActorId),
            ("EntryKind", item.EntryKind),
            ("AvailableDelta", item.AvailableDelta),
            ("PendingDelta", item.PendingDelta),
            ("FrozenDelta", item.FrozenDelta),
            ("ExpiredAmount", item.ExpiredAmount),
            ("CreatedAtUtc", item.CreatedAtUtc)), token);
}

internal sealed class PointsConcurrencyException : Exception;
