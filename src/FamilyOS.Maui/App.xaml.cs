using FamilyOS.Maui.Pages;
using FamilyOS.Maui.Services;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Maui.Storage;
using FamilyOS.Maui.Services.Offline;

namespace FamilyOS.Maui;

public partial class App : Application
{
    private readonly IServiceProvider _services;
    private readonly AppShell _shell;
    private readonly IThemeService _theme;
    private readonly StartupDiagnosticsService _diagnostics;
    private readonly IAuthSessionService _auth;
    private readonly ApiSessionExpiredSignal _apiSessionExpired;
    private int _handlingApiSessionExpiry;
    private readonly MeApiClient _meApi;
    private readonly OfflineStore _offlineStore;
    private readonly PendingInviteLinkService _pendingInviteLinks;
    private readonly FirebasePushNotificationRegistrationService _pushRegistration;
    private readonly NotificationTapNavigator _notificationTaps;
    private readonly StartupPermissionService _startupPermissions;
    private OnboardingPage? _onboarding;
    private Window? _startupWindow;
    private bool _hasAuthenticatedSession;
    private bool _hasHousehold;
    private bool _requiresSubscription;
    private bool _shouldLockOnResume;
    private bool _signOutRequired;
    private const string SignOutRequiredPreferenceKey = "familyos.auth.signout-required";

    public App(
        IServiceProvider services,
        StartupDiagnosticsService diagnostics,
        IAuthSessionService auth,
        ApiSessionExpiredSignal apiSessionExpired,
        MeApiClient meApi,
        OfflineStore offlineStore,
        PendingInviteLinkService pendingInviteLinks,
        FirebasePushNotificationRegistrationService pushRegistration,
        NotificationTapNavigator notificationTaps,
        StartupPermissionService startupPermissions)
    {
        _services = services;
        _diagnostics = diagnostics;
        _auth = auth;
        _apiSessionExpired = apiSessionExpired;
        _meApi = meApi;
        _offlineStore = offlineStore;
        _pendingInviteLinks = pendingInviteLinks;
        _pushRegistration = pushRegistration;
        _notificationTaps = notificationTaps;
        _startupPermissions = startupPermissions;
        _diagnostics.RecordCheckpoint("App constructor entered");

        try
        {
            // Application resources must be loaded before constructing any page or
            // control whose XAML uses StaticResource. Resolve Shell and onboarding
            // lazily, after InitializeComponent has loaded App.xaml.
            InitializeComponent();
            try
            {
                _signOutRequired = Preferences.Default.Get(SignOutRequiredPreferenceKey, false);
            }
            catch (Exception ex)
            {
                // If the sign-out intent cannot be read, fail closed rather than
                // reopening a session that may have an incomplete sign-out.
                _signOutRequired = true;
                _diagnostics.RecordException("APP_LOCK sign-out intent restore failed", ex);
            }
            _diagnostics.RecordCheckpoint("App.InitializeComponent completed");

            _theme = services.GetRequiredService<IThemeService>();
            _diagnostics.RecordCheckpoint("App theme service resolved");

            _shell = services.GetRequiredService<AppShell>();
            _apiSessionExpired.SessionExpired += OnApiSessionExpired;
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

    private void SetSignOutRequired(bool required)
    {
        _signOutRequired = required;
        try
        {
            Preferences.Default.Set(SignOutRequiredPreferenceKey, required);
        }
        catch (Exception ex)
        {
            // The in-memory gate still applies for this process. If persistence is
            // unavailable, startup also fails closed when it cannot read the marker.
            _diagnostics.RecordException("APP_LOCK sign-out intent persistence failed", ex);
        }
    }

    private async Task StartPushRegistrationAsync()
    {
        try
        {
            await _pushRegistration.StartAsync();
        }
        catch (Exception ex)
        {
            // Push is best-effort and must never prevent the family app from opening.
            _diagnostics.RecordException("Firebase push registration failed", ex);
        }
    }

    private void OnApiSessionExpired()
    {
        MainThread.BeginInvokeOnMainThread(async () => await HandleApiSessionExpiredAsync());
    }

    private async Task HandleApiSessionExpiredAsync()
    {
        if (Interlocked.Exchange(ref _handlingApiSessionExpiry, 1) != 0)
            return;

        try
        {
            // A 401 from the FamilyOS API means the locally cached access token is
            // no longer authoritative. Persist the lock intent before cleanup.
            SetSignOutRequired(true);
            _notificationTaps.SessionEnded();
            _diagnostics.RecordCheckpoint("AUTH API session rejected; invalidating local session");
            try
            {
                await _pushRegistration.StopAsync();
            }
            catch (Exception ex)
            {
                _diagnostics.RecordException("AUTH push cleanup failed after API session rejection", ex);
            }

            try
            {
                await _auth.InvalidateSessionAsync();
            }
            catch (Exception ex)
            {
                _diagnostics.RecordException("AUTH local session invalidation failed", ex);
                if (_startupWindow is { } lockedWindow)
                    await MainThread.InvokeOnMainThreadAsync(() => lockedWindow.Page = CreateUnlockPage(lockedWindow));
                return;
            }

            _offlineStore.ClearScope();

            _services.GetService<AvatarImageLoader>()?.Clear();
            _hasAuthenticatedSession = false;
            _hasHousehold = false;
            _requiresSubscription = false;
            _shouldLockOnResume = false;
            SetSignOutRequired(false);

            await MainThread.InvokeOnMainThreadAsync(async () =>
            {
                if (_onboarding is not null)
                    await _onboarding.ResetForSignedOutAsync();
                if (_startupWindow is { } window)
                    window.Page = GetOnboardingPage();
            });
            _diagnostics.RecordCheckpoint("AUTH API rejected session cleared; returned to sign-in");
        }
        finally
        {
            Interlocked.Exchange(ref _handlingApiSessionExpiry, 0);
        }
    }

    private OnboardingPage GetOnboardingPage()
    {
        if (_onboarding is not null)
            return _onboarding;

        _onboarding = _services.GetRequiredService<OnboardingPage>();
        _onboarding.SetPendingInviteCode(_pendingInviteLinks.PendingInviteCode);
        if (_requiresSubscription)
            _onboarding.ShowSubscriptionRequired();
        _onboarding.SessionAuthenticated += (_, _) =>
        {
            SetSignOutRequired(false);
            _apiSessionExpired.Reset();
            _hasAuthenticatedSession = true;
            _hasHousehold = false;
            _requiresSubscription = false;
            _shouldLockOnResume = false;
        };
        _onboarding.HouseholdReady += async (_, _) =>
        {
            try
            {
                var me = await _meApi.GetAsync();
                if (me?.UserId is not { } userId || me.FamilyId is not { } familyId || me.MemberId is null)
                    throw new InvalidOperationException("The API did not confirm an active household membership.");

                _offlineStore.SetScope(userId, familyId);
                _hasAuthenticatedSession = true;
                _hasHousehold = true;
                _requiresSubscription = false;
                _shouldLockOnResume = false;
                await StartPushRegistrationAsync();
                if (_startupWindow is { } startupWindow)
                {
                    await MainThread.InvokeOnMainThreadAsync(() => startupWindow.Page = _shell);
                    await _notificationTaps.SessionReadyAsync();
                }
            }
            catch (Exception ex)
            {
                _offlineStore.ClearScope();
                _services.GetService<AvatarImageLoader>()?.Clear();
                _diagnostics.RecordException("Household activation could not establish offline scope", ex);
            }
        };

        _diagnostics.RecordCheckpoint("OnboardingPage service resolved after application resources loaded");
        return _onboarding;
    }

    /// <summary>Signs out the current account and returns the app to onboarding.</summary>
    public async Task SignOutAsync()
    {
        var window = _startupWindow ?? throw new InvalidOperationException("The application window is not ready to sign out.");
        SetSignOutRequired(true);
        _notificationTaps.SessionEnded();
        try
        {
            await _pushRegistration.StopAsync();
        }
        catch (Exception ex)
        {
            _diagnostics.RecordException("AUTH push cleanup failed during sign-out", ex);
        }

        try
        {
            await _auth.SignOutAsync();
        }
        catch (Exception ex)
        {
            SetSignOutRequired(true);
            _notificationTaps.SessionEnded();
            _diagnostics.RecordException("AUTH local sign-out failed", ex);
            throw;
        }

        _offlineStore.ClearScope();

        _services.GetService<AvatarImageLoader>()?.Clear();
        _hasAuthenticatedSession = false;
        _hasHousehold = false;
        _requiresSubscription = false;
        _shouldLockOnResume = false;
        SetSignOutRequired(false);

        await MainThread.InvokeOnMainThreadAsync(async () =>
        {
            if (_onboarding is not null)
                await _onboarding.ResetForSignedOutAsync();
            window.Page = GetOnboardingPage();
        });
    }

    private AppUnlockPage CreateUnlockPage(Window window)
    {
        var page = _services.GetRequiredService<AppUnlockPage>();
        if (_signOutRequired)
            page.ShowSignOutFailure();
        page.Unlocked += (_, _) => MainThread.BeginInvokeOnMainThread(async () =>
        {
            if (_signOutRequired)
                return;
            _shouldLockOnResume = false;
            window.Page = _hasHousehold ? _shell : GetOnboardingPage();
            // Retry push registration after unlock in case permission was granted meanwhile.
            if (_hasHousehold)
            {
                await StartPushRegistrationAsync();
                // Open a notification tapped while the app was closed or locked.
                await _notificationTaps.SessionReadyAsync();
            }
        });
        page.SignOutRequested += async (_, _) =>
        {
            // Persist intent before any asynchronous cleanup so process death cannot
            // turn a requested sign-out into a normal biometric unlock on next launch.
            SetSignOutRequired(true);
            _notificationTaps.SessionEnded();
            try
            {
                await _pushRegistration.StopAsync();
            }
            catch (Exception ex)
            {
                // Push cleanup is best-effort and must never prevent credential removal.
                _diagnostics.RecordException("APP_LOCK push unregistration failed during sign-out", ex);
            }

            try
            {
                // KeycloakAuthService clears local tokens even if browser-session logout fails.
                await _auth.SignOutAsync();
            }
            catch (Exception ex)
            {
                _diagnostics.RecordException("APP_LOCK local sign-out failed", ex);
                SetSignOutRequired(true);
                _notificationTaps.SessionEnded();
                await MainThread.InvokeOnMainThreadAsync(page.ShowSignOutFailure);
                return;
            }

            _offlineStore.ClearScope();

            _services.GetService<AvatarImageLoader>()?.Clear();
            _hasAuthenticatedSession = false;
            _hasHousehold = false;
            _shouldLockOnResume = false;
            SetSignOutRequired(false);

            await MainThread.InvokeOnMainThreadAsync(async () =>
            {
                if (_onboarding is not null)
                    await _onboarding.ResetForSignedOutAsync();
                window.Page = GetOnboardingPage();
            });
        };
        return page;
    }

    protected override void OnAppLinkRequestReceived(Uri uri)
    {
        base.OnAppLinkRequestReceived(uri);
        if (!_pendingInviteLinks.Capture(uri))
            return;

        MainThread.BeginInvokeOnMainThread(() =>
            _onboarding?.SetPendingInviteCode(_pendingInviteLinks.PendingInviteCode));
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
                    _diagnostics.RecordCheckpoint("STARTUP device permission checks started");
                    await _startupPermissions.RequestAtStartupAsync();
                    _diagnostics.RecordCheckpoint("STARTUP device permission checks completed");
                    _diagnostics.RecordCheckpoint("STARTUP session restore started");
                    var offlineReady = await _offlineStore.InitializeAsync();
                    if (!offlineReady)
                        _diagnostics.RecordCheckpoint("STARTUP secure storage unavailable; offline cache and queue disabled");

                    var outcome = await StartupSessionVerifier.VerifyAsync(
                        ct => _auth.GetAccessTokenAsync(ct),
                        async ct =>
                        {
                            var me = await _meApi.GetAsync(ct);
                            if (me is not null)
                                _diagnostics.RecordCheckpoint($"STARTUP entitlement decision; core={me.HasCoreEntitlement}; reason={me.CoreEntitlementReason ?? "unknown"}");
                            return me is null
                                ? null
                                : new StartupAccountContext(me.UserId, me.FamilyId, me.MemberId, me.HasHousehold, me.HasCoreEntitlement);
                        },
                        _signOutRequired,
                        _diagnostics.RecordCheckpoint);
                    var hasSession = outcome.HasSession;
                    if (outcome.SignOutIntentSatisfied)
                        SetSignOutRequired(false);

                    _requiresSubscription = outcome.RequiresSubscription;
                    var hasHousehold = outcome.HasHousehold;

                    if (hasHousehold && outcome.Account is { } account)
                    {
                        _offlineStore.SetScope(account.UserId, account.FamilyId);
                        await StartPushRegistrationAsync();
                    }
                    else
                    {
                        _offlineStore.ClearScope();
                        _services.GetService<AvatarImageLoader>()?.Clear();
                    }

                    _hasAuthenticatedSession = hasSession;
                    _hasHousehold = hasHousehold;
                    _shouldLockOnResume = false;
                    var destination = outcome.Destination;
                    _diagnostics.RecordCheckpoint($"STARTUP route resolved; destination={destination}; app_unlock_required={hasSession}");

                    await MainThread.InvokeOnMainThreadAsync(() =>
                    {
                        window.Page = hasSession
                            ? CreateUnlockPage(window)
                            : GetOnboardingPage();
                    });
                }
                catch (Exception ex)
                {
                    // Every failure keeps the household shell unavailable and clears scope.
                    _offlineStore.ClearScope();
                    _hasHousehold = false;
                    var failure = StartupFailurePolicy.Classify(ex);
                    _diagnostics.RecordException($"STARTUP session verification failed; kind={failure.Kind}", ex);
                    await MainThread.InvokeOnMainThreadAsync(() =>
                    {
                        activity.IsRunning = false;
                        status.Text = failure.Message;
                        retry.IsVisible = failure.CanRetry;
                        retry.IsEnabled = failure.CanRetry;
                        signIn.Text = _signOutRequired ? "Retry sign out" : "Return to sign in";
                        signIn.IsVisible = true;
                    });
                }
                finally
                {
                    checkGate.Release();
                }
            }

            window.Stopped += (_, _) =>
            {
                if (_hasAuthenticatedSession)
                {
                    _shouldLockOnResume = true;
                    // Hold taps until the app is unlocked again.
                    _notificationTaps.SessionLocked();
                }
            };
            window.Resumed += (_, _) =>
            {
                if (_shouldLockOnResume && _hasAuthenticatedSession)
                    MainThread.BeginInvokeOnMainThread(() => window.Page = CreateUnlockPage(window));
                // Notification permission may have been granted in system settings while the
                // app was in the background; registration is idempotent once started.
                else if (_hasHousehold && !_signOutRequired)
                    MainThread.BeginInvokeOnMainThread(async () => await StartPushRegistrationAsync());
            };

            retry.Clicked += async (_, _) => await RouteFromStartupAsync();
            signIn.Clicked += async (_, _) =>
            {
                SetSignOutRequired(true);
                _notificationTaps.SessionEnded();
                signIn.IsEnabled = false;
                try
                {
                    await _pushRegistration.StopAsync();
                }
                catch (Exception ex)
                {
                    // A push-registration cleanup failure must never block local sign-out.
                    _diagnostics.RecordException("STARTUP push unregistration failed during sign-out", ex);
                }

                try
                {
                    await _auth.SignOutAsync();
                }
                catch (Exception ex)
                {
                    _diagnostics.RecordException("STARTUP local sign-out failed", ex);
                    SetSignOutRequired(true);
                    _notificationTaps.SessionEnded();
                    await MainThread.InvokeOnMainThreadAsync(() =>
                    {
                        status.Text = "We couldn't safely sign out. FamilyOS remains locked. Please try again.";
                        signIn.Text = "Retry sign out";
                        signIn.IsEnabled = true;
                    });
                    return;
                }

                _offlineStore.ClearScope();

                _services.GetService<AvatarImageLoader>()?.Clear();
                _hasAuthenticatedSession = false;
                _hasHousehold = false;
                _shouldLockOnResume = false;
                SetSignOutRequired(false);
                await MainThread.InvokeOnMainThreadAsync(async () =>
                {
                    if (_onboarding is not null)
                        await _onboarding.ResetForSignedOutAsync();
                    window.Page = GetOnboardingPage();
                });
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
