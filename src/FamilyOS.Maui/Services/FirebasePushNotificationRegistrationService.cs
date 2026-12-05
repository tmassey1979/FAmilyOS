using Microsoft.Extensions.Logging;

namespace FamilyOS.Maui.Services;

#if ANDROID
using Plugin.Firebase.CloudMessaging;
using Plugin.Firebase.CloudMessaging.EventArgs;

/// <summary>Registers the current Android installation's FCM token after household authentication.</summary>
public sealed class FirebasePushNotificationRegistrationService : IAsyncDisposable
{
    private readonly IFirebaseCloudMessaging _messaging;
    private readonly NotificationsApiClient _notifications;
    private readonly ILogger<FirebasePushNotificationRegistrationService> _logger;
    private readonly SemaphoreSlim _registrationGate = new(1, 1);
    private string? _registeredToken;
    private bool _started;

    public FirebasePushNotificationRegistrationService(
        IFirebaseCloudMessaging messaging,
        NotificationsApiClient notifications,
        ILogger<FirebasePushNotificationRegistrationService> logger)
    {
        _messaging = messaging;
        _notifications = notifications;
        _logger = logger;
    }

    public async Task StartAsync(CancellationToken ct = default)
    {
        if (_started)
            return;

        var permission = await Permissions.CheckStatusAsync<Permissions.PostNotifications>();
        if (permission != PermissionStatus.Granted)
            permission = await Permissions.RequestAsync<Permissions.PostNotifications>();

        if (permission != PermissionStatus.Granted)
        {
            _logger.LogInformation("Push registration skipped because notification permission was not granted.");
            return;
        }

        await _messaging.CheckIfValidAsync();
        _messaging.TokenChanged += OnTokenChanged;
        _started = true;

        try
        {
            var token = await _messaging.GetTokenAsync();
            await RegisterTokenAsync(token, ct);
        }
        catch
        {
            _messaging.TokenChanged -= OnTokenChanged;
            _started = false;
            throw;
        }
    }

    public async Task StopAsync(CancellationToken ct = default)
    {
        if (!_started)
            return;

        _messaging.TokenChanged -= OnTokenChanged;
        _started = false;

        if (!string.IsNullOrWhiteSpace(_registeredToken))
        {
            await _notifications.UnregisterDeviceAsync(_registeredToken, ct);
            _registeredToken = null;
        }
    }

    private async void OnTokenChanged(object? sender, FCMTokenChangedEventArgs args)
    {
        try
        {
            await RegisterTokenAsync(args.Token, CancellationToken.None);
        }
        catch (Exception ex)
        {
            _logger.LogWarning(ex, "Firebase token refresh could not be registered with FamilyOS.");
        }
    }

    private async Task RegisterTokenAsync(string token, CancellationToken ct)
    {
        if (string.IsNullOrWhiteSpace(token))
            return;

        await _registrationGate.WaitAsync(ct);
        try
        {
            if (string.Equals(_registeredToken, token, StringComparison.Ordinal))
                return;

            await _notifications.RegisterDeviceAsync(
                token,
                "android",
                DeviceInfo.Name.Length > 120 ? DeviceInfo.Name[..120] : DeviceInfo.Name,
                ct);
            _registeredToken = token;
            _logger.LogInformation("Firebase device token registered with FamilyOS.");
        }
        finally
        {
            _registrationGate.Release();
        }
    }

    public async ValueTask DisposeAsync()
    {
        try
        {
            await StopAsync();
        }
        catch (Exception ex)
        {
            _logger.LogDebug(ex, "Firebase device unregistration was skipped during disposal.");
        }

        _registrationGate.Dispose();
    }
}
#else
/// <summary>No-op push registration service for targets without Firebase Cloud Messaging.</summary>
public sealed class FirebasePushNotificationRegistrationService
{
    public Task StartAsync(CancellationToken ct = default) => Task.CompletedTask;
    public Task StopAsync(CancellationToken ct = default) => Task.CompletedTask;
}
#endif
