namespace Full.NET.Modules.Points.Persistence;

internal sealed record ProgramRow(
    Guid Id,
    Guid TenantId,
    string ProductCode,
    Guid SlotId,
    Guid RequestId,
    Guid CreatedById,
    Guid? ApprovedById,
    long BudgetLimit,
    long Reserved,
    long Issued,
    int ValidDays,
    string Status,
    int AdmissionVersion,
    int Version,
    DateTimeOffset CreatedAtUtc);

internal sealed record AccountRow(
    Guid Id,
    Guid TenantId,
    string ProductCode,
    Guid ProgramId,
    Guid UserId,
    long Available,
    long Pending,
    long SequenceNo,
    int IsBlocked,
    int Version,
    long Frozen = 0);

internal sealed record RequestRow(
    Guid Id,
    Guid TenantId,
    string ProductCode,
    Guid ProgramId,
    Guid UserId,
    Guid RequestId,
    string OperationKind,
    Guid? OriginalId,
    long Amount,
    string Reason,
    Guid CreatedById,
    Guid? ApprovedById,
    string Status,
    int AdmissionVersion,
    DateTimeOffset CreatedAtUtc,
    DateTimeOffset? DecisionAtUtc);

internal sealed record BatchRow(
    Guid Id,
    Guid TenantId,
    string ProductCode,
    Guid ProgramId,
    Guid UserId,
    Guid GrantId,
    long Remaining,
    DateTimeOffset ExpiresAtUtc);

internal sealed record LedgerRow(
    Guid Id,
    Guid TenantId,
    string ProductCode,
    Guid ProgramId,
    Guid UserId,
    Guid AccountId,
    long SequenceNo,
    Guid ActionId,
    Guid? ActorId,
    string EntryKind,
    long AvailableDelta,
    long PendingDelta,
    DateTimeOffset CreatedAtUtc,
    long FrozenDelta = 0,
    long ExpiredAmount = 0,
    long DebtDelta = 0);

internal sealed record HoldRow(Guid Id, Guid TenantId, string ProductCode, Guid ProgramId, Guid UserId,
    Guid OrderId, long Amount, string Status, DateTimeOffset CreatedAtUtc);

internal sealed record AllocationRow(Guid BatchId, long Amount, long Remaining, DateTimeOffset ExpiresAtUtc);

internal sealed record ProofRow(Guid EvidenceId, string Kind);
