using FamilyOS.Maui.Services;

namespace FamilyOS.Maui.Pages;

/// <summary>
/// Local privacy gate shown before an existing authenticated session is exposed.
/// Authentication is delegated to the operating system's biometric/device-credential
/// prompt; the app never receives or stores biometric material.
/// </summary>
public sealed class AppUnlockPage : ContentPage
{
    private readonly IDeviceUnlockService _unlockService;
    private readonly StartupDiagnosticsService _diagnostics;
    private readonly Label _status = new()
    {
        Text = "Confirm your identity to open FamilyOS.",
        HorizontalTextAlignment = TextAlignment.Center
    };
    private readonly Button _unlock = new() { Text = "Unlock FamilyOS", IsVisible = false };
    private readonly Button _signOut = new() { Text = "Sign out instead", IsVisible = true };
    private bool _attemptInProgress;
    private bool _signOutOnly;

    public event EventHandler? Unlocked;
    public event EventHandler? SignOutRequested;

    public AppUnlockPage(
        IDeviceUnlockService unlockService,
        StartupDiagnosticsService diagnostics)
    {
        _unlockService = unlockService;
        _diagnostics = diagnostics;
        Title = "Unlock FamilyOS";

        var heading = new Label
        {
            Text = "Welcome back",
            FontSize = 28,
            FontAttributes = FontAttributes.Bold,
            HorizontalTextAlignment = TextAlignment.Center
        };
        heading.SetDynamicResource(VisualElement.StyleProperty, "TextDisplay");
        _status.SetDynamicResource(VisualElement.StyleProperty, "TextBody");

        _unlock.Clicked += async (_, _) => await AttemptUnlockAsync();
        _signOut.Clicked += (_, _) => SignOutRequested?.Invoke(this, EventArgs.Empty);

        Content = new Grid
        {
            Padding = new Thickness(28),
            Children =
            {
                new VerticalStackLayout
                {
                    Spacing = 18,
                    VerticalOptions = LayoutOptions.Center,
                    Children = { heading, _status, _unlock, _signOut }
                }
            }
        };
    }

    public void ShowSignOutFailure()
    {
        // Once the user has explicitly requested sign-out, a failed credential
        // removal must not offer a route back into the authenticated session.
        _signOutOnly = true;
        _status.Text = "We couldn't safely sign out. FamilyOS will remain locked; retry sign out.";
        _unlock.IsVisible = false;
        _unlock.IsEnabled = false;
        _signOut.Text = "Retry sign out";
        _signOut.IsEnabled = true;
    }

    protected override async void OnAppearing()
    {
        base.OnAppearing();
        await AttemptUnlockAsync();
    }

    private async Task AttemptUnlockAsync()
    {
        if (_attemptInProgress || _signOutOnly)
            return;

        _attemptInProgress = true;
        _unlock.IsEnabled = false;
        _unlock.IsVisible = false;
        _status.Text = "Waiting for device authentication…";

        try
        {
            _diagnostics.RecordCheckpoint("APP_LOCK device authentication started");
            var authenticated = await _unlockService.AuthenticateAsync();
            if (authenticated)
            {
                _diagnostics.RecordCheckpoint("APP_LOCK device authentication succeeded");
                Unlocked?.Invoke(this, EventArgs.Empty);
                return;
            }

            _diagnostics.RecordCheckpoint("APP_LOCK device authentication not completed");
            _status.Text = "FamilyOS is still locked. Try again or sign out.";
            _unlock.IsVisible = true;
        }
        catch (Exception ex)
        {
            _diagnostics.RecordCheckpoint($"APP_LOCK device authentication failed; exception={ex.GetType().Name}");
            _status.Text = "Device authentication is unavailable. Try again or sign out.";
            _unlock.IsVisible = true;
        }
        finally
        {
            _attemptInProgress = false;
            _unlock.IsEnabled = true;
        }
    }
}
