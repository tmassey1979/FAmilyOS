using FamilyOS.Maui.Pages;
using FamilyOS.Maui.Services;
using Microsoft.Extensions.DependencyInjection;

namespace FamilyOS.Maui;

public partial class App : Application
{
    private readonly AppShell _shell;
    private readonly IThemeService _theme;
    private readonly StartupDiagnosticsService _diagnostics;
    private readonly IAuthSessionService _auth;
    private readonly MeApiClient _meApi;
    private readonly OnboardingPage _onboarding;
    private Window? _startupWindow;

    public App(
        IServiceProvider services,
        StartupDiagnosticsService diagnostics,
        IAuthSessionService auth,
        MeApiClient meApi,
        OnboardingPage onboarding)
    {
        _diagnostics = diagnostics;
        _auth = auth;
        _meApi = meApi;
        _onboarding = onboarding;
        _onboarding.HouseholdReady += (_, _) =>
        {
            if (_startupWindow is { } startupWindow)
                MainThread.BeginInvokeOnMainThread(() => startupWindow.Page = _shell);
        };
        _diagnostics.RecordCheckpoint("App constructor entered");

        try
        {
            // Load Application resources before constructing AppShell. The Shell XAML
            // references StaticResource keys defined in App.xaml, so resolving Shell
            // through constructor injection before InitializeComponent can crash startup.
            InitializeComponent();
            _diagnostics.RecordCheckpoint("App.InitializeComponent completed");

            _theme = services.GetRequiredService<IThemeService>();
            _diagnostics.RecordCheckpoint("App theme service resolved");

            _shell = services.GetRequiredService<AppShell>();
            _diagnostics.RecordCheckpoint("AppShell service resolved");

            // Apply stored preference once Application.Current and its resources exist.
            _theme.SetPreference(_theme.Preference);
            _diagnostics.RecordCheckpoint("App theme preference applied");
        }
        catch (Exception ex)
        {
            _diagnostics.RecordException("App initialization failed", ex);
            throw;
        }
    }

    protected override Window CreateWindow(IActivationState? activationState)
    {
        _diagnostics.RecordCheckpoint("App.CreateWindow entered");
        try
        {
            // Do not expose Shell routes until the persisted session and household
            // context have been verified by the API.
            var status = new Label
            {
                Text = "Checking your FamilyOS session…",
                HorizontalTextAlignment = TextAlignment.Center
            };
            status.SetDynamicResource(VisualElement.StyleProperty, "TextBody");

            var activity = new ActivityIndicator { IsRunning = true, HorizontalOptions = LayoutOptions.Center };
            var retry = new Button { Text = "Try again", IsVisible = false };
            var signIn = new Button { Text = "Return to sign in", IsVisible = false };
            var gate = new ContentPage
            {
                Title = "Starting FamilyOS",
                Content = new VerticalStackLayout
                {
                    Padding = new Thickness(28),
                    Spacing = 18,
                    VerticalOptions = LayoutOptions.Center,
                    Children = { activity, status, retry, signIn }
                }
            };

            var window = new Window(gate);
            _startupWindow = window;
            var checkGate = new SemaphoreSlim(1, 1);

            async Task RouteFromStartupAsync()
            {
                if (!await checkGate.WaitAsync(0))
                    return;

                retry.IsVisible = false;
                signIn.IsVisible = false;
                retry.IsEnabled = false;
                activity.IsRunning = true;
                status.Text = "Checking your FamilyOS session…";

                try
                {
                    _diagnostics.RecordCheckpoint("STARTUP session restore started");
                    var token = await _auth.GetAccessTokenAsync();
                    var hasSession = !string.IsNullOrWhiteSpace(token);
                    MeDto? me = null;

                    if (hasSession)
                    {
                        _diagnostics.RecordCheckpoint("STARTUP session restored; verifying household context");
                        me = await _meApi.GetAsync();
                    }

                    var hasHousehold = me?.FamilyId.HasValue == true && me.MemberId.HasValue;
                    var destination = StartupRouteResolver.Resolve(hasSession, hasHousehold);
                    _diagnostics.RecordCheckpoint($"STARTUP route resolved; destination={destination}");

                    await MainThread.InvokeOnMainThreadAsync(() =>
                    {
                        window.Page = destination == StartupDestination.HouseholdShell
                            ? _shell
                            : _onboarding;
                    });
                }
                catch (Exception ex)
                {
                    _diagnostics.RecordException("STARTUP session verification failed", ex);
                    await MainThread.InvokeOnMainThreadAsync(() =>
                    {
                        activity.IsRunning = false;
                        status.Text = "We couldn't verify your account or household. Check your connection and try again.";
                        retry.IsVisible = true;
                        retry.IsEnabled = true;
                        signIn.IsVisible = true;
                    });
                }
                finally
                {
                    checkGate.Release();
                }
            }

            retry.Clicked += async (_, _) => await RouteFromStartupAsync();
            signIn.Clicked += async (_, _) =>
            {
                signIn.IsEnabled = false;
                try { await _auth.SignOutAsync(); }
                catch (Exception ex) { _diagnostics.RecordException("STARTUP local sign-out failed", ex); }
                await MainThread.InvokeOnMainThreadAsync(() => window.Page = _onboarding);
            };
            gate.Loaded += async (_, _) => await RouteFromStartupAsync();

            _diagnostics.RecordCheckpoint("App.CreateWindow completed with startup gate");
            return window;
        }
        catch (Exception ex)
        {
            _diagnostics.RecordException("App.CreateWindow failed", ex);
            throw;
        }
    }
}
