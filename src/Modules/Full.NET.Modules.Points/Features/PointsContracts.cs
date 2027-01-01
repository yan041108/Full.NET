namespace Full.NET.Modules.Points.Features;

internal sealed record OpenProgram(Guid RequestId, string BudgetLimit, int ValidDays);
internal sealed record ProgramDecision(int Version);
internal sealed record ProgramSwitch(Guid PreviousId, int PreviousVersion, int Version);
internal sealed record SubmitGrant(Guid RequestId, Guid UserId, string Amount, string Reason);
internal sealed record SubmitAdjustment(Guid RequestId, Guid UserId, Guid? OriginalId, string Reason);
internal sealed record ReviewRequest(Guid RequestId, Guid UserId, string Amount, Guid? OriginalId, bool Approve);
internal sealed record Receipt(Guid Id, string Status);
internal sealed record ProgramSummary(Guid Id, string ProductCode, string Status, string BudgetLimit,
    string Reserved, string Issued, int ValidDays, int Version, Guid CreatedById);
internal sealed record ReviewItem(Guid Id, Guid RequestId, Guid UserId, string OperationKind,
    Guid? OriginalId, string Amount, string Reason, Guid CreatedById);
internal sealed record Wallet(Guid ProgramId, string ProductCode, string Available, string Pending,
    bool Blocked, long Version, string Frozen, string Debt);
internal sealed record WalletEntry(string SequenceNo, string EntryKind, string AvailableDelta,
    string PendingDelta, DateTimeOffset CreatedAtUtc, string FrozenDelta, string ExpiredAmount, string DebtDelta);
internal sealed record WalletBatch(Guid Id, string Remaining, DateTimeOffset ExpiresAtUtc);
internal sealed record HistoricalWallet(Guid ProgramId, DateTimeOffset CreatedAtUtc);
internal sealed record CheckResult(bool Balanced, bool BudgetBalanced, bool CanRepair, string SequenceNo);
internal sealed record Access(Guid TenantId, string Product, int Version, Guid Actor, Func<bool> StillAdmitted);
