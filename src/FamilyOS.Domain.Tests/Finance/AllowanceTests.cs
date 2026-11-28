using FamilyOS.Domain.Finance;

namespace FamilyOS.Domain.Tests.Finance;

public class AllowanceTests
{
    private static readonly Guid FamilyId = Guid.NewGuid();
    private static readonly Guid AdultId = Guid.NewGuid();
    private static readonly Guid ChildId = Guid.NewGuid();
    private static readonly Guid TargetEnvId = Guid.NewGuid();
    private static readonly Guid SourceEnvId = Guid.NewGuid();

    [Fact]
    public void Create_Weekly_With_Source()
    {
        var start = new DateTime(2026, 12, 1, 0, 0, 0, DateTimeKind.Utc);
        var a = Allowance.Create(
            FamilyId, "Alex weekly", ChildId, TargetEnvId,
            amountMinor: 1000, AllowanceCadence.Weekly, AdultId,
            startUtc: start, sourceEnvelopeId: SourceEnvId);

        Assert.Equal(AllowanceStatus.Active, a.Status);
        Assert.Equal(1000, a.AmountMinor);
        Assert.Equal(SourceEnvId, a.SourceEnvelopeId);
        Assert.Equal(start, a.NextPayoutUtc);
        Assert.True(a.IsDue(start));
        Assert.False(a.IsDue(start.AddDays(-1)));
    }

    [Fact]
    public void Create_Rejects_Same_Source_And_Target()
    {
        Assert.Throws<InvalidOperationException>(() =>
            Allowance.Create(FamilyId, "Bad", ChildId, TargetEnvId, 500,
                AllowanceCadence.Weekly, AdultId, sourceEnvelopeId: TargetEnvId));
    }

    [Fact]
    public void RecordPayout_Advances_Cadence()
    {
        var start = new DateTime(2026, 11, 1, 12, 0, 0, DateTimeKind.Utc);
        var a = Allowance.Create(
            FamilyId, "Monthly", ChildId, TargetEnvId, 5000,
            AllowanceCadence.Monthly, AdultId, startUtc: start);

        a.RecordPayout(start);
        Assert.Equal(start, a.LastPayoutUtc);
        Assert.Equal(start.AddMonths(1), a.NextPayoutUtc);

        var weekly = Allowance.Create(
            FamilyId, "Weekly", ChildId, TargetEnvId, 1000,
            AllowanceCadence.Weekly, AdultId, startUtc: start);
        weekly.RecordPayout(start);
        Assert.Equal(start.AddDays(7), weekly.NextPayoutUtc);

        var bi = Allowance.Create(
            FamilyId, "Bi", ChildId, TargetEnvId, 1000,
            AllowanceCadence.BiWeekly, AdultId, startUtc: start);
        bi.RecordPayout(start);
        Assert.Equal(start.AddDays(14), bi.NextPayoutUtc);
    }

    [Fact]
    public void Pause_And_Resume()
    {
        var a = Allowance.Create(
            FamilyId, "Pause me", ChildId, TargetEnvId, 1000,
            AllowanceCadence.Weekly, AdultId);

        a.Pause();
        Assert.Equal(AllowanceStatus.Paused, a.Status);
        Assert.False(a.IsDue(DateTime.UtcNow.AddDays(30)));

        a.Resume();
        Assert.Equal(AllowanceStatus.Active, a.Status);
    }

    [Fact]
    public void End_Stops_Payouts()
    {
        var a = Allowance.Create(
            FamilyId, "End me", ChildId, TargetEnvId, 1000,
            AllowanceCadence.Weekly, AdultId);
        a.End();
        Assert.Equal(AllowanceStatus.Ended, a.Status);
        Assert.Null(a.NextPayoutUtc);
        Assert.Throws<InvalidOperationException>(() => a.RecordPayout(DateTime.UtcNow));
        Assert.Throws<InvalidOperationException>(() => a.Pause());
    }

    [Fact]
    public void Parent_Can_Reassign_Source_Envelope()
    {
        var a = Allowance.Create(
            FamilyId, "Flexible", ChildId, TargetEnvId, 1000,
            AllowanceCadence.Weekly, AdultId, sourceEnvelopeId: SourceEnvId);

        var newSource = Guid.NewGuid();
        a.SetSourceEnvelope(newSource);
        Assert.Equal(newSource, a.SourceEnvelopeId);

        a.SetSourceEnvelope(null);
        Assert.Null(a.SourceEnvelopeId);
    }

    [Fact]
    public void UpdateAmount()
    {
        var a = Allowance.Create(
            FamilyId, "Raise", ChildId, TargetEnvId, 1000,
            AllowanceCadence.Weekly, AdultId);
        a.UpdateAmount(1500);
        Assert.Equal(1500, a.AmountMinor);
        Assert.Throws<ArgumentException>(() => a.UpdateAmount(0));
    }
}
