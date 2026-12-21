using FamilyOS.Domain.Common;
using FamilyOS.Domain.Tasks;
using FluentAssertions;

namespace FamilyOS.Domain.Tests.Tasks;

public class RecurrenceLifecycleTests
{
    private static readonly Guid FamilyId = Guid.NewGuid();
    private static readonly Guid CreatorId = Guid.NewGuid();

    private static DateTime Utc(int year, int month, int day) => new(year, month, day, 0, 0, 0, DateTimeKind.Utc);

    [Fact]
    public void Monthly_series_on_the_31st_lands_on_month_end_without_drifting()
    {
        var def = RecurrenceDefinition.Create(FamilyId, "Pay rent", RecurrenceFrequency.Monthly,
            firstOccurrenceUtc: Utc(2027, 1, 31));

        def.DayOfMonth.Should().Be(31);
        var dues = Enumerable.Range(0, 4).Select(_ => def.GenerateInstance(CreatorId).DueDate!.Value.Date).ToList();

        dues.Should().Equal(Utc(2027, 1, 31), Utc(2027, 2, 28), Utc(2027, 3, 31), Utc(2027, 4, 30));
    }

    [Fact]
    public void Monthly_series_handles_leap_february()
    {
        var def = RecurrenceDefinition.Create(FamilyId, "Bill", RecurrenceFrequency.Monthly,
            firstOccurrenceUtc: Utc(2028, 1, 30));

        def.GenerateInstance(CreatorId);

        def.NextOccurrenceUtc.Should().Be(Utc(2028, 2, 29));
    }

    [Fact]
    public void Legacy_monthly_series_without_anchor_keep_previous_behaviour()
    {
        RecurrenceDefinition.ComputeNext(Utc(2027, 1, 31), RecurrenceFrequency.Monthly, 1)
            .Should().Be(Utc(2027, 2, 28));
    }

    [Fact]
    public void Non_monthly_series_have_no_day_of_month()
    {
        RecurrenceDefinition.Create(FamilyId, "Trash", RecurrenceFrequency.Weekly, 1, DayOfWeek.Monday)
            .DayOfMonth.Should().BeNull();
    }

    [Fact]
    public void Reschedule_moves_weekly_series_to_new_weekday_on_or_after_the_scheduled_date()
    {
        var def = RecurrenceDefinition.Create(FamilyId, "Trash", RecurrenceFrequency.Weekly, 1, DayOfWeek.Monday,
            firstOccurrenceUtc: Utc(2027, 3, 1)); // Monday

        def.Reschedule(RecurrenceFrequency.Weekly, 1, DayOfWeek.Friday, null, today: Utc(2027, 2, 20));

        def.NextOccurrenceUtc.Should().Be(Utc(2027, 3, 5));
        def.DayOfWeek.Should().Be(DayOfWeek.Friday);
    }

    [Fact]
    public void Reschedule_never_creates_a_back_dated_occurrence()
    {
        var def = RecurrenceDefinition.Create(FamilyId, "Water plants", RecurrenceFrequency.Daily,
            firstOccurrenceUtc: Utc(2027, 1, 1));

        def.Reschedule(RecurrenceFrequency.Daily, 3, null, null, today: Utc(2027, 6, 10));

        def.NextOccurrenceUtc.Should().Be(Utc(2027, 6, 10));
        def.Interval.Should().Be(3);
    }

    [Fact]
    public void Reschedule_to_monthly_anchors_day_and_clears_weekday()
    {
        var def = RecurrenceDefinition.Create(FamilyId, "Budget", RecurrenceFrequency.Weekly, 1, DayOfWeek.Monday,
            firstOccurrenceUtc: Utc(2027, 4, 5));

        def.Reschedule(RecurrenceFrequency.Monthly, 1, DayOfWeek.Monday, 15, today: Utc(2027, 4, 1));

        def.DayOfWeek.Should().BeNull();
        def.DayOfMonth.Should().Be(15);
        def.NextOccurrenceUtc.Should().Be(Utc(2027, 4, 15));
    }

    [Fact]
    public void Reschedule_to_a_month_day_already_passed_moves_to_next_month()
    {
        var def = RecurrenceDefinition.Create(FamilyId, "Budget", RecurrenceFrequency.Monthly,
            firstOccurrenceUtc: Utc(2027, 4, 20));

        def.Reschedule(RecurrenceFrequency.Monthly, 1, null, 5, today: Utc(2027, 4, 1));

        def.NextOccurrenceUtc.Should().Be(Utc(2027, 5, 5));
    }

    [Theory]
    [InlineData(0)]
    [InlineData(32)]
    public void Reschedule_rejects_invalid_day_of_month(int day)
    {
        var def = RecurrenceDefinition.Create(FamilyId, "Budget", RecurrenceFrequency.Monthly);

        var act = () => def.Reschedule(RecurrenceFrequency.Monthly, 1, null, day, DateTime.UtcNow.Date);

        act.Should().Throw<ArgumentOutOfRangeException>();
    }

    [Fact]
    public void Reschedule_rejects_none_frequency()
    {
        var def = RecurrenceDefinition.Create(FamilyId, "Budget", RecurrenceFrequency.Monthly);

        var act = () => def.Reschedule(RecurrenceFrequency.None, 1, null, null, DateTime.UtcNow.Date);

        act.Should().Throw<ArgumentException>();
    }

    [Fact]
    public void Resume_skips_occurrences_missed_while_paused()
    {
        var def = RecurrenceDefinition.Create(FamilyId, "Trash", RecurrenceFrequency.Weekly, 1, DayOfWeek.Tuesday,
            firstOccurrenceUtc: Utc(2027, 1, 5));
        def.Deactivate();

        def.Resume(today: Utc(2027, 3, 3)); // Wednesday

        def.IsActive.Should().BeTrue();
        def.NextOccurrenceUtc.Should().Be(Utc(2027, 3, 9));
    }

    [Fact]
    public void Resume_keeps_a_future_scheduled_date()
    {
        var def = RecurrenceDefinition.Create(FamilyId, "Trash", RecurrenceFrequency.Daily,
            firstOccurrenceUtc: Utc(2027, 5, 1));
        def.Deactivate();

        def.Resume(today: Utc(2027, 4, 1));

        def.NextOccurrenceUtc.Should().Be(Utc(2027, 5, 1));
    }

    [Fact]
    public void UpdateDetails_trims_and_clears_blank_optional_text()
    {
        var def = RecurrenceDefinition.Create(FamilyId, "Trash", RecurrenceFrequency.Daily, description: "old", category: "Chores");

        def.UpdateDetails("  Recycling  ", " ", "");

        def.Title.Should().Be("Recycling");
        def.Description.Should().BeNull();
        def.Category.Should().BeNull();
        var act = () => def.UpdateDetails(" ", null, null);
        act.Should().Throw<ArgumentException>();
    }
}
