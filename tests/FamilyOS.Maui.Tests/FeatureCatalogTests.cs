using System.Text.RegularExpressions;
using FamilyOS.Maui.Services;
using Xunit;

namespace FamilyOS.Maui.Tests;

/// <summary>
/// Route registry checks: every launcher entry resolves, every registered route is reachable,
/// and every page in the app is either a route, a Shell tab or explicitly pushed.
/// </summary>
public sealed class FeatureCatalogTests
{
    // Pages pushed directly (modal or Navigation.PushAsync) or used as the app's root, never Shell routes.
    private static readonly string[] PushedOrRootPages =
        ["AppShell", "AppUnlockPage", "AvatarCropPage", "RecipeEditorPage", "ShoppingPreviewPage",
         // Budget → Manage pushes these.
         "FinanceAccountsPage", "FinanceEnvelopesPage", "FinanceBillsPage"];

    private static string RepoFile(params string[] parts)
    {
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        while (dir is not null && !File.Exists(Path.Combine(dir.FullName, "FamilyOS.sln")))
            dir = dir.Parent;
        return Path.Combine([dir?.FullName ?? throw new DirectoryNotFoundException("Repository root not found."), .. parts]);
    }

    private static string ShellSource => File.ReadAllText(RepoFile("src", "FamilyOS.Maui", "AppShell.xaml.cs"));

    private static HashSet<string> RegisteredRoutes() =>
        Regex.Matches(ShellSource, @"Routing\.RegisterRoute\(nameof\((\w+)\)")
            .Select(match => match.Groups[1].Value)
            .ToHashSet(StringComparer.Ordinal);

    private static HashSet<string> ShellTabRoutes() =>
        Regex.Matches(File.ReadAllText(RepoFile("src", "FamilyOS.Maui", "AppShell.xaml")), @"Route=""(\w+)""")
            .Select(match => match.Groups[1].Value)
            .ToHashSet(StringComparer.Ordinal);

    private static bool Resolves(string route) =>
        route.StartsWith("//", StringComparison.Ordinal)
            ? ShellTabRoutes().Contains(route[2..])
            : RegisteredRoutes().Contains(route);

    [Fact]
    public void Shell_tab_list_matches_AppShell_xaml()
    {
        Assert.Equal(ShellTabRoutes().OrderBy(x => x), FeatureCatalog.ShellRoutes.OrderBy(x => x));
    }

    [Fact]
    public void Every_launcher_feature_resolves_and_has_a_unique_key_and_route()
    {
        Assert.All(FeatureCatalog.Launcher, feature => Assert.True(Resolves(feature.Route), $"{feature.Key} -> {feature.Route} is not a route"));
        Assert.Equal(FeatureCatalog.Launcher.Count, FeatureCatalog.Launcher.Select(f => f.Key).Distinct().Count());
        Assert.Equal(FeatureCatalog.Launcher.Count, FeatureCatalog.Launcher.Select(f => f.Route).Distinct().Count());
    }

    [Fact]
    public void Every_launcher_feature_is_in_exactly_one_category()
    {
        var grouped = FeatureCatalog.Groups.SelectMany(group => group.FeatureKeys).ToList();
        Assert.Equal(grouped.Count, grouped.Distinct().Count());
        Assert.Equal(
            FeatureCatalog.Launcher.Select(f => f.Key).OrderBy(x => x),
            grouped.OrderBy(x => x));
    }

    [Fact]
    public void Every_registered_route_has_exactly_one_kind_of_entry_point()
    {
        var launcherRoutes = FeatureCatalog.Launcher.Select(f => f.Route).ToHashSet();
        foreach (var route in RegisteredRoutes())
        {
            var kinds = new[]
            {
                launcherRoutes.Contains(route),
                FeatureCatalog.ContextualRoutes.ContainsKey(route),
                FeatureCatalog.DeveloperRoutes.Contains(route),
            }.Count(x => x);
            Assert.True(kinds == 1, $"{route} must be a launcher, contextual or developer route (found {kinds}).");
        }
        Assert.All(FeatureCatalog.ContextualRoutes.Keys, route => Assert.Contains(route, RegisteredRoutes()));
    }

    [Fact]
    public void Contextual_routes_are_actually_navigated_to_somewhere()
    {
        var pages = Directory.GetFiles(RepoFile("src", "FamilyOS.Maui", "Pages"), "*.cs")
            .Select(File.ReadAllText)
            .ToList();
        Assert.All(FeatureCatalog.ContextualRoutes.Keys, route =>
            Assert.Contains(pages, source => source.Contains($"nameof({route})") && source.Contains("GoToAsync")));
    }

    [Fact]
    public void Developer_routes_are_registered_only_in_debug_builds()
    {
        var source = ShellSource;
        var debugStart = source.IndexOf("#if DEBUG", StringComparison.Ordinal);
        var debugEnd = source.IndexOf("#endif", debugStart, StringComparison.Ordinal);
        Assert.True(debugStart >= 0 && debugEnd > debugStart, "AppShell must wrap developer routes in #if DEBUG.");
        var debugBlock = source[debugStart..debugEnd];
        Assert.All(FeatureCatalog.DeveloperRoutes, route =>
        {
            Assert.Contains($"nameof({route})", debugBlock);
            Assert.DoesNotContain($"RegisterRoute(nameof({route})", source[..debugStart] + source[debugEnd..]);
        });
        Assert.False(SettingsAccessPolicy.CanOpenDeveloperTools(isDebugBuild: false));
        Assert.True(SettingsAccessPolicy.CanOpenDeveloperTools(isDebugBuild: true));
    }

    [Fact]
    public void Every_page_is_a_route_a_shell_tab_or_explicitly_pushed()
    {
        var shellContentPages = Regex.Matches(ShellSource, @"GetRequiredService<(\w+Page)>")
            .Select(match => match.Groups[1].Value);
        var known = RegisteredRoutes()
            .Concat(shellContentPages)
            .Concat(PushedOrRootPages)
            .ToHashSet();
        var pageClasses = Directory.GetFiles(RepoFile("src", "FamilyOS.Maui", "Pages"), "*.cs")
            .SelectMany(file => Regex.Matches(File.ReadAllText(file), @"public (?:sealed |partial |abstract )*class (\w+)\s*(?:\(|:)")
                .Select(match => match.Groups[1].Value))
            .Distinct()
            .ToList();
        var orphans = pageClasses.Where(page => !known.Contains(page)).ToList();
        Assert.True(orphans.Count == 0, "Unreachable pages: " + string.Join(", ", orphans));
    }

    [Fact]
    public void Pushed_pages_are_opened_from_somewhere()
    {
        var sources = Directory.GetFiles(RepoFile("src", "FamilyOS.Maui"), "*.cs", SearchOption.AllDirectories)
            .Where(file => !file.Contains($"{Path.DirectorySeparatorChar}obj{Path.DirectorySeparatorChar}") && !file.Contains($"{Path.DirectorySeparatorChar}bin{Path.DirectorySeparatorChar}"))
            .Select(file => (Name: Path.GetFileNameWithoutExtension(file), Text: File.ReadAllText(file)))
            .ToList();
        foreach (var page in PushedOrRootPages)
        {
            var opened = sources.Any(source =>
                !source.Name.StartsWith(page, StringComparison.Ordinal)
                && Regex.IsMatch(source.Text, $@"new {page}\b|typeof\({page}\)|GetRequiredService<{page}>|<{page}>\("));
            Assert.True(opened, $"{page} is listed as pushed but nothing opens it.");
        }
    }

    [Theory]
    [InlineData("task", "TasksPage")]
    [InlineData("Request", "RequestsPage")]
    [InlineData("calendar", "CalendarPage")]
    [InlineData("event", "CalendarPage")]
    [InlineData("meal", "MealsPage")]
    [InlineData("something-new", "//home")]
    [InlineData(null, "//home")]
    public void Next_action_cards_go_to_real_routes(string? kind, string expected)
    {
        var route = FeatureCatalog.NextActionRoute(kind);
        Assert.Equal(expected, route);
        Assert.True(Resolves(route));
    }

    [Fact]
    public void Saved_launcher_order_keeps_known_keys_and_appends_new_features()
    {
        var ordered = FeatureCatalog.Ordered(["settings", "bogus", "tasks", "settings"]);
        Assert.Equal("settings", ordered[0].Key);
        Assert.Equal("tasks", ordered[1].Key);
        Assert.Equal(FeatureCatalog.Launcher.Count, ordered.Count);
        Assert.Equal(FeatureCatalog.Launcher.Count, ordered.Select(f => f.Key).Distinct().Count());
    }
}
