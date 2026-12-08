namespace FamilyOS.Domain.Finance;

/// <summary>Supported currencies for the finance module. v1 is USD-only.</summary>
public enum FinanceCurrency
{
    Usd = 0,
    /// <summary>Whole reward points converted using the household Star rate.</summary>
    Stars = 1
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
    Adjustment = 5,
    /// <summary>Bill payment drawn from an envelope.</summary>
    BillPayment = 6,
    TaskReward = 7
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

/// <summary>Where an envelope's dollars live in the real world.</summary>
public enum EnvelopeBackingKind
{
    /// <summary>Household cash / wallet (no bank account).</summary>
    Cash = 0,
    /// <summary>Backed by a tracked PhysicalAccount (checking, savings, etc.).</summary>
    PhysicalAccount = 1
}

public enum PhysicalAccountType
{
    Checking = 0,
    Savings = 1,
    Cash = 2,
    Credit = 3,
    Other = 4
}

public enum PhysicalAccountStatus
{
    Active = 0,
    Archived = 1
}

public enum BillStatus
{
    Active = 0,
    Paused = 1,
    Ended = 2
}

public enum BillCadence
{
    Weekly = 0,
    BiWeekly = 1,
    Monthly = 2,
    Quarterly = 3,
    Yearly = 4,
    OneTime = 5
}
