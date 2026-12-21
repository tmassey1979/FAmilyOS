using System.Globalization;
using System.Text.RegularExpressions;
using Xunit;

namespace FamilyOS.Maui.Tests;

/// <summary>
/// WCAG 2.1 AA (4.5:1 for normal text) for every text-bearing token pair, in both themes and in
/// both places colors are defined: the startup XAML dictionaries and ThemeService's runtime palettes.
/// </summary>
public sealed class ThemeContrastTests
{
    private const double AaNormalText = 4.5;

    private static readonly string[] Backgrounds = ["BgPage", "BgSurface", "BgElevated", "BgSurfaceAlt", "BgInset"];
    private static readonly string[] TextTokens = ["TextPrimary", "TextSecondary", "TextMuted"];
    private static readonly string[] AccentTokens =
        ["AccentPrimary", "AccentSecondary", "AccentDanger", "AccentSuccess", "AccentWarning", "AccentGlow"];
    private static readonly (string Foreground, string Background)[] BadgePairs =
    [
        ("AccentPrimary", "AccentPrimarySoft"),
        ("AccentSecondary", "AccentSecondarySoft"),
        ("AccentWarning", "AccentSunshineSoft"),
        ("AccentGlow", "AccentSkySoft"),
        ("AccentDanger", "AccentDangerSoft"),
        ("HeroText", "HeroSurface"),
        ("HeroAccent", "HeroSurface"),
    ];

    public static TheoryData<string, string> Palettes()
    {
        var data = new TheoryData<string, string>();
        foreach (var theme in new[] { "Light", "Dark" })
        {
            data.Add(theme, "xaml");
            data.Add(theme, "service");
        }
        return data;
    }

    private static string RepoFile(params string[] parts)
    {
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        while (dir is not null && !File.Exists(Path.Combine(dir.FullName, "FamilyOS.sln")))
            dir = dir.Parent;
        return Path.Combine([dir?.FullName ?? throw new DirectoryNotFoundException("Repository root not found."), .. parts]);
    }

    private static Dictionary<string, string> Load(string theme, string source)
    {
        if (source == "xaml")
        {
            var xaml = File.ReadAllText(RepoFile("src", "FamilyOS.Maui", "Resources", "Themes", $"{theme}Theme.xaml"));
            return Regex.Matches(xaml, @"<Color x:Key=""(\w+)"">#(\w+)</Color>")
                .ToDictionary(m => m.Groups[1].Value, m => m.Groups[2].Value);
        }

        var code = File.ReadAllText(RepoFile("src", "FamilyOS.Maui", "Services", "ThemeService.cs"));
        var start = code.IndexOf($"Dictionary<string, Color> {theme} =", StringComparison.Ordinal);
        var block = code[start..code.IndexOf("};", start, StringComparison.Ordinal)];
        return Regex.Matches(block, @"\[""(\w+)""\] = Color\.FromArgb\(""#(\w+)""\)")
            .ToDictionary(m => m.Groups[1].Value, m => m.Groups[2].Value);
    }

    private static double Luminance(string hex)
    {
        double Channel(int offset)
        {
            var value = int.Parse(hex.Substring(offset, 2), NumberStyles.HexNumber) / 255.0;
            return value <= 0.03928 ? value / 12.92 : Math.Pow((value + 0.055) / 1.055, 2.4);
        }
        return 0.2126 * Channel(0) + 0.7152 * Channel(2) + 0.0722 * Channel(4);
    }

    public static double Contrast(string a, string b)
    {
        var (la, lb) = (Luminance(a), Luminance(b));
        return (Math.Max(la, lb) + 0.05) / (Math.Min(la, lb) + 0.05);
    }

    [Theory]
    [MemberData(nameof(Palettes))]
    public void Text_and_accent_colors_meet_AA_on_every_surface(string theme, string source)
    {
        var colors = Load(theme, source);
        var failures = new List<string>();
        void Check(string fg, string bg)
        {
            var ratio = Contrast(colors[fg], colors[bg]);
            if (ratio < AaNormalText)
                failures.Add($"{fg} on {bg}: {ratio:0.00}");
        }

        foreach (var fg in TextTokens.Concat(AccentTokens))
            foreach (var bg in Backgrounds)
                Check(fg, bg);
        foreach (var accent in AccentTokens)
            Check("TextOnAccent", accent);
        foreach (var (fg, bg) in BadgePairs)
            Check(fg, bg);

        Assert.True(failures.Count == 0, $"{theme} {source} below 4.5:1:\n" + string.Join("\n", failures));
    }

    [Theory]
    [InlineData("Light")]
    [InlineData("Dark")]
    public void Runtime_palette_matches_startup_dictionary(string theme)
    {
        var xaml = Load(theme, "xaml");
        var service = Load(theme, "service");
        var drift = xaml.Keys.Intersect(service.Keys)
            .Where(key => !string.Equals(xaml[key], service[key], StringComparison.OrdinalIgnoreCase))
            .Select(key => $"{key}: xaml #{xaml[key]} vs ThemeService #{service[key]}")
            .ToList();
        Assert.True(drift.Count == 0, "Switching themes would change these colors:\n" + string.Join("\n", drift));
    }

    [Fact]
    public void Contrast_formula_matches_WCAG_reference_values()
    {
        Assert.Equal(21.0, Contrast("000000", "FFFFFF"), 2);
        Assert.Equal(1.0, Contrast("777777", "777777"), 2);
        Assert.Equal(4.48, Contrast("777777", "FFFFFF"), 2);
    }
}
