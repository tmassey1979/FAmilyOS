using System.Net;
using Microsoft.Extensions.Logging;
#if ANDROID
using Plugin.Firebase.CloudMessaging;
using Plugin.Firebase.CloudMessaging.EventArgs;
#endif

namespace FamilyOS.Maui.Services;

/// <summary>
/// Opens the record behind a tapped push notification once the household session is ready
/// (#128). Before navigating it marks the notification read, which also asks the server to
/// confirm the notification belongs to the signed-in member; if the server refuses, the
/// inbox opens instead of the linked record.
/// </summary>
public sealed class NotificationTapNavigator
{
    private readonly NotificationTapQueue _queue;
    private readonly NotificationsApiClient _notifications;
    private readonly ILogger<NotificationTapNavigator> _logger;
    private int _navigating;

    public NotificationTapNavigator(
        NotificationTapQueue queue,
        NotificationsApiClient notifications,
#if ANDROID
        IFirebaseCloudMessaging messaging,
#endif
        ILogger<NotificationTapNavigator> logger)
    {
        _queue = queue;
        _notifications = notifications;
        _logger = logger;
#if ANDROID
        // Plugin.Firebase raises this for warm taps and, via MainActivity.OnNewIntent, cold starts.
        messaging.NotificationTapped += OnNotificationTapped;
#endif
    }

#if ANDROID
    private void OnNotificationTapped(object? sender, FCMNotificationTappedEventArgs args)
    {
        var data = args.Notification?.Data;
        Capture(data is null ? null : new Dictionary<string, string>(data, StringComparer.Ordinal));
    }
#endif

    public void Capture(IReadOnlyDictionary<string, string>? data)
    {
        if (!_queue.Capture(data))
            return;

        _logger.LogInformation("Notification tap captured; waiting for a ready session.");
        if (_queue.IsSessionReady)
            MainThread.BeginInvokeOnMainThread(async () => await OpenPendingAsync());
    }

    /// <summary>Call once the household Shell is showing.</summary>
    public async Task SessionReadyAsync()
    {
        _queue.MarkSessionReady();
        await MainThread.InvokeOnMainThreadAsync(OpenPendingAsync);
    }

    /// <summary>Call when the app locks; a pending tap waits for unlock.</summary>
    public void SessionLocked() => _queue.LockSession();

    /// <summary>Call on sign-out or session loss; drops any pending tap.</summary>
    public void SessionEnded() => _queue.EndSession();

    private async Task OpenPendingAsync()
    {
        if (Interlocked.Exchange(ref _navigating, 1) != 0)
            return;

        try
        {
            var target = _queue.TakeReady();
            if (target is null || Shell.Current is null)
                return;

            var route = target.Route;
            if (target.NotificationId is { } notificationId)
            {
                try
                {
                    await _notifications.MarkReadAsync(notificationId);
                }
                catch (FamilyApiException ex) when (ex.StatusCode is HttpStatusCode.NotFound or HttpStatusCode.Forbidden)
                {
                    // Not this member's notification (or no longer visible): show their inbox only.
                    route = NotificationDeepLink.InboxRoute;
                }
                catch (Exception ex)
                {
                    // Offline or transient: the destination page still loads through the API,
                    // which enforces authorization, so open it and leave the item unread.
                    _logger.LogDebug(ex, "Notification could not be marked read before opening.");
                }
            }

            await Shell.Current.GoToAsync(route);
        }
        catch (Exception ex)
        {
            _logger.LogWarning(ex, "Notification tap navigation failed.");
        }
        finally
        {
            Interlocked.Exchange(ref _navigating, 0);
        }
    }
}
