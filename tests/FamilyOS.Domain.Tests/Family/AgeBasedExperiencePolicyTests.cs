using FamilyOS.Domain.Common;
using FamilyOS.Domain.Family;
using FluentAssertions;

namespace FamilyOS.Domain.Tests.Family;

public class AgeBasedExperiencePolicyTests
{
    [Theory]
    [InlineData("2014-06-15", "2026-06-14", FamilyRole.Child)]
    [InlineData("2014-06-15", "2026-06-15", FamilyRole.Teen)]
    [InlineData("2008-06-15", "2026-06-14", FamilyRole.Teen)]
    [InlineData("2008-06-15", "2026-06-15", FamilyRole.Adult)]
    public void GetSuggestedRole_transitions_on_local_birthday(
        string birthDate, string localDate, FamilyRole expected)
    {
        AgeBasedExperiencePolicy.GetSuggestedRole(
            DateOnly.Parse(birthDate), DateOnly.Parse(localDate)).Should().Be(expected);
    }

    [Theory]
    [InlineData("2022-12-08", "2026-12-08", "Toddler")]
    [InlineData("2020-12-09", "2026-12-08", "Child")]
    [InlineData("2014-06-15", "2026-06-15", "Teen")]
    [InlineData("2008-06-15", "2026-06-15", "Adult")]
    public void GetExperienceBand_uses_household_local_age_without_exposing_birth_date(
        string birthDate, string localDate, string expected)
    {
        AgeBasedExperiencePolicy.GetExperienceBand(
            DateOnly.Parse(birthDate), DateOnly.Parse(localDate)).Should().Be(expected);
    }

    [Fact]
    public void GetExperienceBand_returns_null_when_birth_date_is_unknown()
    {
        AgeBasedExperiencePolicy.GetExperienceBand(null, new DateOnly(2026, 12, 8)).Should().BeNull();
    }

    [Fact]
    public void GetSuggestedRole_returns_null_when_birth_date_is_unknown()
    {
        AgeBasedExperiencePolicy.GetSuggestedRole(null, new DateOnly(2026, 12, 8))
            .Should().BeNull();
    }

    [Theory]
    [InlineData("2008-02-29", "2026-02-27", 17)]
    [InlineData("2008-02-29", "2026-02-28", 18)]
    [InlineData("2008-02-29", "2026-03-01", 18)]
    public void CalculateAge_handles_leap_day_birthdays(
        string birthDate, string localDate, int expectedAge)
    {
        AgeBasedExperiencePolicy.CalculateAge(
            DateOnly.Parse(birthDate), DateOnly.Parse(localDate)).Should().Be(expectedAge);
    }

    [Theory]
    [InlineData("2008-02-29", "2026-02-27", false)]
    [InlineData("2008-02-29", "2026-02-28", true)]
    [InlineData("2008-02-29", "2024-02-29", true)]
    [InlineData("2014-06-15", "2026-06-15", true)]
    [InlineData("2014-06-15", "2026-06-14", false)]
    public void BirthdayDatePolicy_uses_household_calendar_date(
        string birthDate, string localDate, bool expected)
    {
        BirthdayDatePolicy.IsBirthday(DateOnly.Parse(birthDate), DateOnly.Parse(localDate))
            .Should().Be(expected);
    }

    [Fact]
    public void CalculateAge_rejects_future_birth_date()
    {
        var act = () => AgeBasedExperiencePolicy.CalculateAge(
            new DateOnly(2027, 1, 1), new DateOnly(2026, 12, 8));

        act.Should().Throw<ArgumentOutOfRangeException>();
    }
}
