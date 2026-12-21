using FamilyOS.Maui.Pages;
using FamilyOS.Maui.Configuration;
using FamilyOS.Maui.Services;
using FamilyOS.Maui.Services.Offline;
using Microsoft.Extensions.Logging;
using Microsoft.Maui.LifecycleEvents;
using Plugin.Fingerprint;
using Plugin.Fingerprint.Abstractions;
#if ANDROID
using Plugin.Firebase.Core.Platforms.Android;
using Plugin.Firebase.CloudMessaging;
#endif

namespace FamilyOS.Maui;

public static class MauiProgram
{
    public static MauiApp CreateMauiApp()
    {
        var builder = MauiApp.CreateBuilder();
#if DEBUG
        const bool isReleaseBuild = false;
#else
        const bool isReleaseBuild = true;
#endif
        var endpointOptions = FamilyOsEndpointOptions.Create(
            builder.Configuration["FamilyOS:ApiBaseUrl"] ?? Environment.GetEnvironmentVariable("FAMILYOS_API_BASE_URL"),
            builder.Configuration["FamilyOS:KeycloakAuthority"] ?? Environment.GetEnvironmentVariable("FAMILYOS_KEYCLOAK_AUTHORITY"),
            isReleaseBuild);
        FamilyOsEndpointConfiguration.Initialize(endpointOptions);
        builder.Services.AddSingleton(endpointOptions);

        var diagnostics = new StartupDiagnosticsService();
        diagnostics.BeginLaunch();
        diagnostics.RecordCheckpoint("MauiProgram.CreateMauiApp entered");

        builder.Services.AddSingleton(diagnostics);

        builder
            .UseMauiApp<App>()
            .ConfigureFonts(fonts =>
            {
                fonts.AddFont("OpenSans-Regular.ttf", "OpenSansRegular");
                fonts.AddFont("OpenSans-Semibold.ttf", "OpenSansSemibold");
            });

#if ANDROID
        // Plugin.Firebase.Core 4.x replaced the legacy CrossFirebaseSettings overload.
        // Cloud Messaging is enabled by its package and Android manifest service.
        builder.ConfigureLifecycleEvents(events =>
            events.AddAndroid(android => android.OnCreate((activity, _) =>
                CrossFirebase.Initialize(activity, () => Platform.CurrentActivity))));
        builder.Services.AddSingleton<IFirebaseCloudMessaging>(_ => CrossFirebaseCloudMessaging.Current);
#endif

        builder.Services.AddSingleton<FirebasePushNotificationRegistrationService>();
        builder.Services.AddSingleton<NotificationTapQueue>();
        builder.Services.AddSingleton<NotificationTapNavigator>();
        builder.Services.AddSingleton<StartupPermissionService>();
        builder.Services.AddSingleton<IFingerprint>(_ => CrossFingerprint.Current);
        builder.Services.AddSingleton<IDeviceUnlockService, BiometricDeviceUnlockService>();
        builder.Services.AddSingleton<IThemeService, ThemeService>();
        builder.Services.AddSingleton<PulseRefreshSignal>();

        builder.Services.AddSingleton<ApiSessionExpiredSignal>();

        // Shared API transport queues only explicitly approved idempotent mutations when offline.
        builder.Services.AddSingleton<HttpClient>(sp =>
        {
            var offlineStore = sp.GetRequiredService<OfflineStore>();
            var unauthorizedHandler = new ApiUnauthorizedHandler(
                sp.GetRequiredService<ApiSessionExpiredSignal>(), endpointOptions.ApiBaseUri);
            var handler = new OfflineQueueingHandler(offlineStore, endpointOptions.ApiBaseUri, unauthorizedHandler);
            return new HttpClient(handler);
        });
        // Register the concrete auth service because HomePage currently consumes it directly.
        // Map the interface to the same singleton so all API clients share one auth session.
        builder.Services.AddSingleton<KeycloakAuthService>();
        builder.Services.AddSingleton<IAuthSessionService>(sp => sp.GetRequiredService<KeycloakAuthService>());
        builder.Services.AddSingleton<ClientLogService>();
        builder.Services.AddSingleton<AppShell>();
        builder.Services.AddTransient<HomePage>();
        builder.Services.AddTransient<YouthExperiencePage>();
        builder.Services.AddTransient<MyMoneyPage>();
        builder.Services.AddTransient<AppUnlockPage>();
        builder.Services.AddSingleton<PulseApiClient>();
        builder.Services.AddSingleton<TasksApiClient>();
        builder.Services.AddSingleton<RequestsApiClient>();
        builder.Services.AddSingleton<NotificationsApiClient>();
        builder.Services.AddSingleton<MealsApiClient>();
        builder.Services.AddSingleton<ProcurementApiClient>();
        builder.Services.AddSingleton<KrogerApiClient>();
        builder.Services.AddSingleton<ChatApiClient>();
        builder.Services.AddSingleton<FamilyChatRealtimeClient>();
        builder.Services.AddSingleton<OutcomesApiClient>();
        builder.Services.AddSingleton<FinanceApiClient>();
        builder.Services.AddTransient<TasksPage>();
        builder.Services.AddSingleton<CalendarApiClient>();
        builder.Services.AddTransient<CalendarPage>();
        builder.Services.AddSingleton<OnboardingApiClient>();
#if DEBUG
        builder.Services.AddSingleton<ISubscriptionPurchaseService, DemoSubscriptionPurchaseService>();
#elif ANDROID
        builder.Services.AddSingleton<IGooglePlayBillingClient, PluginGooglePlayBillingClient>();
        builder.Services.AddSingleton<ISubscriptionPurchaseService, GooglePlaySubscriptionPurchaseService>();
#else
        // Non-Android release builds fail closed until a platform store provider is implemented.
        builder.Services.AddSingleton<ISubscriptionPurchaseService, BillingNotConfiguredSubscriptionPurchaseService>();
#endif
        builder.Services.AddTransient<OnboardingPage>();
        builder.Services.AddSingleton<IOfflinePreferences, MauiOfflinePreferences>();
        builder.Services.AddSingleton<IOfflineKeyStore, MauiOfflineKeyStore>();
        builder.Services.AddSingleton<OfflineStore>();
        builder.Services.AddSingleton<OfflineFlushService>();
        builder.Services.AddSingleton<ConnectivityMonitor>();
        builder.Services.AddSingleton<FamilyApiClient>();
        builder.Services.AddSingleton<DeviceLocationService>();
        builder.Services.AddTransient<LocationPage>();
        builder.Services.AddTransient<CheckInsPage>();
        builder.Services.AddTransient<EmergencySosPage>();
        builder.Services.AddTransient<FamilyMapPage>();
        builder.Services.AddTransient<SavedPlacesPage>();
        builder.Services.AddSingleton<AvatarImageLoader>(sp =>
        {
            var auth = sp.GetRequiredService<IAuthSessionService>();
            return new AvatarImageLoader(
                sp.GetRequiredService<HttpClient>(),
                endpointOptions.ApiBaseUri,
                ct => auth.GetAccessTokenAsync(ct));
        });
        builder.Services.AddSingleton<MeApiClient>();
        builder.Services.AddSingleton<PendingInviteLinkService>();
        builder.Services.AddTransient<FamilyPage>();
        builder.Services.AddTransient<DesignSystemGalleryPage>();
        builder.Services.AddTransient<RequestsPage>();
        builder.Services.AddTransient<MealsPage>();
        builder.Services.AddTransient<RecipesPage>();
        builder.Services.AddTransient<IngredientsPage>();
        builder.Services.AddTransient<ShoppingPage>();
        builder.Services.AddTransient<RecipeEditorPage>();
        builder.Services.AddTransient<ChatPage>();
        builder.Services.AddTransient<NotificationsPage>();
        builder.Services.AddTransient<OutcomesPage>();
        builder.Services.AddTransient<BudgetPage>();
        builder.Services.AddTransient<FinanceAccountsPage>();
        builder.Services.AddTransient<FinanceEnvelopesPage>();
        builder.Services.AddTransient<FinanceBillsPage>();
        builder.Services.AddTransient<SettingsPage>();
        builder.Services.AddTransient<PendingChangesPage>();
        // Shell routes resolve page types through the MAUI service provider.
        builder.Services.AddTransient<StartupDiagnosticsPage>();
        builder.Services.AddTransient<AccessTokenPage>();

#if DEBUG
        builder.Logging.AddDebug();
#endif

        try
        {
            diagnostics.RecordCheckpoint("MauiProgram.Build starting");
            var app = builder.Build();
            diagnostics.RecordCheckpoint("MauiProgram.Build completed");

            // Resolve once so the flush timer starts; log launch for remote observability.
            var clientLogs = app.Services.GetService<ClientLogService>();
            clientLogs?.Info("app_launch", "MauiProgram");
            app.Services.GetService<ConnectivityMonitor>()?.Start();

            return app;
        }
        catch (Exception ex)
        {
            diagnostics.RecordException("MauiProgram.Build failed", ex);
            throw;
        }
    }
}
