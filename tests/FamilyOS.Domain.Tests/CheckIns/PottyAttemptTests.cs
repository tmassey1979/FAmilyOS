using FamilyOS.Domain.CheckIns;

namespace FamilyOS.Domain.Tests.CheckIns;

public sealed class PottyAttemptTests
{
    [Theory]
    [InlineData(PottyAttemptKind.Tried)]
    [InlineData(PottyAttemptKind.UsedPotty)]
    public void Records_only_positive_learning_events(PottyAttemptKind kind)
    {
        var now = DateTime.SpecifyKind(new DateTime(2026, 12, 8, 18, 30, 0), DateTimeKind.Utc);

        var attempt = PottyAttempt.Create(Guid.NewGuid(), Guid.NewGuid(), kind, now);

        Assert.Equal(kind, attempt.Kind);
        Assert.Equal(now, attempt.RecordedAtUtc);
    }

    [Fact]
    public void Requires_family_and_member_ids()
    {
        Assert.Throws<ArgumentException>(() => PottyAttempt.Create(
            Guid.Empty, Guid.NewGuid(), PottyAttemptKind.Tried, DateTime.UtcNow));
        Assert.Throws<ArgumentException>(() => PottyAttempt.Create(
            Guid.NewGuid(), Guid.Empty, PottyAttemptKind.Tried, DateTime.UtcNow));
    }

    [Fact]
    public void Rejects_undefined_attempt_kinds()
    {
        Assert.Throws<ArgumentOutOfRangeException>(() => PottyAttempt.Create(
            Guid.NewGuid(), Guid.NewGuid(), (PottyAttemptKind)99, DateTime.UtcNow));
    }
}
