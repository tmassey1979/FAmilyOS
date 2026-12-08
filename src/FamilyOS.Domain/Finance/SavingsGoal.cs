using FamilyOS.Domain.Common;
using FamilyOS.Domain.Finance;

namespace FamilyOS.Domain.Finance;

/// <summary>
/// A member's persisted savings target. Progress is read from its linked wallet,
/// so the goal never maintains a second, potentially divergent balance.
/// </summary>
public sealed class SavingsGoal : Entity
{
    public Guid FamilyId { get; private set; }
    public Guid OwnerMemberId { get; private set; }
    public Guid EnvelopeId { get; private set; }
    public Guid CreatedByMemberId { get; private set; }
    public string Name { get; private set; } = string.Empty;
    public long TargetAmountMinor { get; private set; }
    public FinanceCurrency Currency { get; private set; }
    public bool IsArchived { get; private set; }

    private SavingsGoal() { }

    public static SavingsGoal Create(
        Guid familyId, Guid ownerMemberId, Guid envelopeId, Guid createdByMemberId,
        string name, long targetAmountMinor, FinanceCurrency currency)
    {
        if (familyId == Guid.Empty || ownerMemberId == Guid.Empty ||
            envelopeId == Guid.Empty || createdByMemberId == Guid.Empty)
            throw new ArgumentException("Family, owner, envelope and creator are required.");
        if (string.IsNullOrWhiteSpace(name))
            throw new ArgumentException("A goal name is required.", nameof(name));
        if (targetAmountMinor <= 0)
            throw new ArgumentOutOfRangeException(nameof(targetAmountMinor), "Target must be positive.");

        return new SavingsGoal
        {
            FamilyId = familyId,
            OwnerMemberId = ownerMemberId,
            EnvelopeId = envelopeId,
            CreatedByMemberId = createdByMemberId,
            Name = name.Trim(),
            TargetAmountMinor = targetAmountMinor,
            Currency = currency
        };
    }

    public void Update(string name, long targetAmountMinor)
    {
        EnsureActive();
        if (string.IsNullOrWhiteSpace(name))
            throw new ArgumentException("A goal name is required.", nameof(name));
        if (targetAmountMinor <= 0)
            throw new ArgumentOutOfRangeException(nameof(targetAmountMinor), "Target must be positive.");
        Name = name.Trim();
        TargetAmountMinor = targetAmountMinor;
        MarkUpdated();
    }

    public void Archive()
    {
        if (IsArchived) return;
        IsArchived = true;
        MarkUpdated();
    }

    public bool IsAchieved(long walletBalanceMinor) =>
        !IsArchived && walletBalanceMinor >= TargetAmountMinor;

    public decimal ProgressPercent(long walletBalanceMinor) =>
        Math.Clamp(walletBalanceMinor / (decimal)TargetAmountMinor * 100m, 0m, 100m);

    private void EnsureActive()
    {
        if (IsArchived) throw new InvalidOperationException("Savings goal is archived.");
    }
}
