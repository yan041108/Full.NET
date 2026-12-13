using Full.NET.Abstractions.Results;
using Full.NET.Modules.EnterpriseRequest.Contracts;
using Full.NET.Modules.EnterpriseRequest.Persistence;

namespace Full.NET.Modules.EnterpriseRequest.Generated;

/// <summary>样例单据的领域约束独立于生成产物，API 与后台导入共用。</summary>
internal sealed partial class EnterpriseRequestManagementService
{
    partial void ValidateCreateDomain(CreateEnterpriseRequestRequest request, ref Error? error)
    {
        if (!IsDraft(request.Status)) error = InvalidStatus();
    }

    partial void ValidateUpdateDomain(Guid id, UpdateEnterpriseRequestRequest request, bool aggregateWrite,
        CancellationToken cancellationToken, ref Task<Error?>? validation)
    {
        validation = ValidateDraftUpdateAsync(id, request, aggregateWrite, cancellationToken);
    }

    private async Task<Error?> ValidateDraftUpdateAsync(Guid id,
        UpdateEnterpriseRequestRequest request, bool aggregateWrite, CancellationToken cancellationToken)
    {
        if (!IsDraft(request.Status)) return InvalidStatus();
        var existing = await queries.FindByIdAsync(id, cancellationToken).ConfigureAwait(false);
        if (!existing.IsSuccess) return existing.Error;
        // 请求版本先绑定本次领域快照，不能让调用方猜测未来版本命中并发提交后的状态。
        if (request.Version != existing.Value!.Version) return InvalidVersion();
        // 相同快照之后发生提交会增加版本，生成 SQL 的版本 CAS 继续拒绝覆盖。
        if (!IsDraft(existing.Value!.Status)) return InvalidStatus();
        // 聚合事务先锁主单再改明细，此时数据库仍是旧合计。新合计在事务提交前按最终行校验。
        if (aggregateWrite) return null;
        // 单独编辑主单时，无明细的申请允许手填金额，有明细的申请须维持已有合计。
        var total = await queryExecutor.QuerySingleOrDefaultAsync<decimal?>(EnterpriseRequestLineSql.Sum,
            new Dictionary<string, object?> { ["RequestId"] = id }, cancellationToken).ConfigureAwait(false);
        return total is { } amount && amount != request.TotalAmount ? InvalidTotal() : null;
    }

    internal static Error InvalidTotal() =>
        new(ValidationErrorCodes.Failed, "The total amount must match the request lines.", ErrorType.Validation,
            new Dictionary<string, string[]> { ["TotalAmount"] = ["The total amount must match the sum of line amounts."] });

    partial void ValidateDeleteDomain(EnterpriseRequestResponse existing, long? expectedVersion, ref Error? error)
    {
        if (expectedVersion != existing.Version) error = InvalidVersion();
        else if (!IsDraft(existing.Status)) error = InvalidStatus();
    }

    private static bool IsDraft(string status) =>
        string.Equals(status, EnterpriseRequestStatusKeys.Draft, StringComparison.Ordinal);

    private static Error InvalidStatus() => new(
        EnterpriseRequestWorkflowErrorCodes.InvalidStatus,
        "Only draft requests can be created, edited or deleted through ordinary writes.",
        ErrorType.Conflict);

    private static Error InvalidVersion() => new(
        EnterpriseRequestErrorCodes.VersionConflict,
        "The resource was updated concurrently.",
        ErrorType.Conflict);
}

/// <summary>新增和修改都按实际保存的明细验算，校验失败时主单和所有明细一并回滚。</summary>
internal sealed partial class EnterpriseRequestAggregateService
{
    partial void ValidateAggregateDomain(EnterpriseRequestResponse master, IReadOnlyList<EnterpriseRequestDetailResponse> rows, ref Error? error)
    {
        if (rows.Count > 0 && rows.Sum(row => row.LineAmount) != master.TotalAmount)
            error = EnterpriseRequestManagementService.InvalidTotal();
    }
}
