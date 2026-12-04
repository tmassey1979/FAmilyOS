namespace FamilyOS.Maui.Services;

/// <summary>Stable display mapping for the appearance preference picker.</summary>
public static class SettingsThemePreferencePolicy
{
    private static readonly string[] PreferenceNames = ["System", "Light", "Dark"];

    public static IReadOnlyList<string> Options { get; } = Array.AsReadOnly(PreferenceNames);

    public static int GetSelectedIndex(string? preferenceName)
    {
        if (string.IsNullOrWhiteSpace(preferenceName))
            return 0;

        for (var index = 0; index < PreferenceNames.Length; index++)
        {
            if (string.Equals(PreferenceNames[index], preferenceName, StringComparison.OrdinalIgnoreCase))
                return index;
        }

        return 0;
    }

    public static string GetPreferenceName(int selectedIndex) =>
        selectedIndex >= 0 && selectedIndex < PreferenceNames.Length
            ? PreferenceNames[selectedIndex]
            : PreferenceNames[0];
}
