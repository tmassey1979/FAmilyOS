namespace FamilyOS.Maui.Services;

/// <summary>Validation rules for the user's quiet-hours time window.</summary>
public static class QuietHoursSettingsPolicy
{
    private const int MinutesPerDay = 24 * 60;

    public static bool TryValidate(
        bool enabled,
        int startMinutes,
        int endMinutes,
        out string? error)
    {
        error = null;
        if (!enabled)
            return true;

        if (startMinutes is < 0 or >= MinutesPerDay ||
            endMinutes is < 0 or >= MinutesPerDay)
        {
            error = "Choose valid start and end times.";
            return false;
        }

        if (startMinutes == endMinutes)
        {
            error = "Start and end times must be different.";
            return false;
        }

        return true;
    }
}
