using FamilyOS.Domain.Family;
using FluentAssertions;

namespace FamilyOS.Domain.Tests.Family;

public class HouseholdDayWindowTests
{
    [Fact]
    public void Day_window_follows_the_household_zone_not_utc()
    {
        // 03:00 UTC on Dec 21 is still Dec 20 in Chicago (UTC-6).
        var utcNow = new DateTimeOffset(2026, 12, 21, 3, 0, 0, TimeSpan.Zero);

        var (start, end) = HouseholdDayWindow.Today("America/Chicago", utcNow);

        start.Should().Be(new DateTime(2026, 12, 20, 6, 0, 0, DateTimeKind.Utc));
        end.Should().Be(new DateTime(2026, 12, 21, 6, 0, 0, DateTimeKind.Utc));
        HouseholdDayWindow.LocalDate("America/Chicago", utcNow).Should().Be(new DateOnly(2026, 12, 20));
    }

    [Fact]
    public void Zones_ahead_of_utc_start_their_day_before_utc_midnight()
    {
        // 11:00 UTC on Dec 20 is already Dec 21 in Kiritimati (UTC+14).
        var utcNow = new DateTimeOffset(2026, 12, 20, 11, 0, 0, TimeSpan.Zero);

        var (start, end) = HouseholdDayWindow.Today("Pacific/Kiritimati", utcNow);

        start.Should().Be(new DateTime(2026, 12, 20, 10, 0, 0, DateTimeKind.Utc));
        end.Should().Be(new DateTime(2026, 12, 21, 10, 0, 0, DateTimeKind.Utc));
    }

    [Fact]
    public void Spring_forward_day_is_23_hours_long()
    {
        var utcNow = new DateTimeOffset(2026, 3, 8, 18, 0, 0, TimeSpan.Zero);

        var (start, end) = HouseholdDayWindow.Today("America/Chicago", utcNow);

        (end - start).Should().Be(TimeSpan.FromHours(23));
    }

    [Fact]
    public void Midnight_in_a_dst_gap_starts_at_the_first_valid_local_time()
    {
        // Santiago springs forward at local midnight on 2026-09-06.
        var utcNow = new DateTimeOffset(2026, 9, 6, 15, 0, 0, TimeSpan.Zero);

        var (start, end) = HouseholdDayWindow.Today("America/Santiago", utcNow);

        start.Should().BeBefore(end);
        (end - start).Should().Be(TimeSpan.FromHours(23));
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("Not/AZone")]
    public void Unknown_zones_fall_back_to_utc(string? zone)
    {
        var utcNow = new DateTimeOffset(2026, 12, 21, 3, 0, 0, TimeSpan.Zero);

        var (start, end) = HouseholdDayWindow.Today(zone, utcNow);

        start.Should().Be(new DateTime(2026, 12, 21, 0, 0, 0, DateTimeKind.Utc));
        end.Should().Be(new DateTime(2026, 12, 22, 0, 0, 0, DateTimeKind.Utc));
    }
}
