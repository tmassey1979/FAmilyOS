using FamilyOS.Domain.Common;
using FamilyOS.Domain.Notifications;

namespace FamilyOS.Domain.Tests.Notifications;

public sealed class QuietHoursNotificationPolicyTests
{
    [Theory]
    [InlineData(NotificationType.Info)]
    [InlineData(NotificationType.TaskAssigned)]
    [InlineData(NotificationType.CalendarReminder)]
    public void Suppresses_non_urgent_notifications_inside_window(NotificationType type)
    {
        var result = QuietHoursNotificationPolicy.ShouldSuppress(
            type, true, 22 * 60, 7 * 60, "UTC", new DateTimeOffset(2026, 12, 3, 23, 0, 0, TimeSpan.Zero));

        Assert.True(result);
    }

    [Fact]
    public void Does_not_suppress_outside_window()
    {
        var result = QuietHoursNotificationPolicy.ShouldSuppress(
            NotificationType.Info, true, 22 * 60, 7 * 60, "UTC",
            new DateTimeOffset(2026, 12, 3, 12, 0, 0, TimeSpan.Zero));

        Assert.False(result);
    }

    [Theory]
    [InlineData(NotificationType.EmergencySos)]
    [InlineData(NotificationType.CheckInRequested)]
    [InlineData(NotificationType.CheckInResponded)]
    public void Never_suppresses_safety_notifications(NotificationType type)
    {
        var result = QuietHoursNotificationPolicy.ShouldSuppress(
            type, true, 0, 1439, "UTC", new DateTimeOffset(2026, 12, 3, 12, 0, 0, TimeSpan.Zero));

        Assert.False(result);
    }

    [Fact]
    public void Uses_family_timezone_for_window()
    {
        // 04:00 UTC is 22:00 in Chicago during standard time.
        var result = QuietHoursNotificationPolicy.ShouldSuppress(
            NotificationType.Info, true, 22 * 60, 7 * 60, "America/Chicago",
            new DateTimeOffset(2026, 12, 4, 4, 0, 0, TimeSpan.Zero));

        Assert.True(result);
    }

}