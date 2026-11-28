using FamilyOS.Domain.Common;

namespace FamilyOS.Domain.Finance;

/// <summary>
/// Immutable ledger line for a BudgetEnvelope.
/// AmountMinor is signed: positive = credit, negative = debit.
/// BalanceAfterMinor is the envelope balance after this entry.
/// </summary>
public class EnvelopeLedgerEntry : Entity
{
    public Guid EnvelopeId { get; private set; }
    public Guid FamilyId { get; private set; }
    public LedgerEntryKind Kind { get; private set; }

    /// <summary>Signed amount in minor units (cents).</summary>
    public long AmountMinor { get; private set; }

    /// <summary>Envelope balance after applying this entry.</summary>
    public long BalanceAfterMinor { get; private set; }

    public Guid ActorMemberId { get; private set; }
    public string? Memo { get; private set; }
    public string? ExternalRef { get; private set; }

    /// <summary>For TransferIn/Out: the other envelope.</summary>
    public Guid? RelatedEnvelopeId { get; private set; }

    /// <summary>Links the two sides of a transfer.</summary>
    public Guid? CorrelationId { get; private set; }

    /// <summary>When Kind is AllowancePayout.</summary>
    public Guid? RelatedAllowanceId { get; private set; }

    public DateTime OccurredAtUtc { get; private set; }

    private EnvelopeLedgerEntry() { }

    internal static EnvelopeLedgerEntry Create(
        Guid envelopeId,
        Guid familyId,
        LedgerEntryKind kind,
        long amountMinor,
        long balanceAfterMinor,
        Guid actorMemberId,
        string? memo = null,
        string? externalRef = null,
        Guid? relatedEnvelopeId = null,
        Guid? correlationId = null,
        Guid? relatedAllowanceId = null)
    {
        return new EnvelopeLedgerEntry
        {
            EnvelopeId = envelopeId,
            FamilyId = familyId,
            Kind = kind,
            AmountMinor = amountMinor,
            BalanceAfterMinor = balanceAfterMinor,
            ActorMemberId = actorMemberId,
            Memo = string.IsNullOrWhiteSpace(memo) ? null : memo.Trim(),
            ExternalRef = string.IsNullOrWhiteSpace(externalRef) ? null : externalRef.Trim(),
            RelatedEnvelopeId = relatedEnvelopeId,
            CorrelationId = correlationId,
            RelatedAllowanceId = relatedAllowanceId,
            OccurredAtUtc = DateTime.UtcNow
        };
    }
}
