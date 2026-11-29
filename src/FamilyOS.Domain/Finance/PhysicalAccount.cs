using FamilyOS.Domain.Common;

namespace FamilyOS.Domain.Finance;

/// <summary>
/// Real-world money container the household tracks: checking, savings, cash drawer, etc.
/// Not a bank link — book balance is maintained manually (or later via import).
/// Envelopes may be backed by a physical account; income deposits land here first.
/// </summary>
public class PhysicalAccount : Entity
{
    public Guid FamilyId { get; private set; }
    public string Name { get; private set; } = string.Empty;
    public PhysicalAccountType AccountType { get; private set; } = PhysicalAccountType.Checking;
    public PhysicalAccountStatus Status { get; private set; } = PhysicalAccountStatus.Active;

    /// <summary>Optional bank / institution label (e.g. "Chase").</summary>
    public string? Institution { get; private set; }

    /// <summary>Optional last-4 digits for display only — never full account numbers.</summary>
    public string? LastFour { get; private set; }

    /// <summary>Book balance in minor units (cents).</summary>
    public long BalanceMinor { get; private set; }

    public FinanceCurrency Currency { get; private set; } = FinanceCurrency.Usd;

    /// <summary>When true, this account is a typical place income is deposited.</summary>
    public bool IsIncomeAccount { get; private set; }

    public Guid CreatedByMemberId { get; private set; }
    public string? Notes { get; private set; }

    private PhysicalAccount() { }

    public static PhysicalAccount Create(
        Guid familyId,
        string name,
        Guid createdByMemberId,
        PhysicalAccountType accountType = PhysicalAccountType.Checking,
        long initialBalanceMinor = 0,
        string? institution = null,
        string? lastFour = null,
        bool isIncomeAccount = false,
        string? notes = null)
    {
        if (familyId == Guid.Empty)
            throw new ArgumentException("FamilyId is required.", nameof(familyId));
        if (string.IsNullOrWhiteSpace(name))
            throw new ArgumentException("Name is required.", nameof(name));
        if (createdByMemberId == Guid.Empty)
            throw new ArgumentException("CreatedByMemberId is required.", nameof(createdByMemberId));
        if (initialBalanceMinor < 0)
            throw new ArgumentException("Initial balance cannot be negative.", nameof(initialBalanceMinor));
        ValidateLastFour(lastFour);

        return new PhysicalAccount
        {
            FamilyId = familyId,
            Name = name.Trim(),
            AccountType = accountType,
            Status = PhysicalAccountStatus.Active,
            Institution = NormalizeOptional(institution),
            LastFour = NormalizeLastFour(lastFour),
            BalanceMinor = initialBalanceMinor,
            Currency = FinanceCurrency.Usd,
            IsIncomeAccount = isIncomeAccount,
            CreatedByMemberId = createdByMemberId,
            Notes = NormalizeOptional(notes)
        };
    }

    public void Rename(string name)
    {
        EnsureActive();
        if (string.IsNullOrWhiteSpace(name))
            throw new ArgumentException("Name is required.", nameof(name));
        Name = name.Trim();
        MarkUpdated();
    }

    public void SetInstitution(string? institution)
    {
        EnsureActive();
        Institution = NormalizeOptional(institution);
        MarkUpdated();
    }

    public void SetLastFour(string? lastFour)
    {
        EnsureActive();
        ValidateLastFour(lastFour);
        LastFour = NormalizeLastFour(lastFour);
        MarkUpdated();
    }

    public void SetIncomeFlag(bool isIncomeAccount)
    {
        EnsureActive();
        IsIncomeAccount = isIncomeAccount;
        MarkUpdated();
    }

    public void SetNotes(string? notes)
    {
        Notes = NormalizeOptional(notes);
        MarkUpdated();
    }

    /// <summary>Deposit income or other credit into the account book balance.</summary>
    public void RecordIncome(long amountMinor, string? memo = null)
    {
        EnsureActive();
        if (amountMinor <= 0)
            throw new ArgumentException("Income amount must be positive.", nameof(amountMinor));
        BalanceMinor += amountMinor;
        MarkUpdated();
    }

    /// <summary>Manual balance correction (reconcile to bank statement).</summary>
    public void SetBalance(long balanceMinor)
    {
        EnsureActive();
        if (balanceMinor < 0)
            throw new ArgumentException("Balance cannot be negative.", nameof(balanceMinor));
        BalanceMinor = balanceMinor;
        MarkUpdated();
    }

    /// <summary>Debit when allocating to an envelope or paying a bill from this account.</summary>
    public void Debit(long amountMinor)
    {
        EnsureActive();
        if (amountMinor <= 0)
            throw new ArgumentException("Debit amount must be positive.", nameof(amountMinor));
        if (BalanceMinor < amountMinor)
            throw new InvalidOperationException(
                $"Insufficient funds in account '{Name}'. Balance is {FormatUsd(BalanceMinor)}; " +
                $"need {FormatUsd(amountMinor)}.");
        BalanceMinor -= amountMinor;
        MarkUpdated();
    }

    /// <summary>Credit when transferring envelope funds back or receiving transfers.</summary>
    public void Credit(long amountMinor)
    {
        EnsureActive();
        if (amountMinor <= 0)
            throw new ArgumentException("Credit amount must be positive.", nameof(amountMinor));
        BalanceMinor += amountMinor;
        MarkUpdated();
    }

    public void Archive()
    {
        if (Status == PhysicalAccountStatus.Archived)
            return;
        if (BalanceMinor != 0)
            throw new InvalidOperationException(
                "Cannot archive an account with a non-zero balance. Zero it out first.");
        Status = PhysicalAccountStatus.Archived;
        MarkUpdated();
    }

    public void Reactivate()
    {
        if (Status == PhysicalAccountStatus.Active)
            return;
        Status = PhysicalAccountStatus.Active;
        MarkUpdated();
    }

    public decimal BalanceUsd => BalanceMinor / 100m;

    public static string FormatUsd(long minor) =>
        (minor / 100m).ToString("C", System.Globalization.CultureInfo.GetCultureInfo("en-US"));

    private void EnsureActive()
    {
        if (Status == PhysicalAccountStatus.Archived)
            throw new InvalidOperationException("Account is archived.");
    }

    private static void ValidateLastFour(string? lastFour)
    {
        if (string.IsNullOrWhiteSpace(lastFour)) return;
        var t = lastFour.Trim();
        if (t.Length != 4 || !t.All(char.IsDigit))
            throw new ArgumentException("LastFour must be exactly 4 digits.", nameof(lastFour));
    }

    private static string? NormalizeLastFour(string? lastFour) =>
        string.IsNullOrWhiteSpace(lastFour) ? null : lastFour.Trim();

    private static string? NormalizeOptional(string? value) =>
        string.IsNullOrWhiteSpace(value) ? null : value.Trim();
}
