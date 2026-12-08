namespace FamilyOS.Maui.Services;

/// <summary>Centralized client presentation rules for youth member roles.</summary>
public static class YouthRolePolicy
{
    public static bool IsYouthRole(string? role) =>
        string.Equals(role?.Trim(), "Child", StringComparison.OrdinalIgnoreCase)
        || string.Equals(role?.Trim(), "Teen", StringComparison.OrdinalIgnoreCase);

    /// <summary>Unknown roles fail closed for household-wide task management.</summary>
    public static bool CanManageHouseholdTasks(string? role) =>
        !string.IsNullOrWhiteSpace(role) && !IsYouthRole(role);
}
