namespace FamilyOS.Maui.Services;

/// <summary>Build and role gates for destructive Settings actions.</summary>
public static class SettingsAccessPolicy
{
    public static bool CanResetFamilyData(bool isDebugBuild, bool isOwner) =>
        isDebugBuild && isOwner;
}
