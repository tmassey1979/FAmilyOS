using FamilyOS.Domain.Common;

namespace FamilyOS.Domain.Finance;

/// <summary>
/// Recurring or one-time household bill tied to a budget envelope (and optionally a physical account).
/// Paying a bill records an expense against the envelope; schedule advances by cadence.
/// </summary>
public class Bill : Entity
{
    public Guid FamilyId { get; private set; }
    public string Name { get; private set; } = string.Empty;
    public string? Payee { get; private set; }
    public string? Notes { get; private set; }

    /// <summary>Expected payment amount in minor units (cents).</summary>
    public long AmountMinor { get; private set; }

    public BillCadence Cadence { get; private set; } = BillCadence.Monthly;
    public BillStatus Status { get; private set; } = BillStatus.Active;

    /// <summary>Envelope this bill is paid from.</summary>
    public Guid EnvelopeId { get; private set; }

    /// <summary>Optional physical account the payment leaves (display / future ACH).</summary>
    public Guid? PhysicalAccountId { get; private set; }

    public DateTime StartUtc { get; private set; }
    public DateTime? NextDueUtc { get; private set; }
    public DateTime? LastPaidUtc { get; private set; }
    public DateTime? EndUtc { get; private set; }

    public bool AutoPay { get; private set; }
    public Guid CreatedByMemberId { get; private set; }

    private Bill() { }

    public static Bill Create(
        Guid familyId,
        string name,
        long amountMinor,
        BillCadence cadence,
        Guid envelopeId,
        Guid createdByMemberId,
        DateTime? startUtc = null,
        Guid? physicalAccountId = null,
        string? payee = null,
        string? notes = null,
        bool autoPay = false)
    {
        if (familyId == Guid.Empty)
            throw new ArgumentException("FamilyId is required.", nameof(familyId));
        if (string.IsNullOrWhiteSpace(name))
            throw new ArgumentException("Name is required.", nameof(name));
        if (amountMinor <= 0)
            throw new ArgumentException("Amount must be positive.", nameof(amountMinor));
        if (envelopeId == Guid.Empty)
            throw new ArgumentException("EnvelopeId is required.", nameof(envelopeId));
        if (createdByMemberId == Guid.Empty)
            throw new ArgumentException("CreatedByMemberId is required.", nameof(createdByMemberId));

        var start = startUtc ?? DateTime.UtcNow.Date;
        return new Bill
        {
            FamilyId = familyId,
            Name = name.Trim(),
            AmountMinor = amountMinor,
            Cadence = cadence,
            Status = BillStatus.Active,
            EnvelopeId = envelopeId,
            PhysicalAccountId = physicalAccountId,
            StartUtc = start,
            NextDueUtc = start,
            Payee = NormalizeOptional(payee),
            Notes = NormalizeOptional(notes),
            AutoPay = autoPay,
            CreatedByMemberId = createdByMemberId
        };
    }

    public void Rename(string name)
    {
        EnsureNotEnded();
        if (string.IsNullOrWhiteSpace(name))
            throw new ArgumentException("Name is required.", nameof(name));
        Name = name.Trim();
        MarkUpdated();
    }

    public void SetAmount(long amountMinor)
    {
        EnsureNotEnded();
        if (amountMinor <= 0)
            throw new ArgumentException("Amount must be positive.", nameof(amountMinor));
        AmountMinor = amountMinor;
        MarkUpdated();
    }

    public void SetEnvelope(Guid envelopeId)
    {
        EnsureNotEnded();
        if (envelopeId == Guid.Empty)
            throw new ArgumentException("EnvelopeId is required.", nameof(envelopeId));
        EnvelopeId = envelopeId;
        MarkUpdated();
    }

    public void SetPhysicalAccount(Guid? physicalAccountId)
    {
        EnsureNotEnded();
        PhysicalAccountId = physicalAccountId;
        MarkUpdated();
    }

    public void SetPayee(string? payee)
    {
        Payee = NormalizeOptional(payee);
        MarkUpdated();
    }

    public void SetNotes(string? notes)
    {
        Notes = NormalizeOptional(notes);
        MarkUpdated();
    }

    public void SetAutoPay(bool autoPay)
    {
        EnsureNotEnded();
        AutoPay = autoPay;
        MarkUpdated();
    }

    public void Pause()
    {
        EnsureNotEnded();
        if (Status == BillStatus.Paused) return;
        Status = BillStatus.Paused;
        MarkUpdated();
    }

    public void Resume()
    {
        EnsureNotEnded();
        if (Status == BillStatus.Active) return;
        Status = BillStatus.Active;
        if (NextDueUtc is null || NextDueUtc < DateTime.UtcNow.Date)
            NextDueUtc = DateTime.UtcNow.Date;
        MarkUpdated();
    }

    public void End()
    {
        if (Status == BillStatus.Ended) return;
        Status = BillStatus.Ended;
        EndUtc = DateTime.UtcNow;
        NextDueUtc = null;
        MarkUpdated();
    }

    public bool IsDue(DateTime asOfUtc) =>
        Status == BillStatus.Active
        && NextDueUtc.HasValue
        && NextDueUtc.Value.Date <= asOfUtc.Date;

    /// <summary>
    /// Record that the bill was paid. Advances NextDueUtc by cadence (OneTime ends).
    /// Caller is responsible for debiting the envelope (and optional account).
    /// </summary>
    public void RecordPayment(DateTime paidAtUtc, long? actualAmountMinor = null)
    {
        EnsureNotEnded();
        if (Status != BillStatus.Active && Status != BillStatus.Paused)
            throw new InvalidOperationException("Bill is not payable.");

        var amount = actualAmountMinor ?? AmountMinor;
        if (amount <= 0)
            throw new ArgumentException("Payment amount must be positive.");

        LastPaidUtc = paidAtUtc;

        if (Cadence == BillCadence.OneTime)
        {
            Status = BillStatus.Ended;
            EndUtc = paidAtUtc;
            NextDueUtc = null;
        }
        else
        {
            var from = NextDueUtc ?? paidAtUtc.Date;
            if (from < paidAtUtc.Date) from = paidAtUtc.Date;
            NextDueUtc = Advance(from, Cadence);
            if (Status == BillStatus.Paused)
                Status = BillStatus.Active;
        }

        MarkUpdated();
    }

    public decimal AmountUsd => AmountMinor / 100m;

    public static DateTime Advance(DateTime fromUtc, BillCadence cadence) => cadence switch
    {
        BillCadence.Weekly => fromUtc.AddDays(7),
        BillCadence.BiWeekly => fromUtc.AddDays(14),
        BillCadence.Monthly => fromUtc.AddMonths(1),
        BillCadence.Quarterly => fromUtc.AddMonths(3),
        BillCadence.Yearly => fromUtc.AddYears(1),
        BillCadence.OneTime => fromUtc,
        _ => fromUtc.AddMonths(1)
    };

    private void EnsureNotEnded()
    {
        if (Status == BillStatus.Ended)
            throw new InvalidOperationException("Bill has ended.");
    }

    private static string? NormalizeOptional(string? value) =>
        string.IsNullOrWhiteSpace(value) ? null : value.Trim();
}
