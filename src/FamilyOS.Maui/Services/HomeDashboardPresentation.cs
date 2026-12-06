namespace FamilyOS.Maui.Services;

/// <summary>
/// Keeps welcome-card copy deterministic and independent from MAUI controls.
/// </summary>
public static class HomeDashboardPresentation
{
    public static string FormatDate(DateTime localDate) =>
        localDate.ToString("dddd, MMMM d", System.Globalization.CultureInfo.CurrentCulture);

    public static string FormatFamilyWelcome(string? familyName) =>
        string.IsNullOrWhiteSpace(familyName)
            ? "Your family, all in one place."
            : $"Welcome to {familyName.Trim()}.";

    public static string FormatPeopleSummary(int activeMemberCount)
    {
        if (activeMemberCount < 0)
            throw new ArgumentOutOfRangeException(nameof(activeMemberCount));

        if (activeMemberCount == 0)
            return "Your family space is ready";

        var noun = activeMemberCount == 1 ? "person" : "people";
        return $"{activeMemberCount} {noun} in your family space";
    }
}
