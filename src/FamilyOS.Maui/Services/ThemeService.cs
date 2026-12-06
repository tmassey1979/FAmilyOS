namespace FamilyOS.Maui.Services;

/// <summary>
/// Runtime theme preference. Applies the semantic palette without requiring a restart.
/// FamilyOS uses a light-first, warm cream interface with coral and mint accents, plus a softened
/// warm-charcoal dark alternative. Existing explicit user preferences are preserved.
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
        ["BgPage"] = Color.FromArgb("#FFF7EF"),
        ["BgSurface"] = Color.FromArgb("#FFFFFF"),
        ["BgSurfaceAlt"] = Color.FromArgb("#EAF7F2"),
        ["BgGlow"] = Color.FromArgb("#FFF0E8"),
        ["BorderSubtle"] = Color.FromArgb("#F0DCCF"),
        ["BorderAccent"] = Color.FromArgb("#C94B4033"),
        ["TextPrimary"] = Color.FromArgb("#293746"),
        ["TextMuted"] = Color.FromArgb("#687786"),
        ["TextSecondary"] = Color.FromArgb("#4D5E6D"),
        ["TextOnAccent"] = Color.FromArgb("#FFFFFF"),
        ["AccentPrimary"] = Color.FromArgb("#C94B40"),
        ["AccentSecondary"] = Color.FromArgb("#087F75"),
        ["AccentGlow"] = Color.FromArgb("#287F9C"),
        ["AccentDanger"] = Color.FromArgb("#C84455"),
        ["AccentSuccess"] = Color.FromArgb("#247A55"),
        ["AccentWarning"] = Color.FromArgb("#8A5A0A"),
        ["OverlayScrim"] = Color.FromArgb("#29374666"),
        ["AccentPrimarySoft"] = Color.FromArgb("#FCE6E1"),
        ["AccentSecondarySoft"] = Color.FromArgb("#DDF3EC"),
        ["AccentSunshineSoft"] = Color.FromArgb("#FFF1CB"),
        ["AccentSkySoft"] = Color.FromArgb("#E0F1F7"),
        ["AccentDangerSoft"] = Color.FromArgb("#FBE5E9"),
    };

    private static readonly Dictionary<string, Color> Dark = new(StringComparer.Ordinal)
    {
        ["BgPage"] = Color.FromArgb("#252B32"),
        ["BgSurface"] = Color.FromArgb("#303943"),
        ["BgSurfaceAlt"] = Color.FromArgb("#3B474B"),
        ["BgGlow"] = Color.FromArgb("#3A4149"),
        ["BorderSubtle"] = Color.FromArgb("#4A555C"),
        ["BorderAccent"] = Color.FromArgb("#FF8A733D"),
        ["TextPrimary"] = Color.FromArgb("#FFF7EF"),
        ["TextMuted"] = Color.FromArgb("#C2C8C9"),
        ["TextSecondary"] = Color.FromArgb("#E0E4DF"),
        ["TextOnAccent"] = Color.FromArgb("#252B32"),
        ["AccentPrimary"] = Color.FromArgb("#FF8A73"),
        ["AccentSecondary"] = Color.FromArgb("#62CDBA"),
        ["AccentGlow"] = Color.FromArgb("#79C7DB"),
        ["AccentDanger"] = Color.FromArgb("#FF8A98"),
        ["AccentSuccess"] = Color.FromArgb("#75D1A0"),
        ["AccentWarning"] = Color.FromArgb("#F3C36F"),
        ["OverlayScrim"] = Color.FromArgb("#111820AA"),
        ["AccentPrimarySoft"] = Color.FromArgb("#65423E"),
        ["AccentSecondarySoft"] = Color.FromArgb("#294C48"),
        ["AccentSunshineSoft"] = Color.FromArgb("#55472E"),
        ["AccentSkySoft"] = Color.FromArgb("#2D4A56"),
        ["AccentDangerSoft"] = Color.FromArgb("#5A343D"),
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
