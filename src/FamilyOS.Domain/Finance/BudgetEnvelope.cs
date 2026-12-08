using FamilyOS.Domain.Common;

namespace FamilyOS.Domain.Finance;

/// <summary>
/// Virtual budgeting envelope. Not a bank account or stored-value instrument.
/// Balance is tracked in minor units (cents) to avoid floating-point error.
/// Each envelope is backed by household cash or a PhysicalAccount.
/// Overdraft policy: spending that would make balance negative is rejected;
/// caller must transfer funds in first (warning + require transfer).
/// </summary>
public class BudgetEnvelope : Entity
{
    public const string DefaultCurrencyCode = "USD";

    public Guid FamilyId { get; private set; }
    public string Name { get; private set; } = string.Empty;
    public string? Category { get; private set; }
    public string? Notes { get; private set; }

    /// <summary>Balance in minor units (cents for USD).</summary>
    public long BalanceMinor { get; private set; }

    public FinanceCurrency Currency { get; private set; } = FinanceCurrency.Usd;
    public EnvelopeStatus Status { get; private set; } = EnvelopeStatus.Active;

    /// <summary>Cash wallet or a tracked physical bank/cash account.</summary>
    public EnvelopeBackingKind BackingKind { get; private set; } = EnvelopeBackingKind.Cash;

    /// <summary>Required when BackingKind is PhysicalAccount.</summary>
    public Guid? PhysicalAccountId { get; private set; }

    /// <summary>Optional member this envelope is primarily associated with (e.g. child allowance pot).</summary>
    public Guid? OwnerMemberId { get; private set; }

    /// <summary>Created by (adult/owner).</summary>
    public Guid CreatedByMemberId { get; private set; }

    private readonly List<EnvelopeLedgerEntry> _ledger = new();
    public IReadOnlyCollection<EnvelopeLedgerEntry> Ledger => _ledger.AsReadOnly();

    private BudgetEnvelope() { }

    public static BudgetEnvelope Create(
        Guid familyId,
        string name,
        Guid createdByMemberId,
        string? category = null,
        string? notes = null,
        Guid? ownerMemberId = null,
        long initialFundMinor = 0,
        Guid? fundedByMemberId = null,
        EnvelopeBackingKind backingKind = EnvelopeBackingKind.Cash,
        Guid? physicalAccountId = null,
        FinanceCurrency currency = FinanceCurrency.Usd)
    {
        if (familyId == Guid.Empty)
            throw new ArgumentException("FamilyId is required.", nameof(familyId));
        if (string.IsNullOrWhiteSpace(name))
            throw new ArgumentException("Name is required.", nameof(name));
        if (createdByMemberId == Guid.Empty)
            throw new ArgumentException("CreatedByMemberId is required.", nameof(createdByMemberId));
        if (initialFundMinor < 0)
            throw new ArgumentException("Initial fund cannot be negative.", nameof(initialFundMinor));

        ValidateBacking(backingKind, physicalAccountId);
        if (currency == FinanceCurrency.Stars && backingKind != EnvelopeBackingKind.Cash)
            throw new ArgumentException("Star envelopes cannot be backed by a physical bank account.", nameof(backingKind));

        var envelope = new BudgetEnvelope
        {
            FamilyId = familyId,
            Name = name.Trim(),
            Category = NormalizeOptional(category),
            Notes = NormalizeOptional(notes),
            OwnerMemberId = ownerMemberId,
            CreatedByMemberId = createdByMemberId,
            Currency = currency,
            Status = EnvelopeStatus.Active,
            BalanceMinor = 0,
            BackingKind = backingKind,
            PhysicalAccountId = backingKind == EnvelopeBackingKind.PhysicalAccount
                ? physicalAccountId
                : null
        };

        if (initialFundMinor > 0)
        {
            var actor = fundedByMemberId ?? createdByMemberId;
            envelope.ApplyFund(initialFundMinor, actor, "Initial funding");
        }

        return envelope;
    }

    public void SetBacking(EnvelopeBackingKind backingKind, Guid? physicalAccountId)
    {
        EnsureActive();
        ValidateBacking(backingKind, physicalAccountId);
        BackingKind = backingKind;
        PhysicalAccountId = backingKind == EnvelopeBackingKind.PhysicalAccount
            ? physicalAccountId
            : null;
        MarkUpdated();
    }

    public void Rename(string name)
    {
        EnsureActive();
        if (string.IsNullOrWhiteSpace(name))
            throw new ArgumentException("Name is required.", nameof(name));
        Name = name.Trim();
        MarkUpdated();
    }

    public void SetCategory(string? category)
    {
        EnsureActive();
        Category = NormalizeOptional(category);
        MarkUpdated();
    }

    public void SetNotes(string? notes)
    {
        Notes = NormalizeOptional(notes);
        MarkUpdated();
    }

    public void SetCurrency(FinanceCurrency currency)
    {
        EnsureActive();
        if (currency == FinanceCurrency.Stars && BackingKind != EnvelopeBackingKind.Cash)
        {
            BackingKind = EnvelopeBackingKind.Cash;
            PhysicalAccountId = null;
        }
        Currency = currency;
        MarkUpdated();
    }

    public void AssignOwner(Guid? memberId)
    {
        EnsureActive();
        OwnerMemberId = memberId;
        MarkUpdated();
    }

    public void Archive()
    {
        if (Status == EnvelopeStatus.Archived)
            return;
        if (BalanceMinor != 0)
            throw new InvalidOperationException(
                "Cannot archive an envelope with a non-zero balance. Transfer funds out first.");
        Status = EnvelopeStatus.Archived;
        MarkUpdated();
    }

    public void Reactivate()
    {
        if (Status == EnvelopeStatus.Active)
            return;
        Status = EnvelopeStatus.Active;
        MarkUpdated();
    }

    public EnvelopeLedgerEntry Fund(long amountMinor, Guid actorMemberId, string? memo = null)
    {
        EnsureActive();
        if (amountMinor <= 0)
            throw new ArgumentException("Fund amount must be positive.", nameof(amountMinor));
        return ApplyFund(amountMinor, actorMemberId, memo);
    }

    public EnvelopeLedgerEntry RecordExpense(
        long amountMinor,
        Guid actorMemberId,
        string? memo = null,
        string? externalRef = null)
    {
        EnsureActive();
        if (amountMinor <= 0)
            throw new ArgumentException("Expense amount must be positive.", nameof(amountMinor));
        if (BalanceMinor < amountMinor)
            throw new InvalidOperationException(
                $"Insufficient funds in envelope '{Name}'. Balance is {FormatUsd(BalanceMinor)}; " +
                $"expense is {FormatUsd(amountMinor)}. Transfer funds in before spending.");

        BalanceMinor -= amountMinor;
        var entry = EnvelopeLedgerEntry.Create(
            Id, FamilyId, LedgerEntryKind.Expense, -amountMinor, BalanceMinor,
            actorMemberId, memo, externalRef);
        _ledger.Add(entry);
        MarkUpdated();
        return entry;
    }

    public EnvelopeLedgerEntry RecordBillPayment(
        long amountMinor,
        Guid actorMemberId,
        Guid billId,
        string? memo = null)
    {
        EnsureActive();
        if (amountMinor <= 0)
            throw new ArgumentException("Payment amount must be positive.", nameof(amountMinor));
        if (BalanceMinor < amountMinor)
            throw new InvalidOperationException(
                $"Insufficient funds in envelope '{Name}' to pay bill. Balance is {FormatUsd(BalanceMinor)}; " +
                $"payment is {FormatUsd(amountMinor)}. Fund the envelope first.");

        BalanceMinor -= amountMinor;
        var entry = EnvelopeLedgerEntry.Create(
            Id, FamilyId, LedgerEntryKind.BillPayment, -amountMinor, BalanceMinor,
            actorMemberId, memo ?? $"Bill payment", externalRef: billId.ToString("N"));
        _ledger.Add(entry);
        MarkUpdated();
        return entry;
    }

    public EnvelopeLedgerEntry TransferOut(
        long amountMinor,
        Guid targetEnvelopeId,
        Guid actorMemberId,
        Guid correlationId,
        string? memo = null)
    {
        EnsureActive();
        if (amountMinor <= 0)
            throw new ArgumentException("Transfer amount must be positive.", nameof(amountMinor));
        if (targetEnvelopeId == Id)
            throw new InvalidOperationException("Cannot transfer to the same envelope.");
        if (BalanceMinor < amountMinor)
            throw new InvalidOperationException(
                $"Insufficient funds in envelope '{Name}' to transfer {FormatUsd(amountMinor)}. " +
                $"Balance is {FormatUsd(BalanceMinor)}.");

        BalanceMinor -= amountMinor;
        var entry = EnvelopeLedgerEntry.Create(
            Id, FamilyId, LedgerEntryKind.TransferOut, -amountMinor, BalanceMinor,
            actorMemberId, memo, relatedEnvelopeId: targetEnvelopeId, correlationId: correlationId);
        _ledger.Add(entry);
        MarkUpdated();
        return entry;
    }

    public EnvelopeLedgerEntry TransferIn(
        long amountMinor,
        Guid sourceEnvelopeId,
        Guid actorMemberId,
        Guid correlationId,
        string? memo = null)
    {
        EnsureActive();
        if (amountMinor <= 0)
            throw new ArgumentException("Transfer amount must be positive.", nameof(amountMinor));

        BalanceMinor += amountMinor;
        var entry = EnvelopeLedgerEntry.Create(
            Id, FamilyId, LedgerEntryKind.TransferIn, amountMinor, BalanceMinor,
            actorMemberId, memo, relatedEnvelopeId: sourceEnvelopeId, correlationId: correlationId);
        _ledger.Add(entry);
        MarkUpdated();
        return entry;
    }

    public EnvelopeLedgerEntry Adjust(long deltaMinor, Guid actorMemberId, string reason)
    {
        EnsureActive();
        if (deltaMinor == 0)
            throw new ArgumentException("Adjustment delta cannot be zero.", nameof(deltaMinor));
        if (string.IsNullOrWhiteSpace(reason))
            throw new ArgumentException("Reason is required for adjustments.", nameof(reason));
        if (BalanceMinor + deltaMinor < 0)
            throw new InvalidOperationException(
                "Adjustment would result in a negative balance. Transfer funds in first.");

        BalanceMinor += deltaMinor;
        var entry = EnvelopeLedgerEntry.Create(
            Id, FamilyId, LedgerEntryKind.Adjustment, deltaMinor, BalanceMinor,
            actorMemberId, reason.Trim());
        _ledger.Add(entry);
        MarkUpdated();
        return entry;
    }

    public EnvelopeLedgerEntry ReceiveAllowancePayout(
        long amountMinor,
        Guid actorMemberId,
        Guid allowanceId,
        string? memo = null)
    {
        EnsureActive();
        if (amountMinor <= 0)
            throw new ArgumentException("Allowance amount must be positive.", nameof(amountMinor));

        BalanceMinor += amountMinor;
        var entry = EnvelopeLedgerEntry.Create(
            Id, FamilyId, LedgerEntryKind.AllowancePayout, amountMinor, BalanceMinor,
            actorMemberId, memo, relatedAllowanceId: allowanceId);
        _ledger.Add(entry);
        MarkUpdated();
        return entry;
    }

    public EnvelopeLedgerEntry ReceiveTaskReward(long stars, Guid actorMemberId, Guid taskId)
    {
        EnsureActive();
        if (Currency != FinanceCurrency.Stars)
            throw new InvalidOperationException("Task rewards can only be credited to a Star wallet.");
        if (stars <= 0)
            throw new ArgumentOutOfRangeException(nameof(stars), "Task reward must be positive.");
        BalanceMinor += stars;
        var entry = EnvelopeLedgerEntry.Create(
            Id, FamilyId, LedgerEntryKind.TaskReward, stars, BalanceMinor,
            actorMemberId, "Approved chore reward", externalRef: $"task-reward:{taskId:N}");
        _ledger.Add(entry);
        MarkUpdated();
        return entry;
    }

    public decimal BalanceUsd => BalanceMinor / 100m;

    public static string FormatUsd(long minor) =>
        (minor / 100m).ToString("C", System.Globalization.CultureInfo.GetCultureInfo("en-US"));

    private EnvelopeLedgerEntry ApplyFund(long amountMinor, Guid actorMemberId, string? memo)
    {
        BalanceMinor += amountMinor;
        var entry = EnvelopeLedgerEntry.Create(
            Id, FamilyId, LedgerEntryKind.Fund, amountMinor, BalanceMinor,
            actorMemberId, memo);
        _ledger.Add(entry);
        MarkUpdated();
        return entry;
    }

    private void EnsureActive()
    {
        if (Status == EnvelopeStatus.Archived)
            throw new InvalidOperationException("Envelope is archived.");
    }

    private static void ValidateBacking(EnvelopeBackingKind kind, Guid? physicalAccountId)
    {
        if (kind == EnvelopeBackingKind.PhysicalAccount)
        {
            if (physicalAccountId is null || physicalAccountId == Guid.Empty)
                throw new ArgumentException(
                    "PhysicalAccountId is required when backing is PhysicalAccount.",
                    nameof(physicalAccountId));
        }
        else if (physicalAccountId.HasValue && physicalAccountId != Guid.Empty)
        {
            throw new ArgumentException(
                "PhysicalAccountId must be empty when backing is Cash.",
                nameof(physicalAccountId));
        }
    }

    private static string? NormalizeOptional(string? value) =>
        string.IsNullOrWhiteSpace(value) ? null : value.Trim();
}
