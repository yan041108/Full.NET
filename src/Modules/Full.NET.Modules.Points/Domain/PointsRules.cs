using System.Globalization;
using Full.NET.Modules.Points.Persistence;

namespace Full.NET.Modules.Points.Domain;

/// <summary>运营发放使用正整数，拒绝指数、符号、空白、超长和非规范的重复表示。</summary>
internal static class PointsRules
{
    internal static bool TryAmount(string? value, out long amount)
    {
        amount = 0;
        return value is { Length: > 0 and <= 19 } && value[0] != '0'
            && long.TryParse(value, NumberStyles.None, CultureInfo.InvariantCulture, out amount) && amount > 0;
    }

    internal static bool CanReserve(ProgramRow plan, long amount) =>
        plan.Status == "Active" && amount > 0 && plan.Issued >= 0 && plan.Reserved >= 0
        && plan.BudgetLimit >= plan.Issued && plan.BudgetLimit - plan.Issued >= plan.Reserved
        && plan.BudgetLimit - plan.Issued - plan.Reserved >= amount;

    /// <summary>状态跳转和独立复核绑定同一张不可变的预算申请。</summary>
    internal static bool Allows(ProgramRow plan, Guid actor, string next) =>
        (plan.Status, next) switch
        {
            ("Draft", "Active") => actor != plan.CreatedById,
            ("Active", "Paused") or ("Paused", "Active") or ("Paused", "Clearing")
                or ("Clearing", "Archived") => true,
            _ => false
        };
}

/// <summary>按连续流水重放。缺行、乱序、越界或中间余额为负都不能直接修复快照。</summary>
internal sealed class WalletReplay
{
    internal long Sequence { get; private set; }
    internal long Available { get; private set; }
    internal long Frozen { get; private set; }
    internal long Pending { get; private set; }
    internal long Debt { get; private set; }

    internal bool Append(LedgerRow entry)
    {
        if (entry.SequenceNo != Sequence + 1)
            return false;
        var available = (Int128)Available + entry.AvailableDelta;
        var frozen = (Int128)Frozen + entry.FrozenDelta;
        if (frozen < 0 || frozen > long.MaxValue || entry.ExpiredAmount < 0)
            return false;
        var debt = (Int128)Debt + entry.DebtDelta;
        if (debt < 0 || debt > long.MaxValue || !(entry.EntryKind switch
        {
            "Debt" => entry.DebtDelta > 0 && entry.AvailableDelta == 0,
            "DebtOffset" => entry.DebtDelta < 0 && entry.AvailableDelta == entry.DebtDelta,
            "DebtCleared" => entry.DebtDelta < 0 && entry.AvailableDelta == 0,
            _ => entry.DebtDelta == 0
        }))
            return false;
        var pending = (Int128)Pending + entry.PendingDelta;
        if (available < 0 || pending < 0 || available > long.MaxValue || pending > long.MaxValue)
            return false;
        Available = (long)available;
        Frozen = (long)frozen;
        Pending = (long)pending;
        Debt = (long)debt;
        Sequence++;
        return true;
    }
}
