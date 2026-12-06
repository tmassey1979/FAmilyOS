using FamilyOS.Maui.Services;
using Xunit;

namespace FamilyOS.Maui.Tests;

public sealed class HomeDashboardPresentationTests
{
    [Fact]
    public void Family_welcome_uses_household_name()
    {
        Assert.Equal("Welcome to The Masseys.", HomeDashboardPresentation.FormatFamilyWelcome("  The Masseys  "));
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("   ")]
    public void Family_welcome_uses_fallback_when_name_is_missing(string? familyName)
    {
        Assert.Equal("Your family, all in one place.", HomeDashboardPresentation.FormatFamilyWelcome(familyName));
    }

    [Theory]
    [InlineData(0, "Your family space is ready")]
    [InlineData(1, "1 person in your family space")]
    [InlineData(2, "2 people in your family space")]
    [InlineData(12, "12 people in your family space")]
    public void People_summary_handles_empty_singular_and_plural(int count, string expected)
    {
        Assert.Equal(expected, HomeDashboardPresentation.FormatPeopleSummary(count));
    }

    [Fact]
    public void People_summary_rejects_negative_counts()
    {
        Assert.Throws<ArgumentOutOfRangeException>(() => HomeDashboardPresentation.FormatPeopleSummary(-1));
    }

    [Fact]
    public void Date_format_uses_long_day_and_month()
    {
        var date = new DateTime(2026, 12, 5);
        var result = HomeDashboardPresentation.FormatDate(date);
        Assert.Contains("Saturday", result, StringComparison.Ordinal);
        Assert.Contains("December", result, StringComparison.Ordinal);
        Assert.Contains("5", result, StringComparison.Ordinal);
    }
}
