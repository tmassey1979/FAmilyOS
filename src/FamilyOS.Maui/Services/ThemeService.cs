namespace FamilyOS.Maui.Services;

/// <summary>
/// Runtime theme preference. Applies the semantic palette without requiring a restart.
/// Light mode uses a cool neutral canvas with crisp raised surfaces; dark mode uses layered charcoal.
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
        ["BgElevated"] = Color.FromArgb("#FFFFFF"),
        ["BgSurfaceAlt"] = Color.FromArgb("#EAF7F2"),
        ["BgInset"] = Color.FromArgb("#E5F0EC"),
        ["BgGlow"] = Color.FromArgb("#FFF0E8"),
        ["HeroSurface"] = Color.FromArgb("#183F49"),
        ["HeroText"] = Color.FromArgb("#FFFFFF"),
        ["HeroAccent"] = Color.FromArgb("#FFAA87"),
        ["BorderSubtle"] = Color.FromArgb("#E4D9D0"),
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
        ["BgPage"] = Color.FromArgb("#202831"),
        ["BgSurface"] = Color.FromArgb("#2B3540"),
        ["BgElevated"] = Color.FromArgb("#35414D"),
        ["BgSurfaceAlt"] = Color.FromArgb("#303D48"),
        ["BgInset"] = Color.FromArgb("#1A222A"),
        ["BgGlow"] = Color.FromArgb("#354650"),
        ["HeroSurface"] = Color.FromArgb("#102F38"),
        ["HeroText"] = Color.FromArgb("#FFFFFF"),
        ["HeroAccent"] = Color.FromArgb("#FFAA87"),
        ["BorderSubtle"] = Color.FromArgb("#485766"),
        ["BorderAccent"] = Color.FromArgb("#FF9A7860"),
        ["TextPrimary"] = Color.FromArgb("#F5F7FA"),
        ["TextMuted"] = Color.FromArgb("#B7C2CC"),
        ["TextSecondary"] = Color.FromArgb("#D5DDE4"),
        ["TextOnAccent"] = Color.FromArgb("#202831"),
        ["AccentPrimary"] = Color.FromArgb("#FF927B"),
        ["AccentSecondary"] = Color.FromArgb("#58D0B8"),
        ["AccentGlow"] = Color.FromArgb("#69BFE5"),
        ["AccentDanger"] = Color.FromArgb("#FF8294"),
        ["AccentSuccess"] = Color.FromArgb("#69D5A0"),
        ["AccentWarning"] = Color.FromArgb("#F5C46C"),
        ["OverlayScrim"] = Color.FromArgb("#111820B8"),
        ["AccentPrimarySoft"] = Color.FromArgb("#573B3B"),
        ["AccentSecondarySoft"] = Color.FromArgb("#244A46"),
        ["AccentSunshineSoft"] = Color.FromArgb("#51432C"),
        ["AccentSkySoft"] = Color.FromArgb("#294655"),
        ["AccentDangerSoft"] = Color.FromArgb("#55333C"),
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
