namespace FamilyOS.Maui.Services;

/// <summary>Defines when a startup permission prompt may be shown again.</summary>
public static class StartupPermissionRequestPolicy
{
    public static bool ShouldRequest(bool isGranted, bool hasPromptedBefore) =>
        !isGranted && !hasPromptedBefore;
}
