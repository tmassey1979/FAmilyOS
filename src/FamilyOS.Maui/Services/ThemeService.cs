namespace FamilyOS.Maui.Services;

/// <summary>
/// Runtime theme preference. Applies the semantic palette without requiring a restart.
/// FamilyOS Aurora uses a light-first, warm-neutral interface and a softened blue-charcoal
/// dark alternative. Existing explicit user preferences are preserved.
/// </summary>
public enum AppThemePreference
{
    System = 0,
    Light = 1,
    Dark = 2
}

public interface IThemeService
{
    AppThemePreference Preference { get; }
    void SetPreference(AppThemePreference preference);
    event EventHandler? ThemeChanged;
}

public sealed class ThemeService : IThemeService
{
    public const string PreferenceKey = "familyos.theme.preference";

    private static readonly Dictionary<string, Color> Light = new(StringComparer.Ordinal)
    {
        ["BgPage"] = Color.FromArgb("#F5F7FA"),
        ["BgSurface"] = Color.FromArgb("#FFFFFF"),
        ["BgSurfaceAlt"] = Color.FromArgb("#EEF2F6"),
        ["BgGlow"] = Color.FromArgb("#EAF3FA"),
        ["BorderSubtle"] = Color.FromArgb("#DFE6ED"),
        ["BorderAccent"] = Color.FromArgb("#3979B833"),
        ["TextPrimary"] = Color.FromArgb("#182638"),
        ["TextMuted"] = Color.FromArgb("#718096"),
        ["TextSecondary"] = Color.FromArgb("#596B7F"),
        ["TextOnAccent"] = Color.FromArgb("#FFFFFF"),
        ["AccentPrimary"] = Color.FromArgb("#3979B8"),
        ["AccentSecondary"] = Color.FromArgb("#7867B7"),
        ["AccentGlow"] = Color.FromArgb("#168F91"),
        ["AccentDanger"] = Color.FromArgb("#D65C67"),
        ["AccentSuccess"] = Color.FromArgb("#26866C"),
        ["AccentWarning"] = Color.FromArgb("#C58A36"),
        ["OverlayScrim"] = Color.FromArgb("#18263866"),
    };

    private static readonly Dictionary<string, Color> Dark = new(StringComparer.Ordinal)
    {
        ["BgPage"] = Color.FromArgb("#172333"),
        ["BgSurface"] = Color.FromArgb("#202F42"),
        ["BgSurfaceAlt"] = Color.FromArgb("#2B3B50"),
        ["BgGlow"] = Color.FromArgb("#263B50"),
        ["BorderSubtle"] = Color.FromArgb("#3B5068"),
        ["BorderAccent"] = Color.FromArgb("#63A7D944"),
        ["TextPrimary"] = Color.FromArgb("#F2F6FA"),
        ["TextMuted"] = Color.FromArgb("#A8B8C8"),
        ["TextSecondary"] = Color.FromArgb("#C0CCD8"),
        ["TextOnAccent"] = Color.FromArgb("#102033"),
        ["AccentPrimary"] = Color.FromArgb("#78B5E5"),
        ["AccentSecondary"] = Color.FromArgb("#B2A5E5"),
        ["AccentGlow"] = Color.FromArgb("#70C9C3"),
        ["AccentDanger"] = Color.FromArgb("#F18A91"),
        ["AccentSuccess"] = Color.FromArgb("#70C6A5"),
        ["AccentWarning"] = Color.FromArgb("#E8BB70"),
        ["OverlayScrim"] = Color.FromArgb("#08132199"),
    };

    public AppThemePreference Preference { get; private set; }

    public event EventHandler? ThemeChanged;

    public ThemeService()
    {
        // Light is the first-run default. Keep an explicit preference chosen by the user.
        var stored = Preferences.Default.Get(PreferenceKey, nameof(AppThemePreference.Light));
        Preference = Enum.TryParse<AppThemePreference>(stored, out var preference)
            ? preference
            : AppThemePreference.Light;
        Apply(Preference);
    }

    public void SetPreference(AppThemePreference preference)
    {
        Preference = preference;
        Preferences.Default.Set(PreferenceKey, preference.ToString());
        Apply(preference);
        ThemeChanged?.Invoke(this, EventArgs.Empty);
    }

    private static void Apply(AppThemePreference preference)
    {
        if (Application.Current is null)
            return;

        Application.Current.UserAppTheme = preference switch
        {
            AppThemePreference.Light => AppTheme.Light,
            AppThemePreference.Dark => AppTheme.Dark,
            _ => AppTheme.Unspecified
        };

        var useDark = preference switch
        {
            AppThemePreference.Light => false,
            AppThemePreference.Dark => true,
            _ => Application.Current.RequestedTheme == AppTheme.Dark
        };

        var map = useDark ? Dark : Light;
        foreach (var (key, color) in map)
            Application.Current.Resources[key] = color;
    }
}
