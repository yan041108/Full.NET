using System.Text.Json;
using Full.NET.Abstractions.Results;
using Full.NET.Modules.DataApproval.Contracts;
using Full.NET.Modules.SerialNumbers.Contracts;

namespace Full.NET.Modules.SerialNumbers.Features.DataApprovalBridge;

/// <summary>流水号拥有业务快照和应用，审批模块只依赖自己定义的场景端口。</summary>
internal sealed class SerialRuleApprovalScenarioHandler(
    ISerialRuleChangeApprovalSource source,
    ISerialRuleChangeApprovalApplier update,
    ISerialRuleStatusApprovalApplier status) : IDataApprovalScenarioHandler
{
    public bool Supports(string scenarioKey) => scenarioKey is
        DataApprovalScenarioKeys.SerialRuleHostUpdate or DataApprovalScenarioKeys.SerialRuleHostDisable or DataApprovalScenarioKeys.SerialRuleHostEnable;

    public async Task<Result<string>> GetSnapshotAsync(string scenarioKey, Guid targetEntityId, string proposedChangeJson, CancellationToken cancellationToken)
    {
        var result = await source.GetSnapshotAsync(targetEntityId, cancellationToken).ConfigureAwait(false);
        if (!result.IsSuccess) return Result<string>.Failure(result.Error!);
        var before = result.Value!;
        // 预审与最终应用都核对版本和方向。客户端不能通过快照额外声明启用状态或借更新切换状态。
        try
        {
            using var current = JsonDocument.Parse(before.SnapshotJson);
            using var proposal = JsonDocument.Parse(proposedChangeJson);
            var value = proposal.RootElement;
            var enabled = current.RootElement.GetProperty("isEnabled").GetBoolean();
            if (value.ValueKind != JsonValueKind.Object) return Invalid();
            if (scenarioKey == DataApprovalScenarioKeys.SerialRuleHostUpdate)
            {
                if (value.TryGetProperty("isEnabled", out var state) &&
                    (state.ValueKind is not (JsonValueKind.True or JsonValueKind.False) || state.GetBoolean() != enabled)) return Invalid();
            }
            else
            {
                if (value.EnumerateObject().Count() != 1 || !value.TryGetProperty("version", out var version) ||
                    version.ValueKind != JsonValueKind.Number || !version.TryGetInt64(out var expected) ||
                    enabled == (scenarioKey == DataApprovalScenarioKeys.SerialRuleHostEnable)) return Invalid();
                if (expected != current.RootElement.GetProperty("version").GetInt64())
                    return Result<string>.Failure(new Error(SerialNumberErrorCodes.RuleVersionConflict,
                        "The serial number rule version is out of date.", ErrorType.Conflict));
            }
            return Result<string>.Success(before.SnapshotJson);
        }
        catch (JsonException) { return Invalid(); }

        static Result<string> Invalid() => Result<string>.Failure(new Error(SerialNumberErrorCodes.RuleInvalid,
            "The proposed rule change is invalid for this scenario.", ErrorType.Validation));
    }

    public async Task<Result<bool>> ApplyAsync(string scenarioKey, Guid targetEntityId, string snapshotJson,
        Guid actorUserId, string idempotencyKey, CancellationToken cancellationToken)
    {
        var result = scenarioKey == DataApprovalScenarioKeys.SerialRuleHostUpdate
            ? await update.ApplyApprovedUpdateAsync(targetEntityId, snapshotJson, actorUserId, idempotencyKey, cancellationToken).ConfigureAwait(false)
            : await status.ApplyApprovedStatusAsync(scenarioKey == DataApprovalScenarioKeys.SerialRuleHostEnable, targetEntityId, snapshotJson, actorUserId, idempotencyKey, cancellationToken).ConfigureAwait(false);
        return result.IsSuccess ? Result<bool>.Success(true) : Result<bool>.Failure(result.Error!);
    }
}
