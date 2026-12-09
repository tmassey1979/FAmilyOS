using FamilyOS.Domain.Common;

namespace FamilyOS.Domain.CheckIns;

/// <summary>
/// A positive potty-learning event. There is intentionally no failure,
/// accident, streak, penalty, or reward-removal state.
/// </summary>
public sealed class PottyAttempt : Entity
{
    public Guid FamilyId { get; private set; }
    public Guid MemberId { get; private set; }
    public DateTime RecordedAtUtc { get; private set; }
    public PottyAttemptKind Kind { get; private set; }

    private PottyAttempt() { }

    public static PottyAttempt Create(
        Guid familyId,
        Guid memberId,
        PottyAttemptKind kind,
        DateTime recordedAtUtc)
    {
        if (familyId == Guid.Empty || memberId == Guid.Empty)
            throw new ArgumentException("Family and member IDs are required.");
        if (!Enum.IsDefined(kind))
            throw new ArgumentOutOfRangeException(nameof(kind));

        return new PottyAttempt
        {
            FamilyId = familyId,
            MemberId = memberId,
            Kind = kind,
            RecordedAtUtc = DateTime.SpecifyKind(recordedAtUtc, DateTimeKind.Utc)
        };
    }
}

public enum PottyAttemptKind
{
    Tried = 0,
    UsedPotty = 1
}
