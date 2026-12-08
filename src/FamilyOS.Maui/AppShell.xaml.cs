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

        // DI-backed pages (override XAML DataTemplate so ctor injection works).
        HomeShellContent.ContentTemplate = new DataTemplate(() => services.GetRequiredService<HomePage>());
        FamilyShellContent.ContentTemplate = new DataTemplate(() => services.GetRequiredService<FamilyPage>());
        FinanceShellContent.ContentTemplate = new DataTemplate(() => services.GetRequiredService<BudgetPage>());
        YouthShellContent.ContentTemplate = new DataTemplate(() => services.GetRequiredService<YouthExperiencePage>());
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
        Routing.RegisterRoute(nameof(PendingChangesPage), typeof(PendingChangesPage));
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
            try
            {
                ApplyFamilyOsHeader();
            }
            catch (Exception ex)
            {
                diagnostics.RecordException("AppShell.ApplyFamilyOsHeader failed", ex);
            }

            diagnostics.RecordCheckpoint("AppShell navigation completed");
            diagnostics.MarkLaunchCompleted();
        };
        Loaded += (_, _) =>
        {
            try { ApplyFamilyOsHeader(); }
            catch (Exception ex) { diagnostics.RecordException("AppShell.Loaded header failed", ex); }
        };
    }

    private void ApplyFamilyOsHeader()
    {
        var page = CurrentPage;
        if (page is null)
            return;

        Shell.SetNavBarIsVisible(page, true);
        Shell.SetTabBarIsVisible(page, true);

        // Home owns logo + Edit TitleView.
        if (page is HomePage home)
        {
            home.ApplyShellHeader();
            return;
        }

        var logo = new Image
        {
            Source = ImageSource.FromFile("familyos_wordmark.png"),
            Aspect = Aspect.AspectFit,
            WidthRequest = 200,
            HeightRequest = 44,
            HorizontalOptions = LayoutOptions.Start,
            VerticalOptions = LayoutOptions.Center
        };

        var header = new Grid
        {
            Padding = new Thickness(8, 0, 12, 0),
            HeightRequest = 52,

            HorizontalOptions = LayoutOptions.Fill,
            VerticalOptions = LayoutOptions.Center,
            Children = { logo }
        };

        header.BackgroundColor = Color.FromArgb("#2848C7");
        Shell.SetTitleView(page, header);
    }
}
