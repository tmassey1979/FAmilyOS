using System.Globalization;
using FamilyOS.Maui.Services;
using Xunit;

namespace FamilyOS.Maui.Tests;

public sealed class RecurrenceSummaryPolicyTests
{
    private static readonly CultureInfo En = CultureInfo.GetCultureInfo("en-US");

    [Theory]
    [InlineData("Daily", 1, null, null, null, "Every day")]
    [InlineData("Daily", 3, null, null, null, "Every 3 days")]
    [InlineData("Weekly", 1, "Monday", null, null, "Every Monday")]
    [InlineData("Weekly", 1, null, null, null, "Every week")]
    [InlineData("Weekly", 2, "Friday", null, null, "Every 2 weeks on Friday")]
    [InlineData("BiWeekly", 1, "Tuesday", null, null, "Every other Tuesday")]
    [InlineData("Monthly", 1, null, 15, null, "Every month on the 15th")]
    [InlineData("Monthly", 1, null, 31, null, "Every month on the 31st (or the last day of shorter months)")]
    [InlineData("Monthly", 1, null, null, null, "Every month")]
    [InlineData("Yearly", 1, null, null, null, "Every year")]
    [InlineData("Weekly", 1, "Sunday", null, "19:30", "Every Sunday · 7:30 PM")]
    [InlineData("Daily", 1, null, null, "07:00:00", "Every day · 7:00 AM")]
    [InlineData(null, 1, null, null, null, "Recurring")]
    public void Schedules_are_described_in_plain_language(
        string? frequency, int interval, string? day, int? dayOfMonth, string? time, string expected)
    {
        Assert.Equal(expected, RecurrenceSummaryPolicy.DescribeSchedule(frequency, interval, day, dayOfMonth, time, En));
    }

    [Fact]
    public void Paused_routines_say_no_new_tasks_are_created()
    {
        Assert.Equal("Paused · no new tasks until resumed",
            RecurrenceSummaryPolicy.DescribeStatus(false, new DateTime(2027, 3, 9, 0, 0, 0, DateTimeKind.Utc), En));
    }

    [Fact]
    public void Active_routines_show_the_next_calendar_day_without_timezone_shift()
    {
        Assert.Equal("Next: Tue, Mar 9",
            RecurrenceSummaryPolicy.DescribeStatus(true, new DateTime(2027, 3, 9, 0, 0, 0, DateTimeKind.Utc), En));
        Assert.Equal("Active", RecurrenceSummaryPolicy.DescribeStatus(true, null, En));
    }

    [Theory]
    [InlineData(1, "1st")]
    [InlineData(2, "2nd")]
    [InlineData(3, "3rd")]
    [InlineData(4, "4th")]
    [InlineData(11, "11th")]
    [InlineData(12, "12th")]
    [InlineData(13, "13th")]
    [InlineData(21, "21st")]
    [InlineData(22, "22nd")]
    [InlineData(23, "23rd")]
    [InlineData(31, "31st")]
    public void Ordinals_are_correct(int day, string expected)
    {
        Assert.Equal(expected, RecurrenceSummaryPolicy.Ordinal(day));
    }

    [Fact]
    public void Schedule_choices_map_to_server_frequencies()
    {
        Assert.Equal(["Daily", "Weekly", "BiWeekly", "Monthly"], RecurrenceSummaryPolicy.ScheduleChoices.Select(x => x.Frequency));
    }
}
