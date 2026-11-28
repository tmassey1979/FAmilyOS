namespace FamilyOS.Domain.Finance;

/// <summary>Supported currencies for the finance module. v1 is USD-only.</summary>
public enum FinanceCurrency
{
    Usd = 0
}

public enum EnvelopeStatus
{
    Active = 0,
    Archived = 1
}

/// <summary>
/// Ledger entry kinds. All movements are recorded immutably.
/// </summary>
public enum LedgerEntryKind
{
    /// <summary>Initial funding or top-up into an envelope (from unallocated / external).</summary>
    Fund = 0,
    /// <summary>Expense drawn from an envelope.</summary>
    Expense = 1,
    /// <summary>Transfer between two envelopes (appears as pair of linked entries).</summary>
    TransferOut = 2,
    TransferIn = 3,
    /// <summary>Recurring or one-time allowance payout into a member envelope.</summary>
    AllowancePayout = 4,
    /// <summary>Manual adjustment (owner-only; requires reason).</summary>
    Adjustment = 5
}

public enum AllowanceStatus
{
    Active = 0,
    Paused = 1,
    Ended = 2
}

public enum AllowanceCadence
{
    Weekly = 0,
    BiWeekly = 1,
    Monthly = 2
}
