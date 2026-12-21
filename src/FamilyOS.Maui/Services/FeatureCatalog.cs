namespace FamilyOS.Maui.Services;

/// <summary>A destination offered by the Home launcher and its All features picker.</summary>
public sealed record FeatureDef(string Key, string Title, string Subtitle, string Route, string Glyph);

/// <summary>A Home launcher category; every launcher feature belongs to exactly one.</summary>
public sealed record FeatureGroup(string Key, string Title, string Subtitle, string Glyph, IReadOnlyList<string> FeatureKeys);

/// <summary>
/// Single source of truth for the app's information architecture: Shell tabs, Home launcher
/// features and categories, and the routes reached from somewhere other than the launcher.
/// Route names match the page type names registered in AppShell. See docs/NAVIGATION.md.
/// </summary>
public static class FeatureCatalog
{
    /// <summary>Shell tab routes declared in AppShell.xaml (navigate with "//route").</summary>
    public static IReadOnlyList<string> ShellRoutes { get; } = ["home", "family", "youth", "finance", "map"];

    public static IReadOnlyList<FeatureDef> Launcher { get; } =
    [
        new("tasks", "Tasks", "Finish what's assigned", "TasksPage", "✓"),
        new("requests", "Requests", "Approve or ask", "RequestsPage", "◉"),
        new("budget", "Budget", "Move money with purpose", "BudgetPage", "$"),
        new("calendar", "Calendar", "See what's next", "CalendarPage", "▦"),
        new("family", "Family", "Manage the household", "//family", "♧"),
        new("meals", "Meals", "Plan the week", "MealsPage", "◎"),
        new("map", "Map", "Find everyone", "//map", "⌖"),
        new("recipes", "Recipes", "Cook from favorites", "RecipesPage", "♨"),
        new("ingredients", "Ingredients", "Stock the pantry", "IngredientsPage", "✿"),
        new("shopping", "Shopping", "Run the list", "ShoppingPage", "▣"),
        new("chat", "Chat", "Message the family", "ChatPage", "💬"),
        new("notifications", "Notifications", "Catch up on alerts", "NotificationsPage", "🔔"),
        new("outcomes", "Outcomes", "Track progress", "OutcomesPage", "✧"),
        new("location", "Location", "Share where you are", "LocationPage", "📍"),
        new("checkins", "Check-ins", "Confirm you're safe", "CheckInsPage", "✓"),
        new("sos", "Emergency SOS", "Get help now", "EmergencySosPage", "SOS"),
        new("places", "Saved Places", "Jump to key spots", "SavedPlacesPage", "⚑"),
        new("settings", "Settings", "Tune FamilyOS", "SettingsPage", "☰"),
    ];

    public static IReadOnlyList<FeatureGroup> Groups { get; } =
    [
        new("daily", "Daily life", "Work the queue · approve · plan · budget", "✓", ["tasks", "requests", "calendar", "budget"]),
        new("family", "Family", "People · chat · check-ins", "♧", ["family", "chat", "checkins", "outcomes"]),
        new("home", "Home & meals", "Cook · shop · stock up", "◎", ["meals", "recipes", "ingredients", "shopping"]),
        new("places", "Places", "Map · share · go", "⌖", ["map", "location", "places"]),
        new("safety", "Alerts & settings", "Stay informed · get help · preferences", "!", ["notifications", "sos", "settings"]),
    ];

    /// <summary>
    /// Registered routes intentionally not on the Home launcher, with where they are reached from.
    /// </summary>
    public static IReadOnlyDictionary<string, string> ContextualRoutes { get; } = new Dictionary<string, string>
    {
        ["OnboardingPage"] = "Startup and sign-out flow; Settings and Family when creating or joining a household",
        ["PendingChangesPage"] = "Settings → Pending changes",
        ["MyMoneyPage"] = "My Space (youth) → My money",
    };

    /// <summary>Developer-only routes: registered and shown in Settings only in Debug builds.</summary>
    public static IReadOnlyList<string> DeveloperRoutes { get; } =
        ["StartupDiagnosticsPage", "DesignSystemGalleryPage", "AccessTokenPage"];

    /// <summary>Where a Home "next action" card goes, by the server's action kind.</summary>
    public static string NextActionRoute(string? kind) => kind?.Trim().ToLowerInvariant() switch
    {
        "task" => "TasksPage",
        "request" => "RequestsPage",
        "calendar" or "event" => "CalendarPage",
        "meal" => "MealsPage",
        _ => "//home",
    };

    public static FeatureDef? Find(string key) =>
        Launcher.FirstOrDefault(feature => string.Equals(feature.Key, key, StringComparison.OrdinalIgnoreCase));

    /// <summary>
    /// Restores a saved launcher order: known keys first in their saved order, then any
    /// features added since, in catalog order. Unknown and duplicate keys are dropped.
    /// </summary>
    public static List<FeatureDef> Ordered(IEnumerable<string>? savedKeys)
    {
        var result = new List<FeatureDef>();
        foreach (var key in savedKeys ?? [])
        {
            var hit = Find(key);
            if (hit is not null && result.All(existing => existing.Key != hit.Key))
                result.Add(hit);
        }
        foreach (var feature in Launcher)
            if (result.All(existing => existing.Key != feature.Key))
                result.Add(feature);
        return result;
    }
}
