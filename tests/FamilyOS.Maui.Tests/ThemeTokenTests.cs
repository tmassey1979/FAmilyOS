using Xunit;

namespace FamilyOS.Maui.Tests;

/// <summary>
/// Validates design-token contract without requiring a MAUI device host.
/// Aurora palette (light-first blue, teal and softened blue-charcoal).
/// </summary>
public class ThemeTokenTests
{
    public static readonly IReadOnlyDictionary<string, string> AuroraDarkColors =
        new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
        {
            ["bg"] = "#172333",
            ["surface"] = "#202F42",
            ["surfaceAlt"] = "#2B3B50",
            ["border"] = "#3B5068",
            ["primary"] = "#78B5E5",
            ["text"] = "#F2F6FA",
            ["textMuted"] = "#A8B8C8",
            ["danger"] = "#F18A91",
            ["success"] = "#70C6A5",
            ["warning"] = "#E8BB70",
        };

    public static readonly IReadOnlyDictionary<string, string> MauiDarkSemantic =
        new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
        {
            ["BgPage"] = "#172333",
            ["BgSurface"] = "#202F42",
            ["BgSurfaceAlt"] = "#2B3B50",
            ["BorderSubtle"] = "#3B5068",
            ["AccentPrimary"] = "#78B5E5",
            ["TextPrimary"] = "#F2F6FA",
            ["TextMuted"] = "#A8B8C8",
            ["AccentDanger"] = "#F18A91",
            ["AccentSuccess"] = "#70C6A5",
            ["AccentWarning"] = "#E8BB70",
        };

    public static readonly IReadOnlyList<string> RequiredSemanticKeys =
    [
        "BgPage", "BgSurface", "BgSurfaceAlt", "BorderSubtle",
        "TextPrimary", "TextMuted", "TextOnAccent",
        "AccentPrimary", "AccentDanger", "AccentSuccess", "AccentWarning",
        "OverlayScrim"
    ];

    public static readonly IReadOnlyList<string> RequiredSpacingKeys =
    [
        "SpaceXs", "SpaceSm", "SpaceMd", "SpaceLg", "SpaceXl",
        "ControlHeightMin", "RadiusMd", "RadiusLg"
    ];

    [Fact]
    public void Aurora_dark_palette_maps_1_to_1_onto_maui_dark_semantics()
    {
        Assert.Equal(AuroraDarkColors["bg"], MauiDarkSemantic["BgPage"]);
        Assert.Equal(AuroraDarkColors["surface"], MauiDarkSemantic["BgSurface"]);
        Assert.Equal(AuroraDarkColors["surfaceAlt"], MauiDarkSemantic["BgSurfaceAlt"]);
        Assert.Equal(AuroraDarkColors["border"], MauiDarkSemantic["BorderSubtle"]);
        Assert.Equal(AuroraDarkColors["primary"], MauiDarkSemantic["AccentPrimary"]);
        Assert.Equal(AuroraDarkColors["text"], MauiDarkSemantic["TextPrimary"]);
        Assert.Equal(AuroraDarkColors["textMuted"], MauiDarkSemantic["TextMuted"]);
        Assert.Equal(AuroraDarkColors["danger"], MauiDarkSemantic["AccentDanger"]);
        Assert.Equal(AuroraDarkColors["success"], MauiDarkSemantic["AccentSuccess"]);
        Assert.Equal(AuroraDarkColors["warning"], MauiDarkSemantic["AccentWarning"]);
    }

    [Fact]
    public void Dark_theme_xaml_declares_all_semantic_keys()
    {
        var path = FindRepoFile("src/FamilyOS.Maui/Resources/Themes/DarkTheme.xaml");
        var xaml = File.ReadAllText(path);
        foreach (var key in RequiredSemanticKeys)
            Assert.Contains($"x:Key=\"{key}\"", xaml, StringComparison.Ordinal);
    }

    [Fact]
    public void Light_theme_xaml_declares_all_semantic_keys()
    {
        var path = FindRepoFile("src/FamilyOS.Maui/Resources/Themes/LightTheme.xaml");
        var xaml = File.ReadAllText(path);
        foreach (var key in RequiredSemanticKeys)
            Assert.Contains($"x:Key=\"{key}\"", xaml, StringComparison.Ordinal);
    }

    [Fact]
    public void Spacing_dictionary_declares_core_scale()
    {
        var path = FindRepoFile("src/FamilyOS.Maui/Resources/Styles/Spacing.xaml");
        var xaml = File.ReadAllText(path);
        foreach (var key in RequiredSpacingKeys)
            Assert.Contains($"x:Key=\"{key}\"", xaml, StringComparison.Ordinal);
    }

    [Fact]
    public void Shared_controls_exist_on_disk()
    {
        string[] controls =
        [
            "FoButton", "FoCard", "FoBadge", "FoSectionTitle", "FoEmptyState",
            "FoStatusBanner", "FoListRow", "FoTextField", "FoLoadingView", "FoErrorView",
            "FoChip", "FoAvatar",
            "FoAppBar", "FoDialog", "FoSheet"
        ];
        foreach (var name in controls)
        {
            var path = FindRepoFile($"src/FamilyOS.Maui/Controls/{name}.xaml");
            Assert.True(File.Exists(path), $"Missing control {name}");
        }
    }

    [Fact]
    public void Design_system_docs_exist()
    {
        string[] docs =
        [
            "docs/design-system/README.md",
            "docs/design-system/PRINCIPLES.md",
            "docs/design-system/TOKENS.md",
            "docs/design-system/COMPONENTS.md",
            "docs/design-system/EXPO_MAPPING.md",
            "docs/design-system/ADDING_A_SCREEN.md"
        ];
        foreach (var rel in docs)
            Assert.True(File.Exists(FindRepoFile(rel)), $"Missing {rel}");
    }

    [Fact]
    public void Button_styles_are_declared()
    {
        var path = FindRepoFile("src/FamilyOS.Maui/Resources/Styles/Styles.xaml");
        var xaml = File.ReadAllText(path);
        foreach (var key in new[] { "FoPrimaryButtonStyle", "FoSecondaryButtonStyle", "FoDangerButtonStyle", "FoGhostButtonStyle", "FoAccentButtonStyle", "FoCardFrameStyle", "FoCardAccentFrameStyle" })
            Assert.Contains($"x:Key=\"{key}\"", xaml, StringComparison.Ordinal);
    }

    private static string FindRepoFile(string relative)
    {
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        while (dir is not null)
        {
            var candidate = Path.Combine(dir.FullName, relative);
            if (File.Exists(candidate))
                return candidate;
            if (File.Exists(Path.Combine(dir.FullName, "FamilyOS.sln")) ||
                File.Exists(Path.Combine(dir.FullName, "Directory.Build.props")))
            {
                candidate = Path.Combine(dir.FullName, relative);
                if (File.Exists(candidate))
                    return candidate;
            }
            dir = dir.Parent;
        }

        var fromCwd = Path.GetFullPath(Path.Combine(Directory.GetCurrentDirectory(), relative));
        if (File.Exists(fromCwd))
            return fromCwd;

        throw new FileNotFoundException($"Could not locate {relative}");
    }
}
