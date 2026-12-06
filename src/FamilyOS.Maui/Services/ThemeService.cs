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
        ["BgPage"] = Color.FromArgb("#F8FAFF"),
        ["BgSurface"] = Color.FromArgb("#FFFFFF"),
        ["BgElevated"] = Color.FromArgb("#FFFFFF"),
        ["BgSurfaceAlt"] = Color.FromArgb("#EEF3FF"),
        ["BgInset"] = Color.FromArgb("#E6EDFF"),
        ["BgGlow"] = Color.FromArgb("#FFF0D1"),
        ["HeroSurface"] = Color.FromArgb("#2848C7"),
        ["HeroText"] = Color.FromArgb("#FFFFFF"),
        ["HeroAccent"] = Color.FromArgb("#FFE16B"),
        ["BorderSubtle"] = Color.FromArgb("#DCE4F4"),
        ["BorderAccent"] = Color.FromArgb("#315BFF40"),
        ["TextPrimary"] = Color.FromArgb("#202B45"),
        ["TextMuted"] = Color.FromArgb("#66738D"),
        ["TextSecondary"] = Color.FromArgb("#465574"),
        ["TextOnAccent"] = Color.FromArgb("#FFFFFF"),
        ["AccentPrimary"] = Color.FromArgb("#315BFF"),
        ["AccentSecondary"] = Color.FromArgb("#009F91"),
        ["AccentGlow"] = Color.FromArgb("#7954E8"),
        ["AccentDanger"] = Color.FromArgb("#E44859"),
        ["AccentSuccess"] = Color.FromArgb("#16845B"),
        ["AccentWarning"] = Color.FromArgb("#946000"),
        ["OverlayScrim"] = Color.FromArgb("#202B4566"),
        ["AccentPrimarySoft"] = Color.FromArgb("#E8EEFF"),
        ["AccentSecondarySoft"] = Color.FromArgb("#DDF8F1"),
        ["AccentSunshineSoft"] = Color.FromArgb("#FFF3C4"),
        ["AccentSkySoft"] = Color.FromArgb("#DFF4FF"),
        ["AccentDangerSoft"] = Color.FromArgb("#FFE7EA"),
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
        ["HeroAccent"] = Color.FromArgb("#FFE16B"),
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
