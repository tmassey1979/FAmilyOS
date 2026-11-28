using FamilyOS.Maui.Pages;
using FamilyOS.Maui.Services;
using Microsoft.Extensions.DependencyInjection;

namespace FamilyOS.Maui;

public partial class AppShell : Shell
{
    public AppShell(IServiceProvider services, StartupDiagnosticsService diagnostics)
    {
        diagnostics.RecordCheckpoint("AppShell constructor entered");
        InitializeComponent();
        diagnostics.RecordCheckpoint("AppShell.InitializeComponent completed");

        HomeShellContent.ContentTemplate = new DataTemplate(() => services.GetRequiredService<HomePage>());
        FamilyShellContent.ContentTemplate = new DataTemplate(() => services.GetRequiredService<FamilyPage>());
        MapShellContent.ContentTemplate = new DataTemplate(() => services.GetRequiredService<FamilyMapPage>());

        // Modules opened from the Home grid (not bottom tabs).
        Routing.RegisterRoute(nameof(TasksPage), typeof(TasksPage));
        Routing.RegisterRoute(nameof(CalendarPage), typeof(CalendarPage));
        Routing.RegisterRoute(nameof(OnboardingPage), typeof(OnboardingPage));
        Routing.RegisterRoute(nameof(RequestsPage), typeof(RequestsPage));
        Routing.RegisterRoute(nameof(BudgetPage), typeof(BudgetPage));
        Routing.RegisterRoute(nameof(MealsPage), typeof(MealsPage));
        Routing.RegisterRoute(nameof(RecipesPage), typeof(RecipesPage));
        Routing.RegisterRoute(nameof(IngredientsPage), typeof(IngredientsPage));
        Routing.RegisterRoute(nameof(ShoppingPage), typeof(ShoppingPage));
        Routing.RegisterRoute(nameof(ChatPage), typeof(ChatPage));
        Routing.RegisterRoute(nameof(SettingsPage), typeof(SettingsPage));
        Routing.RegisterRoute(nameof(OutcomesPage), typeof(OutcomesPage));
        Routing.RegisterRoute(nameof(NotificationsPage), typeof(NotificationsPage));
        Routing.RegisterRoute(nameof(LocationPage), typeof(LocationPage));
        Routing.RegisterRoute(nameof(CheckInsPage), typeof(CheckInsPage));
        Routing.RegisterRoute(nameof(EmergencySosPage), typeof(EmergencySosPage));
        Routing.RegisterRoute(nameof(SavedPlacesPage), typeof(SavedPlacesPage));
        Routing.RegisterRoute(nameof(DesignSystemGalleryPage), typeof(DesignSystemGalleryPage));
        Routing.RegisterRoute(nameof(StartupDiagnosticsPage), typeof(StartupDiagnosticsPage));
        Routing.RegisterRoute(nameof(AccessTokenPage), typeof(AccessTokenPage));

        Navigated += (_, _) =>
        {
            ApplyFamilyOsHeader();
            diagnostics.RecordCheckpoint("AppShell navigation completed");
            diagnostics.MarkLaunchCompleted();
        };
        Loaded += (_, _) => ApplyFamilyOsHeader();
    }

    private void ApplyFamilyOsHeader()
    {
        var page = CurrentPage;
        if (page is null)
            return;

        // Keep the application chrome enabled on root tabs and pushed module pages.
        // Shell renders this native toolbar above page content, so it cannot scroll away.
        Shell.SetNavBarIsVisible(page, true);
        Shell.SetTabBarIsVisible(page, true);

        // Resource name must be Android-valid: lowercase, letter start/end, only [a-z0-9_].
        var logo = new Image
        {
            Source = ImageSource.FromFile("familyos_wordmark.png"),
            Aspect = Aspect.AspectFit,
            WidthRequest = 176,
            HeightRequest = 40,
            IsVisible = true,
            Opacity = 1,
            HorizontalOptions = LayoutOptions.Start,
            VerticalOptions = LayoutOptions.Center,
            ZIndex = 1001
        };

        var header = new Grid
        {
            Padding = new Thickness(8, 0, 12, 0),
            HeightRequest = 48,
            MinimumHeightRequest = 48,
            BackgroundColor = Color.FromArgb("#070B14"),
            HorizontalOptions = LayoutOptions.Fill,
            VerticalOptions = LayoutOptions.Center,
            ZIndex = 1000,
            Children = { logo }
        };

        Shell.SetTitleView(page, header);
    }
}
