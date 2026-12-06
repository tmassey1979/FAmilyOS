using Microsoft.Extensions.Logging;

namespace FamilyOS.Maui.Services;

/// <summary>
/// Requests app capabilities once during startup. Android owns the actual grants;
/// preferences remember only that FamilyOS already presented the prompt.
/// </summary>
public sealed class StartupPermissionService
{
    private const string NotificationsPromptedKey = "familyos.permissions.notifications-prompted";
    private const string CameraPromptedKey = "familyos.permissions.camera-prompted";
    private const string PhotosPromptedKey = "familyos.permissions.photos-prompted";

    private readonly ILogger<StartupPermissionService> _logger;

    public StartupPermissionService(ILogger<StartupPermissionService> logger)
    {
        _logger = logger;
    }

    public async Task RequestAtStartupAsync()
    {
        await RequestOnceAsync(
            NotificationsPromptedKey,
            () => Permissions.CheckStatusAsync<Permissions.PostNotifications>(),
            () => Permissions.RequestAsync<Permissions.PostNotifications>(),
            "notification");

        await RequestOnceAsync(
            CameraPromptedKey,
            () => Permissions.CheckStatusAsync<Permissions.Camera>(),
            () => Permissions.RequestAsync<Permissions.Camera>(),
            "camera");

        await RequestOnceAsync(
            PhotosPromptedKey,
            () => Permissions.CheckStatusAsync<Permissions.Photos>(),
            () => Permissions.RequestAsync<Permissions.Photos>(),
            "photo library");
    }

    private async Task RequestOnceAsync(
        string preferenceKey,
        Func<Task<PermissionStatus>> checkStatus,
        Func<Task<PermissionStatus>> request,
        string permissionName)
    {
        try
        {
            var status = await checkStatus();
            if (status == PermissionStatus.Granted)
            {
                Preferences.Default.Set(preferenceKey, true);
                return;
            }

            if (!StartupPermissionRequestPolicy.ShouldRequest(
                isGranted: false,
                hasPromptedBefore: Preferences.Default.Get(preferenceKey, false)))
            {
                _logger.LogInformation(
                    "Startup {PermissionName} permission prompt was already shown; current status is {PermissionStatus}.",
                    permissionName,
                    status);
                return;
            }

            status = await request();
            Preferences.Default.Set(preferenceKey, true);
            _logger.LogInformation(
                "Startup {PermissionName} permission request completed with status {PermissionStatus}.",
                permissionName,
                status);
        }
        catch (Exception ex)
        {
            // A permission prompt failure must never prevent sign-in or app startup.
            _logger.LogWarning(ex, "Startup {PermissionName} permission request failed.", permissionName);
        }
    }
}
