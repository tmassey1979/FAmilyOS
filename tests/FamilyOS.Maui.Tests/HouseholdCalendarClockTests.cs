using FamilyOS.Maui.Services;
using Xunit;

namespace FamilyOS.Maui.Tests;

public sealed class HouseholdCalendarClockTests
{
    private const string Chicago = "America/Chicago";
    private static readonly TimeZoneInfo Tokyo = TimeZoneInfo.FindSystemTimeZoneById("Asia/Tokyo");

    private static DateTime Utc(int y, int mo, int d, int h = 0, int mi = 0) => new(y, mo, d, h, mi, 0, DateTimeKind.Utc);

    private static HouseholdCalendarClock ClockAt(DateTime utcNow, string? zone = Chicago, TimeZoneInfo? device = null)
        => new(zone, device ?? TimeZoneInfo.Utc, () => utcNow);

    private static CalendarEventDto Event(string title, DateTime startUtc, DateTime? endUtc, bool allDay = false)
        => new(Guid.NewGuid(), title, null, startUtc, endUtc, allDay, null, null, null);

    [Fact]
    public void Today_follows_household_zone_not_the_device()
    {
        // 03:30 UTC on Jan 10 is still Jan 9 in Chicago but Jan 10 in Tokyo.
        var clock = ClockAt(Utc(2026, 1, 10, 3, 30), device: Tokyo);
        Assert.Equal(new DateOnly(2026, 1, 9), clock.Today);
        Assert.True(clock.UsesHouseholdTimeZone);
        Assert.True(clock.DiffersFromDevice);
    }

    [Fact]
    public void Unknown_household_zone_falls_back_to_device_zone()
    {
        var clock = ClockAt(Utc(2026, 1, 10, 3, 30), zone: "Not/AZone", device: Tokyo);
        Assert.False(clock.UsesHouseholdTimeZone);
        Assert.False(clock.DiffersFromDevice);
        Assert.Equal(new DateOnly(2026, 1, 10), clock.Today);
    }

    [Fact]
    public void Range_bounds_are_household_midnights_including_dst_days()
    {
        var clock = ClockAt(Utc(2026, 3, 1));
        var (from, to) = clock.RangeUtc(new DateOnly(2026, 3, 1), 14);
        Assert.Equal(Utc(2026, 3, 1, 6), from);   // CST midnight
        Assert.Equal(Utc(2026, 3, 15, 5), to);    // CDT midnight after spring forward
        Assert.Equal(DateTimeKind.Utc, from.Kind);
    }

    [Fact]
    public void All_day_on_spring_forward_day_is_23_hours_and_fall_back_day_is_25_hours()
    {
        var clock = ClockAt(Utc(2026, 3, 1));
        var (springStart, springEnd) = clock.AllDayUtc(new DateOnly(2026, 3, 8));
        Assert.Equal(TimeSpan.FromHours(23), springEnd - springStart);
        var (fallStart, fallEnd) = clock.AllDayUtc(new DateOnly(2026, 11, 1));
        Assert.Equal(Utc(2026, 11, 1, 5), fallStart);
        Assert.Equal(TimeSpan.FromHours(25), fallEnd - fallStart);
    }

    [Fact]
    public void Wall_clock_time_inside_spring_forward_gap_moves_forward()
    {
        var clock = ClockAt(Utc(2026, 3, 1));
        // 2:30 AM does not exist on Mar 8 in Chicago; it becomes 3:30 AM CDT (08:30 UTC).
        var utc = clock.ToUtc(new DateTime(2026, 3, 8, 2, 30, 0));
        Assert.Equal(Utc(2026, 3, 8, 8, 30), utc);
        Assert.Equal(new DateTime(2026, 3, 8, 3, 30, 0), clock.ToHouseholdLocal(utc));
    }

    [Fact]
    public void Ambiguous_fall_back_time_uses_first_occurrence()
    {
        var clock = ClockAt(Utc(2026, 10, 1));
        // 1:30 AM happens twice on Nov 1; the first is CDT (06:30 UTC).
        Assert.Equal(Utc(2026, 11, 1, 6, 30), clock.ToUtc(new DateTime(2026, 11, 1, 1, 30, 0)));
    }

    [Fact]
    public void Evening_event_groups_under_household_day_even_when_utc_date_is_next_day()
    {
        var clock = ClockAt(Utc(2026, 6, 1), device: Tokyo);
        var dinner = Event("Dinner", Utc(2026, 6, 3, 0, 30), Utc(2026, 6, 3, 2)); // Jun 2, 7:30 PM CDT
        var groups = clock.GroupByDay(new[] { dinner }, new DateOnly(2026, 6, 1), 14);
        var (day, events) = Assert.Single(groups);
        Assert.Equal(new DateOnly(2026, 6, 2), day);
        Assert.Same(dinner, Assert.Single(events));
        Assert.Equal("7:30 PM – 9:00 PM", clock.FormatWhen(dinner));
    }

    [Fact]
    public void Multi_day_all_day_event_appears_on_each_visible_day_and_ends_exclusively()
    {
        var clock = ClockAt(Utc(2026, 7, 1));
        var (start, end) = clock.AllDayUtc(new DateOnly(2026, 7, 3), days: 3); // Jul 3-5
        var trip = Event("Lake trip", start, end, allDay: true);
        var breakfast = Event("Breakfast", Utc(2026, 7, 4, 13), Utc(2026, 7, 4, 14));

        var groups = clock.GroupByDay(new[] { breakfast, trip }, new DateOnly(2026, 7, 4), 7);

        Assert.Equal(new[] { new DateOnly(2026, 7, 4), new DateOnly(2026, 7, 5) }, groups.Select(g => g.Day));
        Assert.Equal(new[] { "Lake trip", "Breakfast" }, groups[0].Events.Select(e => e.Title)); // all-day first
        Assert.Equal("All day · through Sun, Jul 5", clock.FormatWhen(trip));
    }

    [Fact]
    public void Single_all_day_event_is_one_day_even_on_dst_day()
    {
        var clock = ClockAt(Utc(2026, 11, 1));
        var (start, end) = clock.AllDayUtc(new DateOnly(2026, 11, 1));
        var item = Event("Fall back", start, end, allDay: true);
        Assert.Equal("All day", clock.FormatWhen(item));
        Assert.Single(clock.GroupByDay(new[] { item }, new DateOnly(2026, 10, 30), 7));
    }

    [Fact]
    public void Timed_event_crossing_midnight_shows_end_day()
    {
        var clock = ClockAt(Utc(2026, 12, 1));
        var party = Event("New Year", Utc(2027, 1, 1, 4), Utc(2027, 1, 1, 7)); // Dec 31 10 PM – Jan 1 1 AM CST
        Assert.Equal("10:00 PM – Fri 1:00 AM", clock.FormatWhen(party));
    }

    [Fact]
    public void Rescheduling_timed_event_across_dst_keeps_elapsed_duration_and_wall_clock_start()
    {
        var clock = ClockAt(Utc(2026, 3, 1));
        var practice = Event("Practice", Utc(2026, 3, 7, 23), Utc(2026, 3, 8, 0, 30)); // Mar 7 5 PM CST, 90 min
        var (start, end) = CalendarEventEditPolicy.Reschedule(clock, practice, new DateTime(2026, 3, 9, 17, 0, 0));
        Assert.Equal(Utc(2026, 3, 9, 22), start); // 5 PM CDT
        Assert.Equal(TimeSpan.FromMinutes(90), end - start);
    }

    [Fact]
    public void Rescheduling_all_day_event_across_dst_keeps_days_and_midnights()
    {
        var clock = ClockAt(Utc(2026, 3, 1));
        var (s, e) = clock.AllDayUtc(new DateOnly(2026, 3, 6), days: 2);
        var visit = Event("Grandma visits", s, e, allDay: true);
        var (start, end) = CalendarEventEditPolicy.Reschedule(clock, visit, new DateTime(2026, 3, 8));
        Assert.Equal(Utc(2026, 3, 8, 6), start);   // CST midnight Mar 8
        Assert.Equal(Utc(2026, 3, 10, 5), end);    // CDT midnight Mar 10
    }

    [Fact]
    public void Event_without_end_falls_back_to_default_duration_when_rescheduled()
    {
        var clock = ClockAt(Utc(2026, 5, 1));
        var item = Event("Pickup", Utc(2026, 5, 1, 20), null);
        var (start, end) = CalendarEventEditPolicy.Reschedule(clock, item, new DateTime(2026, 5, 2, 9, 0, 0));
        Assert.Equal(CalendarEventEditPolicy.DefaultDuration, end - start);
        Assert.Equal("3:00 PM", clock.FormatWhen(item));
    }
}
