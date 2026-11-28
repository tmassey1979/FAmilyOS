using FamilyOS.Domain.Common;

namespace FamilyOS.Domain.Finance;

/// <summary>
/// Recurring (or one-shot) allowance paid into a target BudgetEnvelope.
/// Parent/adult configures amount, cadence, source envelope (optional), and target envelope.
/// </summary>
public class Allowance : Entity
{
    public Guid FamilyId { get; private set; }
    public string Name { get; private set; } = string.Empty;

    /// <summary>Member who receives the allowance (informational / permission scoping).</summary>
    public Guid BeneficiaryMemberId { get; private set; }

    /// <summary>Envelope that receives the payout.</summary>
    public Guid TargetEnvelopeId { get; private set; }

    /// <summary>
    /// Optional source envelope the parent assigns funds from.
    /// When set, payouts debit this envelope (transfer-out) before crediting the target.
    /// When null, payout is treated as external fund (no source debit).
    /// </summary>
    public Guid? SourceEnvelopeId { get; private set; }

    /// <summary>Amount per payout in minor units (cents).</summary>
    public long AmountMinor { get; private set; }

    public AllowanceCadence Cadence { get; private set; }
    public AllowanceStatus Status { get; private set; } = AllowanceStatus.Active;

    public DateTime StartUtc { get; private set; }
    public DateTime? NextPayoutUtc { get; private set; }
    public DateTime? LastPayoutUtc { get; private set; }
    public DateTime? EndUtc { get; private set; }

    public Guid CreatedByMemberId { get; private set; }
    public string? Notes { get; private set; }

    /// <summary>When true, an adult must approve before each payout is applied.</summary>
    public bool RequiresApproval { get; private set; }

    private Allowance() { }

    public static Allowance Create(
        Guid familyId,
        string name,
        Guid beneficiaryMemberId,
        Guid targetEnvelopeId,
        long amountMinor,
        AllowanceCadence cadence,
        Guid createdByMemberId,
        DateTime? startUtc = null,
        Guid? sourceEnvelopeId = null,
        bool requiresApproval = false,
        string? notes = null)
    {
        if (familyId == Guid.Empty)
            throw new ArgumentException("FamilyId is required.", nameof(familyId));
        if (string.IsNullOrWhiteSpace(name))
            throw new ArgumentException("Name is required.", nameof(name));
        if (beneficiaryMemberId == Guid.Empty)
            throw new ArgumentException("BeneficiaryMemberId is required.", nameof(beneficiaryMemberId));
        if (targetEnvelopeId == Guid.Empty)
            throw new ArgumentException("TargetEnvelopeId is required.", nameof(targetEnvelopeId));
        if (amountMinor <= 0)
            throw new ArgumentException("Amount must be positive.", nameof(amountMinor));
        if (sourceEnvelopeId.HasValue && sourceEnvelopeId.Value == targetEnvelopeId)
            throw new InvalidOperationException("Source and target envelopes must differ.");

        var start = startUtc ?? DateTime.UtcNow;
        var allowance = new Allowance
        {
            FamilyId = familyId,
            Name = name.Trim(),
            BeneficiaryMemberId = beneficiaryMemberId,
            TargetEnvelopeId = targetEnvelopeId,
            SourceEnvelopeId = sourceEnvelopeId,
            AmountMinor = amountMinor,
            Cadence = cadence,
            Status = AllowanceStatus.Active,
            StartUtc = start,
            NextPayoutUtc = start,
            CreatedByMemberId = createdByMemberId,
            RequiresApproval = requiresApproval,
            Notes = string.IsNullOrWhiteSpace(notes) ? null : notes.Trim()
        };
        return allowance;
    }

    public void UpdateAmount(long amountMinor)
    {
        EnsureNotEnded();
        if (amountMinor <= 0)
            throw new ArgumentException("Amount must be positive.", nameof(amountMinor));
        AmountMinor = amountMinor;
        MarkUpdated();
    }

    public void SetSourceEnvelope(Guid? sourceEnvelopeId)
    {
        EnsureNotEnded();
        if (sourceEnvelopeId.HasValue && sourceEnvelopeId.Value == TargetEnvelopeId)
            throw new InvalidOperationException("Source and target envelopes must differ.");
        SourceEnvelopeId = sourceEnvelopeId;
        MarkUpdated();
    }

    public void SetTargetEnvelope(Guid targetEnvelopeId)
    {
        EnsureNotEnded();
        if (targetEnvelopeId == Guid.Empty)
            throw new ArgumentException("TargetEnvelopeId is required.", nameof(targetEnvelopeId));
        if (SourceEnvelopeId.HasValue && SourceEnvelopeId.Value == targetEnvelopeId)
            throw new InvalidOperationException("Source and target envelopes must differ.");
        TargetEnvelopeId = targetEnvelopeId;
        MarkUpdated();
    }

    public void Pause()
    {
        EnsureNotEnded();
        if (Status == AllowanceStatus.Paused)
            return;
        Status = AllowanceStatus.Paused;
        MarkUpdated();
    }

    public void Resume()
    {
        EnsureNotEnded();
        if (Status == AllowanceStatus.Active)
            return;
        Status = AllowanceStatus.Active;
        if (NextPayoutUtc is null || NextPayoutUtc < DateTime.UtcNow)
            NextPayoutUtc = DateTime.UtcNow;
        MarkUpdated();
    }

    public void End(DateTime? endUtc = null)
    {
        if (Status == AllowanceStatus.Ended)
            return;
        Status = AllowanceStatus.Ended;
        EndUtc = endUtc ?? DateTime.UtcNow;
        NextPayoutUtc = null;
        MarkUpdated();
    }

    /// <summary>
    /// Mark a payout as applied and advance NextPayoutUtc according to cadence.
    /// Does not move money; caller applies ledger entries on the envelopes.
    /// </summary>
    public void RecordPayout(DateTime payoutUtc)
    {
        if (Status != AllowanceStatus.Active)
            throw new InvalidOperationException($"Cannot payout allowance in status {Status}.");
        if (EndUtc.HasValue && payoutUtc > EndUtc.Value)
            throw new InvalidOperationException("Allowance has ended.");

        LastPayoutUtc = payoutUtc;
        NextPayoutUtc = Advance(payoutUtc, Cadence);
        MarkUpdated();
    }

    public bool IsDue(DateTime asOfUtc) =>
        Status == AllowanceStatus.Active
        && NextPayoutUtc.HasValue
        && NextPayoutUtc.Value <= asOfUtc
        && (EndUtc is null || asOfUtc <= EndUtc.Value);

    public static DateTime Advance(DateTime fromUtc, AllowanceCadence cadence) =>
        cadence switch
        {
            AllowanceCadence.Weekly => fromUtc.AddDays(7),
            AllowanceCadence.BiWeekly => fromUtc.AddDays(14),
            AllowanceCadence.Monthly => fromUtc.AddMonths(1),
            _ => throw new ArgumentOutOfRangeException(nameof(cadence))
        };

    private void EnsureNotEnded()
    {
        if (Status == AllowanceStatus.Ended)
            throw new InvalidOperationException("Allowance has ended.");
    }
}
