using FamilyOS.Domain.Common;

namespace FamilyOS.Domain.Notifications;

/// <summary>Determines whether a push notification is suppressed by a member's quiet-hours preference.</summary>
public static class QuietHoursNotificationPolicy
{
    public static bool ShouldSuppress(
        NotificationType type,
        bool quietHoursEnabled,
        int? startMinutes,
        int? endMinutes,
        string? familyTimeZone,
        DateTimeOffset utcNow)
    {
        if (!quietHoursEnabled || IsSafetyNotification(type) ||
            startMinutes is null || endMinutes is null)
            return false;

        TimeZoneInfo timeZone;
        try
        {
            timeZone = string.IsNullOrWhiteSpace(familyTimeZone)
                ? TimeZoneInfo.Utc
                : TimeZoneInfo.FindSystemTimeZoneById(familyTimeZone);
        }
        catch (TimeZoneNotFoundException)
        {
            timeZone = TimeZoneInfo.Utc;
        }
        catch (InvalidTimeZoneException)
        {
            timeZone = TimeZoneInfo.Utc;
        }

        var localTime = TimeZoneInfo.ConvertTime(utcNow, timeZone).TimeOfDay;
        var minuteOfDay = (int)localTime.TotalMinutes;
        var start = startMinutes.Value;
        var end = endMinutes.Value;

        if (start < 0 || start > 1439 || end < 0 || end > 1439)
            return false;

        if (start == end)
            return true;

        return start < end
            ? minuteOfDay >= start && minuteOfDay < end
            : minuteOfDay >= start || minuteOfDay < end;
    }

    private static bool IsSafetyNotification(NotificationType type) =>
        type is NotificationType.EmergencySos
            or NotificationType.CheckInRequested
            or NotificationType.CheckInResponded;
}